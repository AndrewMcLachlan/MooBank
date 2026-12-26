#nullable enable
using Asm.MooBank.Domain.Entities;
using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.Reports;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.TagRelationships;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Reports.Models;
using Asm.MooBank.Modules.Reports.Queries;
using Asm.MooBank.Modules.Reports.Tests.Support;
using Asm.MooBank.Services;
using Microsoft.AspNetCore.Http;
using DomainTag = Asm.MooBank.Domain.Entities.Tag.Tag;
using DomainTransaction = Asm.MooBank.Domain.Entities.Transactions.Transaction;

namespace Asm.MooBank.Modules.Reports.Tests.Queries;

/// <summary>
/// Unit tests for <see cref="GetInvestmentPerformanceHandler"/>.
/// </summary>
[Trait("Category", "Unit")]
public class GetInvestmentPerformanceTests
{
    private const int InterestTag = 1;
    private const int BonusInterestTag = 2;
    private const int ContributionTag = 3;

    private const string NoRateNote = "No exchange rate available.";
    private const string NoInflationNote = "Inflation data doesn't go back to the start of this period.";

    private static readonly DateOnly _jun2025 = new(2025, 6, 30);
    private static readonly DateOnly _jun2026 = new(2026, 6, 30);
    private static readonly DateOnly _nov2026 = new(2026, 11, 30);

    private readonly TestMocks _mocks = new();
    private readonly Mock<ICurrencyConverter> _currencyConverterMock = new();
    private readonly Mock<IReferenceDataRepository> _referenceDataMock = new();

    private readonly List<LogicalAccount> _accounts = [];
    private readonly List<StockHolding> _holdings = [];
    private readonly List<DomainTransaction> _transactions = [];
    private readonly List<TagRelationship> _tagRelationships = [];
    private readonly List<StockPriceHistory> _prices = [];

    public GetInvestmentPerformanceTests()
    {
        _mocks.ReportReaderMock
            .Setup(r => r.GetMonthlyBalancesForAccounts(It.IsAny<IEnumerable<Guid>>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<Guid> ids, DateOnly start, DateOnly _, CancellationToken _) => ids.ToDictionary(id => id, id => Balances(id, start)));

        SetRate("AUD", 1m);
        SetInflation(2015);
    }

    #region Classes and total

    /// <summary>
    /// Given no instruments
    /// When the report is requested
    /// Then it is empty, with a zero total.
    /// </summary>
    [Fact]
    public async Task Handle_NoInstruments_ReturnsEmptyReport()
    {
        var result = await Handle(new());

        Assert.Null(result.Total.Class);
        Assert.Null(result.Total.Start);
        Assert.Null(result.Total.End);
        Assert.Equal(0m, result.Total.Value);
        Assert.Equal(0m, result.Total.NotMeasured);
        Assert.Null(result.Total.TimeWeighted);
        Assert.Empty(result.Classes);
        Assert.Empty(result.Growth);
        Assert.Empty(result.FinancialYears);
        Assert.Empty(result.AvailableFinancialYears);
        Assert.Empty(result.Instruments);
    }

    /// <summary>
    /// Given cash with data to November and super with data to June
    /// When the report is requested
    /// Then each class keeps its own end, and the total ends with the earliest and is worth what they were then.
    /// </summary>
    [Fact]
    public async Task Handle_ClassesEndApart_TotalEndsWithTheEarliest()
    {
        AddSavings(new(2024, 7, 1), _nov2026);
        AddSuper(new(2024, 7, 1));

        var result = await Handle(Nominal(PerformancePeriod.OneYear));

        Assert.Equal([InvestmentClass.Cash, InvestmentClass.Super], result.Classes.Select(c => c.Class!.Value));
        Assert.Equal((new DateOnly(2025, 11, 30), _nov2026), (result.Classes[0].Start, result.Classes[0].End));
        Assert.Equal((_jun2025, _jun2026), (result.Classes[1].Start, result.Classes[1].End));
        Assert.Equal((_jun2025, _jun2026), (result.Total.Start, result.Total.End));

        // Cash is 1,000 plus 10 a month, for 29 months, or 24 at the total's end. Super is 10,000 plus 1,000 a year.
        Assert.Equal(1290m, result.Classes[0].Value);
        Assert.Equal(12000m, result.Classes[1].Value);
        Assert.Equal(13240m, result.Total.Value);
        Assert.Equal(result.Total.Value - result.Total.NetPutIn, result.Total.Gain);
    }

    /// <summary>
    /// Given two accounts of very different sizes
    /// When the report is requested
    /// Then the class return is that of the money in both, not the average of theirs.
    /// </summary>
    [Fact]
    public async Task Handle_TwoAccounts_CombinesThemRatherThanAveraging()
    {
        var small = AddAccount(AccountType.Savings, "Small");
        AddTransaction(small, new(2025, 6, 1), 1000m);
        AddTransaction(small, _jun2026, 100m, InterestTag);

        var large = AddAccount(AccountType.Savings, "Large");
        AddTransaction(large, new(2025, 6, 1), 9000m);
        AddTransaction(large, _jun2026, 0m, InterestTag);

        var result = await Handle(Nominal(PerformancePeriod.OneYear));

        Assert.Equal(0.01, result.Classes.Single().TimeWeighted!.Value, 8);
        Assert.Equal(0.1, result.Instruments.Single(i => i.Name == "Small").TimeWeighted!.Value, 8);
    }

    /// <summary>
    /// Given an account that was closed and one that has been empty for years
    /// When the report is requested
    /// Then both are included, and neither holds its class back.
    /// </summary>
    [Fact]
    public async Task Handle_ClosedAndDormantAccounts_AreIncludedWithoutHoldingTheClassBack()
    {
        AddSavings(new(2020, 1, 1), _nov2026);

        var closed = AddAccount(AccountType.Savings, "Closed", closed: new(2023, 3, 10));
        AddTransaction(closed, new(2022, 1, 5), 500m);
        AddTransaction(closed, new(2023, 3, 10), -500m);

        var dormant = AddAccount(AccountType.Savings, "Dormant");
        AddTransaction(dormant, new(2022, 1, 5), 300m);
        AddTransaction(dormant, new(2023, 5, 10), -300m);

        var result = await Handle(Nominal(PerformancePeriod.SinceFirst));

        var cash = result.Classes.Single();
        Assert.Equal(_nov2026, cash.End);
        Assert.Equal(1000m, cash.NetPutIn);
        Assert.Equal(new DateOnly(2023, 3, 31), result.Instruments.Single(i => i.Name == "Closed").End);
        Assert.Equal(new DateOnly(2023, 5, 31), result.Instruments.Single(i => i.Name == "Dormant").End);
    }

    /// <summary>
    /// Given a class with nothing open
    /// When the report is requested
    /// Then it ends with the last of its instruments.
    /// </summary>
    [Fact]
    public async Task Handle_NothingOpen_ClassEndsWithTheLatest()
    {
        foreach (var year in (int[])[2022, 2024])
        {
            var account = AddAccount(AccountType.Savings, $"Closed {year}", closed: new(year, 3, 10));
            AddTransaction(account, new(2020, 1, 5), 500m);
            AddTransaction(account, new(year, 3, 10), -500m);
        }

        var result = await Handle(Nominal(PerformancePeriod.SinceFirst));

        Assert.Equal(new DateOnly(2024, 3, 31), result.Classes.Single().End);
    }

    /// <summary>
    /// Given shares that were all sold years ago, and savings that are still open
    /// When the report since the start is requested
    /// Then the total runs to the end of the savings, and includes the gain on the shares.
    /// </summary>
    [Fact]
    public async Task Handle_SoldOutClass_DoesNotHoldTheTotalBack()
    {
        AddSavings(new(2024, 1, 1), _nov2026);
        _prices.Add(new() { Symbol = "ABC", Exchange = "AU", Date = new(2020, 1, 31), Price = 50m });
        AddHolding("ABC", "AU",
            StockTransaction(new(2020, 1, 10), StockTransactionKind.Trade, 10, 50m),
            StockTransaction(new(2021, 3, 10), StockTransactionKind.Trade, 10, 70m, type: TransactionType.Debit));

        var result = await Handle(Nominal(PerformancePeriod.SinceFirst));

        Assert.Equal(new DateOnly(2021, 3, 31), result.Classes.Single(c => c.Class == InvestmentClass.Shares).End);
        Assert.Equal((new DateOnly(2019, 12, 31), _nov2026), (result.Total.Start, result.Total.End));

        // The savings earned 10 a month for 35 months, and the shares made 200.
        Assert.Equal(1350m, result.Total.Value);
        Assert.Equal(550m, result.Total.Gain);
    }

    /// <summary>
    /// Given two classes with nothing open
    /// When the report is requested
    /// Then the total ends with the later of them.
    /// </summary>
    [Fact]
    public async Task Handle_EverythingClosed_TotalEndsWithTheLatestClass()
    {
        var savings = AddAccount(AccountType.Savings, closed: new(2022, 3, 10));
        AddTransaction(savings, new(2020, 1, 5), 500m);
        AddTransaction(savings, new(2022, 3, 10), -500m);

        var super = AddAccount(AccountType.Superannuation, "Super", closed: new(2024, 3, 10));
        AddTransaction(super, new(2020, 1, 5), 500m, ContributionTag);
        AddTransaction(super, new(2023, 6, 30), 50m);
        AddTransaction(super, new(2024, 3, 10), -550m, ContributionTag);

        var result = await Handle(Nominal(PerformancePeriod.SinceFirst));

        Assert.Equal([new DateOnly(2022, 3, 31), new DateOnly(2024, 3, 31)], result.Classes.Select(c => c.End!.Value));
        Assert.Equal(new DateOnly(2024, 3, 31), result.Total.End);
        Assert.Equal(50m, result.Total.Gain);
    }

    /// <summary>
    /// Given another person's account, a transaction account and a credit card
    /// When the report is requested
    /// Then they are left out.
    /// </summary>
    [Fact]
    public async Task Handle_InaccessibleAndOtherAccounts_AreLeftOut()
    {
        AddSavings(new(2024, 7, 1), _nov2026).Owners = [new InstrumentOwner { UserId = Guid.NewGuid() }];
        AddTransaction(AddAccount(AccountType.Transaction, "Everyday"), new(2024, 7, 1), 100m);
        AddTransaction(AddAccount(AccountType.Credit, "Card"), new(2024, 7, 1), -100m);

        Assert.Empty((await Handle(new())).Instruments);
    }

    #endregion

    #region Periods

    /// <summary>
    /// Given an account with years of history
    /// When a period is requested
    /// Then it counts back from the account's end, or from the month-end before its first valuation.
    /// </summary>
    [Theory]
    [InlineData(PerformancePeriod.OneYear, "2025-06-30")]
    [InlineData(PerformancePeriod.ThreeYears, "2023-06-30")]
    [InlineData(PerformancePeriod.FiveYears, "2021-06-30")]
    [InlineData(PerformancePeriod.SinceFirst, "2019-12-31")]
    public async Task Handle_Period_CountsBackFromTheEnd(PerformancePeriod period, string expected)
    {
        AddSavings(new(2020, 1, 15), _jun2026);

        var result = await Handle(Nominal(period));

        Assert.Equal(Date(expected), result.Classes.Single().Start);
        Assert.Equal(Date(expected), result.Instruments.Single().Start);
        Assert.Equal(_jun2026, result.Classes.Single().End);
        Assert.True(result.Total.IsAnnualised);
        Assert.Empty(result.Instruments.Single().Notes);
    }

    /// <summary>
    /// Given several accounts
    /// When the report is requested
    /// Then their balances are asked for from the start of history, in one call.
    /// </summary>
    [Fact]
    public async Task Handle_Balances_AreRequestedFromTheStartOfHistoryInOneCall()
    {
        Guid[] accountIds = [AddSavings(new(2020, 1, 15), _jun2026).Id, AddSuper(new(2024, 7, 1)).Id];

        await Handle(new());

        _mocks.ReportReaderMock.Verify(r => r.GetMonthlyBalancesForAccounts(It.Is<IEnumerable<Guid>>(ids => ids.ToHashSet().SetEquals(accountIds)), DateOnly.MinValue, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
        _mocks.ReportReaderMock.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Given an account opened inside the period
    /// When the report is requested
    /// Then it uses its own start, and says so.
    /// </summary>
    [Fact]
    public async Task Handle_OpenedInsideThePeriod_UsesItsOwnStart()
    {
        AddSavings(new(2015, 1, 1), _nov2026);
        AddSavings(new(2022, 3, 10), _nov2026, "New");

        var instrument = (await Handle(Nominal(PerformancePeriod.FiveYears))).Instruments.Single(i => i.Name == "New");

        Assert.Equal(new DateOnly(2022, 2, 28), instrument.Start);
        Assert.Equal(["Since Mar 2022"], instrument.Notes);
    }

    /// <summary>
    /// Given accounts closed before and during the class's period
    /// When the report is requested
    /// Then the earlier is left out, and the later runs from the start of the class's period to its own end.
    /// </summary>
    [Fact]
    public async Task Handle_ClosedAccounts_UseTheClassStart()
    {
        AddSavings(new(2015, 1, 1), _nov2026);

        foreach (var (name, closed) in new[] { ("Before", new DateOnly(2021, 11, 10)), ("During", new DateOnly(2023, 3, 10)) })
        {
            var account = AddAccount(AccountType.Savings, name, closed);
            AddTransaction(account, new(2018, 1, 5), 500m);
            AddTransaction(account, closed, -500m);
        }

        var result = await Handle(Nominal(PerformancePeriod.FiveYears));

        Assert.DoesNotContain(result.Instruments, i => i.Name == "Before");

        var during = result.Instruments.Single(i => i.Name == "During");
        Assert.Equal((new DateOnly(2021, 11, 30), new DateOnly(2023, 3, 31)), (during.Start, during.End));
        Assert.Empty(during.Notes);
    }

    /// <summary>
    /// Given data that runs past one financial year and part way into the next
    /// When each year is requested
    /// Then it runs from 30 June to 30 June, or to the end of the data.
    /// </summary>
    [Theory]
    [InlineData(2026, "2025-06-30", "2026-06-30", true)]
    [InlineData(2027, "2026-06-30", "2026-11-30", false)]
    public async Task Handle_FinancialYear_EndsWithTheYearOrTheData(int year, string start, string end, bool isAnnualised)
    {
        AddSavings(new(2020, 1, 15), _nov2026);

        var result = await Handle(Nominal(PerformancePeriod.FinancialYear) with { FinancialYear = year });

        foreach (var figures in (PerformanceFigures[])[result.Total, result.Classes.Single(), result.Instruments.Single()])
        {
            Assert.Equal((Date(start), Date(end)), (figures.Start, figures.End));
            Assert.Equal(isAnnualised, figures.IsAnnualised);
            Assert.NotNull(figures.TimeWeighted);
        }
    }

    /// <summary>
    /// Given a class whose data stops before, or starts after, the financial year requested
    /// When the report is requested
    /// Then its returns are null, and its value is what it was worth by then.
    /// </summary>
    [Theory]
    [InlineData(2027, "2026-06-30", 12000)]
    [InlineData(2023, "2023-06-30", 0)]
    public async Task Handle_FinancialYearNotReached_HasNoReturns(int year, string end, int value)
    {
        AddSavings(new(2020, 1, 15), _nov2026);
        AddSuper(new(2024, 7, 1));

        var result = await Handle(Nominal(PerformancePeriod.FinancialYear) with { FinancialYear = year });

        foreach (var figures in (PerformanceFigures[])[result.Classes[1], result.Instruments[1]])
        {
            Assert.Null(figures.Start);
            Assert.Equal(Date(end), figures.End);
            Assert.Equal(value, figures.Value);
            Assert.Null(figures.NetPutIn);
            Assert.Null(figures.Gain);
            Assert.Null(figures.TimeWeighted);
            Assert.Null(figures.MoneyWeighted);
        }

        Assert.NotNull(result.Classes[0].TimeWeighted);
        Assert.Equal([InvestmentClass.Cash], result.Growth.Select(g => g.Class));
    }

    /// <summary>
    /// Given a financial year period without a usable year
    /// When the report is requested
    /// Then the request is rejected.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(10000)]
    public async Task Handle_FinancialYearWithoutAYear_IsABadRequest(int? year)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Handle(new() { Period = PerformancePeriod.FinancialYear, FinancialYear = year }));
    }

    /// <summary>
    /// Given a period or basis that doesn't exist
    /// When the report is requested
    /// Then the request is rejected.
    /// </summary>
    [Theory]
    [InlineData(99, 0)]
    [InlineData(0, 99)]
    public async Task Handle_UnknownPeriodOrBasis_IsABadRequest(int period, int basis)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Handle(new((PerformancePeriod)period, (PerformanceBasis)basis)));
    }

    #endregion

    #region Value only

    /// <summary>
    /// Given a pound account with an exchange rate, one without a tag, and a measured one
    /// When the report is requested
    /// Then the unmeasured ones only count towards what wasn't measured, in the user's currency.
    /// </summary>
    [Fact]
    public async Task Handle_ValueOnly_CountsOnlyAsNotMeasured()
    {
        SetRate("GBP", 2m);
        AddSavings(new(2024, 7, 1), _nov2026);
        AddTransaction(AddAccount(AccountType.Savings, "Pounds", currency: "GBP"), new(2024, 7, 1), 100m);
        AddTransaction(AddAccount(AccountType.Superannuation, "Hand kept", tagged: false), new(2024, 7, 1), 50m);

        var result = await Handle(Nominal(PerformancePeriod.OneYear));

        var pounds = result.Instruments.Single(i => i.Name == "Pounds");
        Assert.False(pounds.IsMeasured);
        Assert.Equal((100m, "GBP"), (pounds.Value, pounds.Currency));
        Assert.Null(pounds.Start);
        Assert.Null(pounds.End);
        Assert.Null(pounds.TimeWeighted);
        Assert.Null(pounds.Gain);

        Assert.Equal([200m, 50m], result.Classes.Select(c => c.NotMeasured));
        Assert.Equal([1290m, 0m], result.Classes.Select(c => c.Value));
        Assert.Null(result.Classes[1].End);
        Assert.Equal(250m, result.Total.NotMeasured);
        Assert.Equal(1290m, result.Total.Value);
        Assert.Equal(_nov2026, result.Total.End);
    }

    /// <summary>
    /// Given a pound account with no exchange rate
    /// When the report is requested
    /// Then its value isn't in what wasn't measured, and it says why.
    /// </summary>
    [Fact]
    public async Task Handle_NoExchangeRate_LeavesTheAmountOutWithANote()
    {
        AddTransaction(AddAccount(AccountType.Savings, "Pounds", currency: "GBP"), new(2024, 7, 1), 100m);

        var result = await Handle(new());

        Assert.Equal(0m, result.Classes.Single().NotMeasured);
        Assert.Equal(100m, result.Instruments.Single().Value);
        Assert.Equal(NoRateNote, result.Instruments.Single().Notes[^1]);
    }

    /// <summary>
    /// Given an unmeasured account that is empty
    /// When the report is requested
    /// Then it is left out.
    /// </summary>
    [Fact]
    public async Task Handle_WorthlessValueOnly_IsLeftOut()
    {
        AddAccount(AccountType.Savings, "Empty", tagged: false);

        var result = await Handle(new());

        Assert.Empty(result.Instruments);
        Assert.Empty(result.Classes);
    }

    #endregion

    #region Income

    /// <summary>
    /// Given interest under a child of the interest tag
    /// When the report is requested
    /// Then it counts as interest, not as money put in.
    /// </summary>
    [Fact]
    public async Task Handle_ChildOfTheInterestTag_CountsAsInterest()
    {
        _tagRelationships.Add(new() { Id = BonusInterestTag, ParentId = InterestTag });

        var account = AddAccount(AccountType.Savings);
        AddTransaction(account, new(2025, 7, 1), 1000m);
        AddTransaction(account, _jun2026, 50m, BonusInterestTag);

        var cash = (await Handle(Nominal(PerformancePeriod.OneYear))).Classes.Single();

        Assert.Equal(50m, cash.Interest);
        Assert.Equal(1000m, cash.NetPutIn);
        Assert.Equal(50m, cash.Gain);
    }

    /// <summary>
    /// Given interest on the day a period starts, inside it, and after the total's earlier end
    /// When the report is requested
    /// Then each figure counts only what fell after its start and up to its end.
    /// </summary>
    [Fact]
    public async Task Handle_Income_CountsWithinEachFiguresWindow()
    {
        AddSuper(new(2024, 7, 1));

        var account = AddAccount(AccountType.Savings);
        AddTransaction(account, new(2024, 7, 1), 1000m);
        AddTransaction(account, _jun2025, 1m, InterestTag);
        AddTransaction(account, new(2025, 11, 30), 2m, InterestTag);
        AddTransaction(account, _jun2026, 4m, InterestTag);
        AddTransaction(account, _nov2026, 8m, InterestTag);

        var result = await Handle(Nominal(PerformancePeriod.OneYear));

        Assert.Equal(12m, result.Classes[0].Interest);
        Assert.Equal(12m, result.Instruments[0].Interest);
        Assert.Equal(6m, result.Total.Interest);
        Assert.Equal(0m, result.Classes[1].Interest);
    }

    /// <summary>
    /// Given a holding stored with a padded symbol, paying cash and reinvested dividends
    /// When the report is requested
    /// Then it is valued from prices for its symbol and exchange only, and its dividends are income.
    /// </summary>
    [Fact]
    public async Task Handle_Shares_MatchesPricesAndCountsDividends()
    {
        AddPrices("ABC", "US", 999m);
        AddPrices("ABC", "AU", 50m);
        AddPrices("XYZ", "AU", 777m);

        AddHolding("ABC  ", "AU",
            StockTransaction(new(2025, 7, 1), StockTransactionKind.Trade, 10, 50m),
            StockTransaction(new(2025, 9, 1), StockTransactionKind.Dividend, 0, 0m, 30m),
            StockTransaction(new(2026, 3, 1), StockTransactionKind.DividendReinvestment, 1, 50m));

        var shares = (await Handle(Nominal(PerformancePeriod.OneYear))).Classes.Single();

        Assert.Equal(InvestmentClass.Shares, shares.Class);
        Assert.Equal(550m, shares.Value);
        Assert.Equal(80m, shares.Dividends);
        Assert.Equal(50m, shares.DividendsReinvested);
        Assert.Equal(0m, shares.Interest);
        Assert.Equal(470m, shares.NetPutIn);
        Assert.Equal(80m, shares.Gain);
    }

    #endregion

    #region Financial years and growth

    /// <summary>
    /// Given an account opened part way through a financial year, with data part way into another
    /// When a one-year report is requested
    /// Then every full year has a return, whatever the period, and the part years can still be chosen.
    /// </summary>
    [Fact]
    public async Task Handle_FinancialYears_AreEveryFullYear()
    {
        AddSavings(new(2023, 9, 15), _nov2026);

        var result = await Handle(Nominal(PerformancePeriod.OneYear));

        Assert.Equal([2025, 2026], result.FinancialYears.Select(y => y.Year));
        Assert.All(result.FinancialYears, y => Assert.Equal(InvestmentClass.Cash, y.Class));
        Assert.Equal([2024, 2025, 2026, 2027], result.AvailableFinancialYears);
    }

    /// <summary>
    /// Given inflation of 1% a quarter
    /// When the report is requested on each basis
    /// Then only the real one takes inflation off, and says how far the data goes.
    /// </summary>
    [Fact]
    public async Task Handle_Basis_AppliesToEveryReturn()
    {
        AddSavings(new(2024, 7, 1), _jun2026);

        var nominal = await Handle(Nominal(PerformancePeriod.OneYear));
        var real = await Handle(new() { Period = PerformancePeriod.OneYear });

        var inflation = Math.Pow(1.01, 4);
        Assert.Equal((1 + nominal.Total.TimeWeighted!.Value) / inflation, 1 + real.Total.TimeWeighted!.Value, 8);
        Assert.Equal((1 + nominal.FinancialYears[^1].Return) / inflation, 1 + real.FinancialYears[^1].Return, 8);
        Assert.Equal(nominal.Growth.Single().Points[^1].Value / inflation, real.Growth.Single().Points[^1].Value, 8);
        Assert.Null(nominal.CpiTo);
        Assert.Equal("2026-Q3", real.CpiTo);
    }

    /// <summary>
    /// Given a period of a year
    /// When the report is requested
    /// Then each class's growth starts at 1 and has a point for each month-end to its end.
    /// </summary>
    [Fact]
    public async Task Handle_Growth_HasAPointForEachMonthEnd()
    {
        AddSavings(new(2024, 7, 1), _jun2026);

        var growth = (await Handle(Nominal(PerformancePeriod.OneYear))).Growth.Single();

        Assert.Equal(InvestmentClass.Cash, growth.Class);
        Assert.Equal(13, growth.Points.Count);
        Assert.Equal(new GrowthPoint(_jun2025, 1), growth.Points[0]);
        Assert.Equal(_jun2026, growth.Points[^1].Month);
    }

    /// <summary>
    /// Given inflation data that starts after the account does
    /// When the report since the start is requested
    /// Then real returns are unavailable, with a note, and nominal ones aren't affected.
    /// </summary>
    [Fact]
    public async Task Handle_InflationStartsLate_HasNoRealReturns()
    {
        SetInflation(2025);
        AddSavings(new(2023, 7, 1), _jun2026);

        var real = await Handle(new() { Period = PerformancePeriod.SinceFirst });
        var nominal = await Handle(Nominal(PerformancePeriod.SinceFirst));

        Assert.Null(real.Classes.Single().TimeWeighted);
        Assert.Equal(1360m, real.Classes.Single().Value);
        Assert.Equal([NoInflationNote], real.Instruments.Single().Notes);
        Assert.Empty(real.Growth);
        Assert.Equal([2026], real.FinancialYears.Select(y => y.Year));

        Assert.NotNull(nominal.Classes.Single().TimeWeighted);
        Assert.Empty(nominal.Instruments.Single().Notes);
        Assert.Equal([2024, 2025, 2026], nominal.FinancialYears.Select(y => y.Year));
    }

    #endregion

    private Task<InvestmentPerformanceReport> Handle(GetInvestmentPerformance query)
    {
        var handler = new GetInvestmentPerformanceHandler(
            QueryableHelper.CreateAsyncQueryable(_accounts),
            QueryableHelper.CreateAsyncQueryable(_holdings),
            QueryableHelper.CreateAsyncQueryable(_transactions),
            QueryableHelper.CreateAsyncQueryable(_tagRelationships),
            QueryableHelper.CreateAsyncQueryable(_prices),
            _mocks.ReportReaderMock.Object,
            _referenceDataMock.Object,
            _currencyConverterMock.Object,
            _mocks.User);

        return handler.Handle(query, TestContext.Current.CancellationToken).AsTask();
    }

    private static GetInvestmentPerformance Nominal(PerformancePeriod period) => new() { Period = period, Basis = PerformanceBasis.Nominal };

    /// <summary>
    /// A savings account with 1,000 deposited, then interest of 10 at each month-end.
    /// </summary>
    private LogicalAccount AddSavings(DateOnly opened, DateOnly last, string name = "Savings")
    {
        var account = AddAccount(AccountType.Savings, name);
        AddTransaction(account, opened, 1000m);

        for (var month = opened.ToEndOfMonth(); month <= last; month = month.AddDays(1).ToEndOfMonth())
        {
            AddTransaction(account, month, 10m, InterestTag);
        }

        return account;
    }

    /// <summary>
    /// A super account with a contribution of 10,000, earnings of 1,000 each 30 June to 2026, and a fee since.
    /// </summary>
    private LogicalAccount AddSuper(DateOnly opened)
    {
        var account = AddAccount(AccountType.Superannuation, "Super");
        AddTransaction(account, opened, 10000m, ContributionTag);

        for (var year = opened.Year + 1; year <= 2026; year++)
        {
            AddTransaction(account, new(year, 6, 30), 1000m);
        }

        AddTransaction(account, new(2026, 11, 15), -5m);

        return account;
    }

    private LogicalAccount AddAccount(AccountType accountType, string name = "Savings", DateOnly? closed = null, string currency = "AUD", bool tagged = true)
    {
        var id = Guid.NewGuid();
        var isSuper = accountType == AccountType.Superannuation;
        AccountTagPurpose purpose = new() { InstrumentId = id, Purpose = isSuper ? TagPurpose.EmployerContribution : TagPurpose.Interest, TagId = isSuper ? ContributionTag : InterestTag };

        var account = new LogicalAccount(id, [])
        {
            Name = name,
            AccountType = accountType,
            Currency = currency,
            ClosedDate = closed,
            Owners = [new InstrumentOwner { UserId = _mocks.User.Id }],
            TagPurposes = tagged ? [purpose] : [],
        };

        _accounts.Add(account);

        return account;
    }

    private void AddTransaction(LogicalAccount account, DateOnly date, decimal amount, int? tagId = null)
    {
        var transaction = DomainTransaction.Create(account.Id, null, amount, null, date.ToDateTime(new(12, 0)), null, "Test", null);
        if (tagId is not null) transaction.AddOrUpdateSplit(new DomainTag(tagId.Value) { Name = "Tag", FamilyId = _mocks.User.FamilyId });

        _transactions.Add(transaction);
        account.Balance += amount;
    }

    private void AddHolding(string symbol, string exchange, params StockTransaction[] transactions) =>
        _holdings.Add(new StockHolding(Guid.NewGuid())
        {
            Name = "Holding",
            Symbol = new StockSymbolEntity(symbol, exchange),
            Currency = "AUD",
            Owners = [new InstrumentOwner { UserId = _mocks.User.Id }],
            Transactions = transactions,
        });

    private static StockTransaction StockTransaction(DateOnly date, StockTransactionKind kind, int quantity, decimal price, decimal? amount = null, TransactionType type = TransactionType.Credit) => new(Guid.NewGuid())
    {
        TransactionDate = new(date.ToDateTime(new(12, 0)), TimeSpan.FromHours(10)),
        TransactionType = type,
        Kind = kind,
        Quantity = quantity,
        Price = price,
        Amount = amount,
    };

    /// <summary>
    /// The same price at each month-end from June 2025 to June 2026.
    /// </summary>
    private void AddPrices(string symbol, string exchange, decimal price)
    {
        for (var month = _jun2025; month <= _jun2026; month = month.AddDays(1).ToEndOfMonth())
        {
            _prices.Add(new() { Symbol = symbol, Exchange = exchange, Date = month, Price = price });
        }
    }

    private void SetRate(string currency, decimal rate) =>
        _currencyConverterMock.Setup(c => c.Convert(It.IsAny<decimal>(), currency, It.IsAny<CancellationToken>())).ReturnsAsync((decimal amount, string _, CancellationToken _) => amount * rate);

    /// <summary>
    /// Inflation of 1% a quarter from the start of a year to September 2026.
    /// </summary>
    private void SetInflation(int firstYear) =>
        _referenceDataMock.Setup(r => r.GetCpiChanges(It.IsAny<CancellationToken>())).ReturnsAsync(
            Enumerable.Range(0, (2026 - firstYear) * 4 + 3).Select(q => new CpiChange { Quarter = new(firstYear + q / 4, q % 4 + 1), ChangePercent = 1m }).ToList());

    /// <summary>
    /// The balance at each month-end to December 2026, as the database reports them.
    /// </summary>
    private IEnumerable<MonthlyBalance> Balances(Guid accountId, DateOnly start)
    {
        var rows = _transactions.Where(t => t.AccountId == accountId).Select(t => (Date: DateOnly.FromDateTime(t.TransactionTime), t.Amount)).ToList();
        List<MonthlyBalance> balances = [];

        if (rows.Count == 0) return balances;

        var first = rows.Min(r => r.Date);

        for (var month = (first > start ? first : start).ToEndOfMonth(); month <= new DateOnly(2026, 12, 31); month = month.AddDays(1).ToEndOfMonth())
        {
            balances.Add(new() { PeriodEnd = month, Balance = rows.Where(r => r.Date <= month).Sum(r => r.Amount) });
        }

        return balances;
    }

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");
}
