#nullable enable
using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Reports;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Reports.Models;
using Asm.MooBank.Modules.Reports.Services;

namespace Asm.MooBank.Modules.Reports.Tests.Services;

/// <summary>
/// Unit tests for <see cref="AccountSeriesBuilder"/>.
/// </summary>
[Trait("Category", "Unit")]
public class AccountSeriesBuilderTests
{
    private const int InterestTag = 1;
    private const int EmployerTag = 2;
    private const int PersonalTag = 3;
    private const int TaxTag = 4;
    private const int InsuranceTag = 5;
    private const int OtherTag = 99;

    private const string ForeignNote = "Held in GBP. Returns aren't calculated for foreign currencies.";
    private const string NoInterestTagNote = "Set an interest tag on this account to measure its return.";
    private const string HandKeptNote = "Balance is updated by hand, so contributions can't be separated from earnings.";
    private const string DeductionsNote = "Contributions tax and insurance count against the return until their tags are set.";
    private const string LargeTransactionNote = "A large untagged transaction counts as a return. If it was a rollover or withdrawal, tag it as a contribution.";
    private const string NoFinancialYearNote = "There isn't a full financial year of data yet.";
    private const string NoCompleteMonthNote = "There isn't a complete month of data yet.";

    private static readonly DateOnly _lastCompleteMonth = new(2026, 11, 30);

    private static readonly Dictionary<TagPurpose, IReadOnlySet<int>> _savingsTags = new() { [TagPurpose.Interest] = new HashSet<int> { InterestTag } };

    private static readonly Dictionary<TagPurpose, IReadOnlySet<int>> _superTags = new()
    {
        [TagPurpose.EmployerContribution] = new HashSet<int> { EmployerTag },
        [TagPurpose.PersonalContribution] = new HashSet<int> { PersonalTag },
        [TagPurpose.ContributionsTax] = new HashSet<int> { TaxTag },
        [TagPurpose.Insurance] = new HashSet<int> { InsuranceTag },
    };

    #region Savings

    /// <summary>
    /// Given a savings account with interest, a deposit and a withdrawal
    /// When its series is built
    /// Then the interest is income, and only the deposit and withdrawal are flows.
    /// </summary>
    [Fact]
    public void Build_Savings_InterestIsIncomeAndTheRestAreFlows()
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 500m), Row(new(2025, 1, 20), -200m, OtherTag), Row(new(2025, 1, 31), 10m, InterestTag)]);

        Assert.True(result.IsMeasured);
        Assert.Equal(InvestmentClass.Cash, result.Class);
        Assert.Equal([new CashFlow(new(2025, 1, 5), 500m), new CashFlow(new(2025, 1, 20), -200m)], result.Series!.Flows);
        Assert.Equal([new IncomeItem(new(2025, 1, 31), 10m, false)], result.Income);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given a credit split between interest and something untagged
    /// When its series is built
    /// Then only the untagged part is a flow.
    /// </summary>
    [Fact]
    public void Build_SavingsSplitCredit_SeparatesInterestFromFlow()
    {
        DateOnly date = new(2025, 1, 31);

        var result = BuildSavings([new(date, 150m, null, [new(100m, [InterestTag]), new(50m, [])])]);

        Assert.Equal([new CashFlow(date, 50m)], result.Series!.Flows);
        Assert.Equal([new IncomeItem(date, 100m, false)], result.Income);
    }

    /// <summary>
    /// Given interest that was taken back
    /// When its series is built
    /// Then it is neither a flow nor income, so it reduces the return.
    /// </summary>
    [Fact]
    public void Build_SavingsInterestDebit_IsNotFlowOrIncome()
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 500m), Row(new(2025, 1, 31), -10m, InterestTag)]);

        Assert.Equal([new CashFlow(new(2025, 1, 5), 500m)], result.Series!.Flows);
        Assert.Empty(result.Income);
    }

    /// <summary>
    /// Given transactions up to a date
    /// When the series of a savings account is built
    /// Then it ends at that month-end, or the last complete month if that is earlier.
    /// </summary>
    [Theory]
    [InlineData("2025-03-12", "2025-03-31")]
    [InlineData("2026-12-20", "2026-11-30")]
    public void Build_Savings_EndsWithLastTransaction(string last, string expected)
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 500m), Row(Date(last), 10m, InterestTag)]);

        Assert.Equal(Date(expected), result.End);
    }

    /// <summary>
    /// Given a savings account with no transactions, or none before the end of the last complete month
    /// When its series is built
    /// Then only its value is shown.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Build_SavingsWithoutACompleteMonth_IsValueOnly(bool hasTransaction)
    {
        var result = BuildSavings(hasTransaction ? [Row(new(2026, 12, 5), 500m)] : []);

        AssertValueOnly(NoCompleteMonthNote, result);
    }

    #endregion

    /// <summary>
    /// Given an opening balance or balance adjustment tagged as interest
    /// When a series is built
    /// Then all of it is a flow.
    /// </summary>
    [Theory]
    [InlineData(AccountType.Savings, TransactionSubType.OpeningBalance)]
    [InlineData(AccountType.Savings, TransactionSubType.BalanceAdjustment)]
    [InlineData(AccountType.Superannuation, TransactionSubType.OpeningBalance)]
    [InlineData(AccountType.Superannuation, TransactionSubType.BalanceAdjustment)]
    public void Build_Adjustment_IsAlwaysAFlow(AccountType accountType, TransactionSubType subType)
    {
        AccountTransactionRow[] rows = [new(new(2025, 1, 5), 1000m, subType, [new(1000m, [InterestTag])]), Row(new(2025, 6, 30), 10m, InterestTag)];

        var result = accountType == AccountType.Savings ? BuildSavings(rows) : BuildSuper(rows);

        Assert.Equal([new CashFlow(new(2025, 1, 5), 1000m)], result.Series!.Flows);
        Assert.DoesNotContain(result.Income, i => i.Amount == 1000m);
    }

    #region Super

    /// <summary>
    /// Given a super account with every sort of transaction
    /// When its series is built
    /// Then contributions are money in, contributions tax and insurance are money out, and the rest is return.
    /// </summary>
    [Fact]
    public void Build_Super_OnlyContributionsAndTheirDeductionsAreFlows()
    {
        var result = BuildSuper([
            Row(new(2025, 6, 1), 1000m, EmployerTag),
            Row(new(2025, 6, 2), 200m, PersonalTag),
            Row(new(2025, 6, 3), -150m, TaxTag),
            Row(new(2025, 6, 4), -20m, InsuranceTag),
            Row(new(2025, 6, 5), -5m, OtherTag),
            Row(new(2025, 6, 30), 80m)]);

        Assert.Equal(InvestmentClass.Super, result.Class);
        Assert.Equal(
            [new CashFlow(new(2025, 6, 1), 1000m), new CashFlow(new(2025, 6, 2), 200m), new CashFlow(new(2025, 6, 3), -150m), new CashFlow(new(2025, 6, 4), -20m)],
            result.Series!.Flows);
        Assert.Empty(result.Income);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given earnings on 30 June 2026 and contributions, and perhaps fees, until November
    /// When the series is built
    /// Then it ends on 30 June, and keeps the later contributions.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Build_Super_EndsWithLastFinancialYearOfEarnings(bool withFees)
    {
        List<AccountTransactionRow> rows = [Row(new(2026, 1, 15), 1000m, EmployerTag), Row(new(2026, 6, 30), 80m), Row(new(2026, 11, 15), 1000m, EmployerTag)];
        if (withFees) rows.Add(Row(new(2026, 11, 20), -5m));

        var result = BuildSuper(rows);

        Assert.Equal(new DateOnly(2026, 6, 30), result.End);
        Assert.Contains(new CashFlow(new(2026, 11, 15), 1000m), result.Series!.Flows);
    }

    /// <summary>
    /// Given earnings dated 30 June when June isn't yet a complete month
    /// When the series is built
    /// Then it ends on the 30 June before.
    /// </summary>
    [Fact]
    public void Build_SuperJuneIncomplete_EndsAYearEarlier()
    {
        var result = BuildSuper([Row(new(2025, 1, 15), 1000m, EmployerTag), Row(new(2025, 6, 30), 80m), Row(new(2026, 6, 30), 90m)], lastCompleteMonth: new(2026, 5, 31));

        Assert.Equal(new DateOnly(2025, 6, 30), result.End);
    }

    /// <summary>
    /// Given a super account missing its contributions tax tag, insurance tag or both
    /// When its series is built
    /// Then it is measured, with a note.
    /// </summary>
    [Theory]
    [InlineData(TagPurpose.ContributionsTax)]
    [InlineData(TagPurpose.Insurance)]
    [InlineData(TagPurpose.ContributionsTax, TagPurpose.Insurance)]
    public void Build_SuperWithoutDeductionTags_IsMeasuredWithNote(params TagPurpose[] missing)
    {
        var tags = _superTags.Where(t => !missing.Contains(t.Key)).ToDictionary();

        var result = BuildSuper([Row(new(2025, 6, 1), 1000m, EmployerTag), Row(new(2025, 6, 30), 80m)], tags);

        Assert.True(result.IsMeasured);
        Assert.Equal([DeductionsNote], result.Notes);
    }

    /// <summary>
    /// Given super emptied by a transfer
    /// When its performance is calculated until then
    /// Then the transfer is money out, and only the earnings are return.
    /// </summary>
    [Fact]
    public void Build_SuperTransferredOut_IsNotALoss()
    {
        var super = BuildSuper([Row(new(2024, 6, 1), 1000m, EmployerTag), Row(new(2024, 6, 30), 100m), new(new(2025, 3, 10), -1100m, TransactionSubType.Transfer, [new(1100m, [])])]);

        var result = PerformanceCalculator.Calculate(super.Series!, new(2024, 5, 31), new(2025, 3, 31), InflationIndex.None);

        Assert.Equal(0.1, result.TimeWeighted!.Value, 8);
        Assert.Equal(100m, result.Gain);
        Assert.Empty(super.Notes);
    }

    /// <summary>
    /// Given a transfer into super, tagged as something else
    /// When its series is built
    /// Then all of it is a flow.
    /// </summary>
    [Fact]
    public void Build_SuperTransferredIn_IsAFlow()
    {
        var result = BuildSuper([new(new(2025, 6, 1), 1000m, TransactionSubType.Transfer, [new(1000m, [OtherTag])]), Row(new(2025, 6, 30), 80m)]);

        Assert.Equal([new CashFlow(new(2025, 6, 1), 1000m)], result.Series!.Flows);
    }

    /// <summary>
    /// Given a withdrawal tagged as a contribution
    /// When its series is built
    /// Then it is money out, however large.
    /// </summary>
    [Theory]
    [InlineData(EmployerTag)]
    [InlineData(PersonalTag)]
    public void Build_SuperWithdrawalTaggedAsContribution_IsMoneyOut(int tagId)
    {
        var result = BuildSuper([Row(new(2025, 5, 1), 1000m, EmployerTag), Row(new(2025, 6, 10), -900m, tagId), Row(new(2025, 6, 30), 80m)]);

        Assert.Equal([new CashFlow(new(2025, 5, 1), 1000m), new CashFlow(new(2025, 6, 10), -900m)], result.Series!.Flows);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given untagged transactions of some share of the balance at the previous month-end
    /// When the series is built
    /// Then they count as return, with one note if any is more than 25% of it.
    /// </summary>
    [Theory]
    [InlineData(300, true)]
    [InlineData(-300, true)]
    [InlineData(250, false)]
    [InlineData(100, false)]
    public void Build_SuperUntaggedTransaction_HasOneNoteWhenLarge(int amount, bool expected)
    {
        var result = BuildSuper([Row(new(2025, 5, 1), 1000m, EmployerTag), Row(new(2025, 6, 10), amount), Row(new(2025, 6, 30), amount)]);

        Assert.Equal([new CashFlow(new(2025, 5, 1), 1000m)], result.Series!.Flows);
        Assert.Equal(expected ? [LargeTransactionNote] : [], result.Notes);
    }

    /// <summary>
    /// Given a year's earnings of more than 25% of the balance, tagged as something other than a contribution
    /// When the series is built
    /// Then they count as return without a note.
    /// </summary>
    [Fact]
    public void Build_SuperLargeTaggedReturn_HasNoNote()
    {
        var result = BuildSuper([Row(new(2025, 5, 1), 1000m, EmployerTag), Row(new(2025, 6, 30), 300m, OtherTag)]);

        Assert.Equal([new CashFlow(new(2025, 5, 1), 1000m)], result.Series!.Flows);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given super with no contribution tag
    /// When its series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_SuperWithoutContributionTag_IsValueOnly()
    {
        var result = BuildSuper([Row(new(2025, 6, 1), 1000m, EmployerTag), Row(new(2025, 6, 30), 80m)], []);

        AssertValueOnly(HandKeptNote, result);
    }

    /// <summary>
    /// Given super whose importer identified its contributions
    /// When its series is built, with or without tags
    /// Then the whole of each is a flow, and the earnings are its return.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Build_SuperWithImportedContributions_IsMeasured(bool tagged)
    {
        var result = BuildSuper([new(new(2025, 6, 1), 1000m, null, [new(1000m, [OtherTag])], true), Row(new(2025, 6, 30), 80m)], tagged ? null : []);

        Assert.True(result.IsMeasured);
        Assert.Equal(new DateOnly(2025, 6, 30), result.End);
        Assert.Equal([new CashFlow(new(2025, 6, 1), 1000m)], result.Series!.Flows);
        Assert.Equal(tagged ? [] : [DeductionsNote], result.Notes);
    }

    /// <summary>
    /// Given super with nothing but contributions and adjustments
    /// When its series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_SuperWithoutEarnings_IsValueOnly()
    {
        var result = BuildSuper([Row(new(2025, 6, 1), 1000m, EmployerTag), new(new(2025, 6, 30), 80m, TransactionSubType.BalanceAdjustment, [new(80m, [])])]);

        AssertValueOnly(HandKeptNote, result);
    }

    /// <summary>
    /// Given super with fees but no 30 June yet
    /// When its series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_SuperWithoutAFinancialYearEnd_IsValueOnly()
    {
        var result = BuildSuper([Row(new(2025, 8, 1), 1000m, EmployerTag), Row(new(2025, 9, 1), -5m)]);

        AssertValueOnly(NoFinancialYearNote, result);
    }

    /// <summary>
    /// Given super that closed part way through a financial year with money left in it
    /// When its series is built
    /// Then it ends when it closed.
    /// </summary>
    [Fact]
    public void Build_SuperClosedWithBalance_EndsWhenItCloses()
    {
        var result = BuildSuper([Row(new(2024, 6, 1), 1000m, EmployerTag), Row(new(2024, 6, 30), 80m), Row(new(2025, 2, 1), -5m)], closed: new(2025, 3, 10));

        Assert.Equal(new DateOnly(2025, 3, 31), result.End);
        Assert.Equal(1075m, result.Series!.ValueAt(new(2025, 2, 28)));
        Assert.Equal(0m, result.Series.ValueAt(new(2025, 3, 31)));
        Assert.Equal(new CashFlow(new(2025, 3, 10), -1075m), result.Series.Flows[^1]);
    }

    /// <summary>
    /// Given super emptied by a transfer months before it was closed
    /// When its series is built
    /// Then it ends with the transfer.
    /// </summary>
    [Fact]
    public void Build_SuperEmptiedBeforeClosing_EndsWithLastTransaction()
    {
        var result = BuildSuper([Row(new(2024, 6, 1), 1000m, EmployerTag), Row(new(2024, 6, 30), 100m), new(new(2025, 3, 10), -1100m, TransactionSubType.Transfer, [new(1100m, [])])], closed: new(2025, 9, 1));

        Assert.Equal(new DateOnly(2025, 3, 31), result.End);
    }

    /// <summary>
    /// Given super still open but emptied part way through a financial year
    /// When its series is built
    /// Then it is still valued after its end, for the figures it is combined into.
    /// </summary>
    [Fact]
    public void Build_OpenSuperEmptiedMidYear_IsValuedAfterItsEnd()
    {
        var result = BuildSuper([Row(new(2024, 6, 1), 1000m, EmployerTag), Row(new(2024, 6, 30), 100m), new(new(2025, 3, 10), -1100m, TransactionSubType.Transfer, [new(1100m, [])])]);

        Assert.Equal(new DateOnly(2024, 6, 30), result.End);
        Assert.Equal(1100m, result.Series!.ValueAt(new(2025, 2, 28)));
        Assert.Equal(0m, result.Series.ValueAt(new(2025, 3, 31)));
    }

    /// <summary>
    /// Given contributions tax or insurance paid back
    /// When the series is built
    /// Then the refund is money in.
    /// </summary>
    [Theory]
    [InlineData(TaxTag)]
    [InlineData(InsuranceTag)]
    public void Build_SuperDeductionRefund_IsMoneyIn(int tagId)
    {
        var result = BuildSuper([Row(new(2025, 6, 10), 20m, tagId), Row(new(2025, 6, 30), 80m)]);

        Assert.Equal([new CashFlow(new(2025, 6, 10), 20m)], result.Series!.Flows);
    }

    /// <summary>
    /// Given a credit split between a contribution and something untagged
    /// When the series is built
    /// Then only the contribution is a flow.
    /// </summary>
    [Fact]
    public void Build_SuperSplitCredit_SeparatesContributionFromReturn()
    {
        var result = BuildSuper([new(new(2025, 6, 30), 150m, null, [new(100m, [EmployerTag]), new(50m, [])])]);

        Assert.True(result.IsMeasured);
        Assert.Equal([new CashFlow(new(2025, 6, 30), 100m)], result.Series!.Flows);
    }

    #endregion

    #region Open and closed

    /// <summary>
    /// Given an account closed with money left in it
    /// When its series is built
    /// Then the money leaves on the day it closed.
    /// </summary>
    [Fact]
    public void Build_ClosedWithBalance_RemainderLeavesOnClosing()
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 25m)], closed: new(2025, 3, 10));

        Assert.False(result.IsOpen);
        Assert.Equal(new DateOnly(2025, 3, 31), result.End);
        Assert.Equal([new CashFlow(new(2025, 1, 5), 25m), new CashFlow(new(2025, 3, 10), -25m)], result.Series!.Flows);
        Assert.Equal(25m, result.Series.ValueAt(new(2025, 2, 28)));
        Assert.Equal(0m, result.Series.ValueAt(new(2025, 3, 31)));
        Assert.Equal(0m, result.Series.ValueAt(new(2025, 4, 30)));
        Assert.Equal(0m, result.CurrentValue);
    }

    /// <summary>
    /// Given an account that earned 5%, was emptied, and was closed a year later
    /// When its performance is calculated to the end of its series
    /// Then the year it sat empty doesn't dilute the return.
    /// </summary>
    [Fact]
    public void Build_EmptiedBeforeClosing_EndsWithLastTransaction()
    {
        DateOnly start = new(2023, 12, 31), emptied = new(2024, 12, 31);
        var account = BuildSavings([new(start, 10000m, TransactionSubType.OpeningBalance, [new(10000m, [])]), Row(emptied, 500m, InterestTag), Row(emptied, -10500m)], closed: new(2025, 12, 20));

        var result = PerformanceCalculator.Calculate(account.Series!, start, account.End!.Value, InflationIndex.None);

        Assert.Equal(emptied, account.End);
        Assert.Equal(0.05, result.TimeWeighted!.Value, 3);
        Assert.Equal(0.05, result.MoneyWeighted!.Value, 3);
    }

    /// <summary>
    /// Given an account with a withdrawal recorded months after it closed
    /// When its series is built
    /// Then the money doesn't leave twice.
    /// </summary>
    [Fact]
    public void Build_TransactionAfterClosing_IsIgnored()
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 25m), Row(new(2025, 5, 1), -25m)], closed: new(2025, 3, 10));

        Assert.Equal(new DateOnly(2025, 3, 31), result.End);
        Assert.Equal([new CashFlow(new(2025, 1, 5), 25m), new CashFlow(new(2025, 3, 10), -25m)], result.Series!.Flows);
    }

    /// <summary>
    /// Given an account that hasn't been closed
    /// When its series is built
    /// Then it counts as open only if there is money in it.
    /// </summary>
    [Theory]
    [InlineData(-500, false)]
    [InlineData(-100, true)]
    public void Build_NotClosed_IsOpenWhenItHasABalance(int withdrawal, bool expected)
    {
        var result = BuildSavings([Row(new(2025, 1, 5), 500m), Row(new(2025, 2, 5), withdrawal)]);

        Assert.Equal(expected, result.IsOpen);
        Assert.Equal(500m + withdrawal, result.CurrentValue);
    }

    /// <summary>
    /// Given balances that are out of order and missing a month
    /// When a series is built
    /// Then every month-end up to its end has a value.
    /// </summary>
    [Fact]
    public void Build_MissingBalance_CarriesTheLastOneForward()
    {
        MonthlyBalance[] balances = [new() { PeriodEnd = new(2025, 3, 31), Balance = 510m }, new() { PeriodEnd = new(2025, 1, 31), Balance = 500m }];

        var result = AccountSeriesBuilder.Build(Account(AccountType.Savings, 510m), balances, [Row(new(2025, 1, 5), 500m), Row(new(2025, 3, 31), 10m, InterestTag)], _savingsTags, "AUD", _lastCompleteMonth);

        Assert.Equal(new DateOnly(2025, 1, 31), result.Series!.FirstValuation);
        Assert.Equal(500m, result.Series.ValueAt(new(2025, 2, 28)));
        Assert.Equal(510m, result.Series.ValueAt(new(2025, 3, 31)));
    }

    #endregion

    #region Value only

    /// <summary>
    /// Given an account in another currency, with no tags either
    /// When its series is built
    /// Then the currency is the reason only its value is shown.
    /// </summary>
    [Theory]
    [InlineData(AccountType.Savings)]
    [InlineData(AccountType.Superannuation)]
    public void Build_ForeignCurrency_IsValueOnly(AccountType accountType)
    {
        var account = Account(accountType, 500m, currency: "GBP");

        var result = AccountSeriesBuilder.Build(account, [], [], new Dictionary<TagPurpose, IReadOnlySet<int>>(), "AUD", _lastCompleteMonth);

        AssertValueOnly(ForeignNote, result);
        Assert.Equal("GBP", result.Currency);
        Assert.Equal(500m, result.CurrentValue);
    }

    /// <summary>
    /// Given a savings account with no interest tag
    /// When its series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_SavingsWithoutInterestTag_IsValueOnly()
    {
        AssertValueOnly(NoInterestTagNote, BuildSavings([Row(new(2025, 1, 5), 500m)], tags: []));
    }

    #endregion

    /// <summary>
    /// Given a savings account earning 1% a month, with a deposit
    /// When its performance is calculated
    /// Then the return is the interest, and the deposit is money put in.
    /// </summary>
    [Fact]
    public void Build_Savings_CalculatesInterestAsTheReturn()
    {
        var account = BuildSavings([
            new(new(2025, 1, 1), 1000m, TransactionSubType.OpeningBalance, [new(1000m, [])]),
            Row(new(2025, 1, 31), 10m, InterestTag),
            Row(new(2025, 2, 28), 500m),
            Row(new(2025, 2, 28), 10.10m, InterestTag)]);

        var result = PerformanceCalculator.Calculate(account.Series!, new(2024, 12, 31), account.End!.Value, InflationIndex.None);

        Assert.Equal(0.0201, result.TimeWeighted!.Value, 8);
        Assert.Equal(1500m, result.NetPutIn);
        Assert.Equal(20.10m, result.Gain);
    }

    private static InstrumentPerformanceSeries BuildSavings(IReadOnlyList<AccountTransactionRow> rows, Dictionary<TagPurpose, IReadOnlySet<int>>? tags = null, DateOnly? closed = null) =>
        AccountSeriesBuilder.Build(Account(AccountType.Savings, rows.Sum(r => r.Amount), closed), Balances(rows), rows, tags ?? _savingsTags, "AUD", _lastCompleteMonth);

    private static InstrumentPerformanceSeries BuildSuper(IReadOnlyList<AccountTransactionRow> rows, Dictionary<TagPurpose, IReadOnlySet<int>>? tags = null, DateOnly? closed = null, DateOnly? lastCompleteMonth = null) =>
        AccountSeriesBuilder.Build(Account(AccountType.Superannuation, rows.Sum(r => r.Amount), closed), Balances(rows), rows, tags ?? _superTags, "AUD", lastCompleteMonth ?? _lastCompleteMonth);

    private static LogicalAccount Account(AccountType accountType, decimal balance, DateOnly? closed = null, string currency = "AUD") => new(Guid.NewGuid(), [])
    {
        Name = "Account",
        AccountType = accountType,
        Currency = currency,
        Balance = balance,
        ClosedDate = closed,
    };

    private static AccountTransactionRow Row(DateOnly date, decimal amount, params int[] tagIds) => new(date, amount, null, [new(Math.Abs(amount), tagIds)]);

    /// <summary>
    /// The balance at each month-end from the first transaction to December 2026, as the database reports them.
    /// </summary>
    private static List<MonthlyBalance> Balances(IReadOnlyList<AccountTransactionRow> rows)
    {
        List<MonthlyBalance> balances = [];
        if (rows.Count == 0) return balances;

        for (var month = rows.Min(r => r.Date).ToEndOfMonth(); month <= new DateOnly(2026, 12, 31); month = month.AddDays(1).ToEndOfMonth())
        {
            balances.Add(new() { PeriodEnd = month, Balance = rows.Where(r => r.Date <= month).Sum(r => r.Amount) });
        }

        return balances;
    }

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");

    private static void AssertValueOnly(string note, InstrumentPerformanceSeries result)
    {
        Assert.False(result.IsMeasured);
        Assert.Null(result.End);
        Assert.Empty(result.Income);
        Assert.Equal([note], result.Notes);
    }
}
