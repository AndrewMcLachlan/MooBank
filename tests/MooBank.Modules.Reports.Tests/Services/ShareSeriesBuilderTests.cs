#nullable enable
using System.Globalization;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Modules.Reports.Models;
using Asm.MooBank.Modules.Reports.Services;

namespace Asm.MooBank.Modules.Reports.Tests.Services;

/// <summary>
/// Unit tests for <see cref="ShareSeriesBuilder"/>.
/// </summary>
[Trait("Category", "Unit")]
public class ShareSeriesBuilderTests
{
    private const string ForeignNote = "Held in GBP. Returns aren't calculated for foreign currencies.";
    private const string NoPricesNote = "No price history is available for this holding.";
    private const string LatePricesNote = "Measured from Mar 2022, when price history starts.";
    private const string SplitNote = "Price moved more than 40% in a month. Check for an unrecorded share split.";
    private const string NoCompleteMonthNote = "There isn't a complete month of data yet.";

    private static readonly DateOnly _jan = new(2025, 1, 31);
    private static readonly DateOnly _feb = new(2025, 2, 28);
    private static readonly DateOnly _mar = new(2025, 3, 31);
    private static readonly DateOnly _lastCompleteMonth = new(2026, 11, 30);

    #region Flows and income

    /// <summary>
    /// Given a purchase and a sale with fees, the sale stored with either sign
    /// When the series is built
    /// Then fees add to what was paid and come off what was received.
    /// </summary>
    [Theory]
    [InlineData(4)]
    [InlineData(-4)]
    public void Build_Trades_AreFlowsAfterFees(int soldQuantity)
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m, 9.95m), Sell(new(2025, 2, 10), soldQuantity, 60m, 9.95m)], [(_jan, 55m), (_feb, 60m)]);

        Assert.Equal(InvestmentClass.Shares, result.Class);
        Assert.Equal([new CashFlow(new(2025, 1, 10), 509.95m), new CashFlow(new(2025, 2, 10), -230.05m)], result.Series!.Flows);
        Assert.Equal(550m, result.Series.ValueAt(_jan));
        Assert.Equal(360m, result.Series.ValueAt(_feb));
        Assert.Empty(result.Income);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given a reinvested dividend
    /// When the series is built
    /// Then it adds shares and income, with no flow.
    /// </summary>
    [Fact]
    public void Build_DividendReinvestment_AddsSharesAndIncome()
    {
        var reinvestment = Transaction(new(2025, 2, 10), TransactionType.Credit, 2, 55m, 0m, StockTransactionKind.DividendReinvestment);

        var result = Build([Buy(new(2025, 1, 10), 10, 50m), reinvestment], [(_jan, 50m), (_feb, 55m)]);

        Assert.Equal([new CashFlow(new(2025, 1, 10), 500m)], result.Series!.Flows);
        Assert.Equal([new IncomeItem(new(2025, 2, 10), 110m, true)], result.Income);
        Assert.Equal(660m, result.Series.ValueAt(_feb));
    }

    /// <summary>
    /// Given a cash dividend
    /// When the series is built
    /// Then it is income that left the holding.
    /// </summary>
    [Fact]
    public void Build_Dividend_IsIncomeAndMoneyOut()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m), Dividend(new(2025, 2, 10), 120m)], [(_jan, 50m), (_feb, 55m)]);

        Assert.Equal([new CashFlow(new(2025, 1, 10), 500m), new CashFlow(new(2025, 2, 10), -120m)], result.Series!.Flows);
        Assert.Equal([new IncomeItem(new(2025, 2, 10), 120m, false)], result.Income);
        Assert.Equal(550m, result.Series.ValueAt(_feb));
    }

    /// <summary>
    /// Given a transaction made just after midnight, Sydney time
    /// When the series is built
    /// Then its date is the one stored.
    /// </summary>
    [Fact]
    public void Build_TransactionWithOffset_KeepsItsDate()
    {
        var purchase = Buy(new(2025, 2, 1), 10, 50m);
        purchase.TransactionDate = new(2025, 2, 1, 0, 30, 0, TimeSpan.FromHours(11));

        var result = Build([purchase], [(_jan, 50m), (_feb, 55m)]);

        Assert.Equal([new CashFlow(new(2025, 2, 1), 500m)], result.Series!.Flows);
        Assert.Equal(_feb, result.Series.FirstValuation);
    }

    #endregion

    #region Valuations

    /// <summary>
    /// Given prices through each month, in any order, and a month with none
    /// When the series is built
    /// Then each month-end uses the last price on or before it.
    /// </summary>
    [Fact]
    public void Build_Valuations_UseLastPriceOnOrBeforeMonthEnd()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m)], [(_mar, 58m), (new(2025, 1, 30), 52m), (new(2025, 1, 15), 51m)]);

        Assert.Equal(520m, result.Series!.ValueAt(_jan));
        Assert.Equal(520m, result.Series.ValueAt(_feb));
        Assert.Equal(580m, result.Series.ValueAt(_mar));
    }

    /// <summary>
    /// Given shares held before their price history starts
    /// When the series is built
    /// Then it starts with the first priced month-end, and says so whatever the server's culture.
    /// </summary>
    [Fact]
    public void Build_PricesStartLate_MeasuresFromFirstPrice()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

        try
        {
            var result = Build([Buy(new(2020, 1, 10), 10, 50m), Buy(new(2022, 3, 5), 5, 60m), Buy(new(2022, 4, 5), 1, 70m)], [(new(2022, 3, 10), 70m), (new(2022, 4, 30), 71m)]);

            DateOnly march = new(2022, 3, 31);
            Assert.Equal(march, result.Series!.FirstValuation);
            Assert.Equal(1050m, result.Series.ValueAt(march));
            Assert.Equal([new CashFlow(march, 1050m), new CashFlow(new(2022, 4, 5), 70m)], result.Series.Flows);
            Assert.Equal([LatePricesNote], result.Notes);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>
    /// Given shares first bought in the first priced month, before its first price
    /// When the series is built
    /// Then the purchase is kept.
    /// </summary>
    [Fact]
    public void Build_BoughtInFirstPricedMonth_KeepsPurchase()
    {
        var result = Build([Buy(new(2022, 3, 5), 10, 50m)], [(new(2022, 3, 10), 70m)]);

        Assert.Equal([new CashFlow(new(2022, 3, 5), 500m)], result.Series!.Flows);
        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given a price that moves between month-ends
    /// When the series is built
    /// Then a move of more than 40% has a note.
    /// </summary>
    [Theory]
    [InlineData(141, true)]
    [InlineData(140, false)]
    [InlineData(60, false)]
    [InlineData(59, true)]
    public void Build_PriceJump_HasNote(int price, bool expected)
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 100m)], [(_jan, 100m), (_feb, price)]);

        Assert.Equal(expected ? [SplitNote] : [], result.Notes);
    }

    /// <summary>
    /// Given a price that halves in a split, with the extra shares recorded
    /// When the series is built
    /// Then there is no note.
    /// </summary>
    [Fact]
    public void Build_RecordedSplit_HasNoNote()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 100m), Buy(new(2025, 2, 10), 10, 0m)], [(_jan, 100m), (_feb, 50m)]);

        Assert.Empty(result.Notes);
    }

    /// <summary>
    /// Given a price that jumped before the shares were bought
    /// When the series is built
    /// Then there is no note.
    /// </summary>
    [Fact]
    public void Build_PriceJumpBeforePurchase_HasNoNote()
    {
        var result = Build([Buy(new(2025, 2, 10), 10, 200m)], [(_jan, 100m), (_feb, 200m), (_mar, 200m)]);

        Assert.Empty(result.Notes);
    }

    #endregion

    #region Open and closed

    /// <summary>
    /// Given shares that are still held
    /// When the series is built
    /// Then it ends with the latest price, or the last complete month if that is earlier.
    /// </summary>
    [Theory]
    [InlineData("2025-03-14", "2025-03-31")]
    [InlineData("2026-12-24", "2026-11-30")]
    public void Build_Open_EndsWithLatestPrice(string latestPrice, string expected)
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m)], [(_jan, 50m), (Date(latestPrice), 51m)]);

        Assert.True(result.IsOpen);
        Assert.Equal(Date(expected), result.End);
        Assert.Equal(1234m, result.CurrentValue);
    }

    /// <summary>
    /// Given shares that were all sold
    /// When the series is built
    /// Then it ends with the last sale, not a later price.
    /// </summary>
    [Fact]
    public void Build_FullySold_EndsWithLastSale()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m), Sell(new(2025, 2, 10), 10, 55m)], [(_jan, 50m), (_feb, 55m), (_mar, 56m)]);

        Assert.False(result.IsOpen);
        Assert.Equal(_feb, result.End);
        Assert.Equal(500m, result.Series!.ValueAt(_jan));
        Assert.Equal(0m, result.Series.ValueAt(_feb));
    }

    /// <summary>
    /// Given a dividend paid the month after all the shares were sold, whether or not the holding has closed
    /// When performance is calculated up to the end of the series
    /// Then the dividend counts from the day of the sale.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("2025-03-20")]
    public void Build_DividendAfterFinalSale_CountsFromTheSale(string? closed)
    {
        DateOnly sold = new(2025, 3, 10);
        var holding = Build([Buy(new(2025, 1, 10), 10, 100m), Sell(sold, 10, 100m), Dividend(new(2025, 4, 10), 50m)], [(_jan, 100m), (_feb, 100m), (_mar, 100m)], closed: closed is null ? null : Date(closed));

        var result = PerformanceCalculator.Calculate(holding.Series!, new(2024, 12, 31), holding.End!.Value, InflationIndex.None);

        Assert.Equal(_mar, holding.End);
        Assert.Equal([new IncomeItem(sold, 50m, false)], holding.Income);
        Assert.Equal(50m, result.Gain);
        Assert.Equal(0.05, result.TimeWeighted!.Value, 8);
    }

    /// <summary>
    /// Given a dividend paid between selling out and buying again
    /// When the series is built
    /// Then the dividend counts from the day of the sale.
    /// </summary>
    [Fact]
    public void Build_DividendBeforeRepurchase_CountsFromTheSale()
    {
        DateOnly sold = new(2025, 3, 10);

        var result = Build([Buy(new(2025, 1, 10), 10, 100m), Sell(sold, 10, 100m), Dividend(new(2025, 4, 10), 50m), Buy(new(2025, 5, 5), 10, 100m)], [(_jan, 100m), (new(2025, 5, 31), 100m)]);

        Assert.Equal([new IncomeItem(sold, 50m, false)], result.Income);
        Assert.Equal([new CashFlow(new(2025, 1, 10), 1000m), new CashFlow(sold, -1000m), new CashFlow(sold, -50m), new CashFlow(new(2025, 5, 5), 1000m)], result.Series!.Flows);
    }

    /// <summary>
    /// Given a dividend paid after a holding closed with shares left
    /// When the series is built
    /// Then the dividend counts from the day it closed.
    /// </summary>
    [Fact]
    public void Build_DividendAfterClosingWithShares_CountsFromClosing()
    {
        DateOnly closed = new(2025, 3, 10);

        var result = Build([Buy(new(2025, 1, 10), 10, 50m), Dividend(new(2025, 4, 10), 20m)], [(_jan, 50m), (_feb, 55m)], closed: closed);

        Assert.Equal(_mar, result.End);
        Assert.Equal([new IncomeItem(closed, 20m, false)], result.Income);
        Assert.Equal(-570m, result.Series!.Flows.Where(f => f.Date == closed).Sum(f => f.Amount));
    }

    /// <summary>
    /// Given a holding closed with shares left
    /// When the series is built
    /// Then they leave at their value on the day it closed.
    /// </summary>
    [Fact]
    public void Build_ClosedWithShares_RemainderLeavesOnClosing()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m)], [(_jan, 50m), (_feb, 55m), (_mar, 60m)], closed: new(2025, 3, 10));

        Assert.False(result.IsOpen);
        Assert.Equal(_mar, result.End);
        Assert.Equal([new CashFlow(new(2025, 1, 10), 500m), new CashFlow(new(2025, 3, 10), -550m)], result.Series!.Flows);
        Assert.Equal(550m, result.Series.ValueAt(_feb));
        Assert.Equal(0m, result.Series.ValueAt(_mar));
        Assert.Equal(0m, result.CurrentValue);
    }

    #endregion

    #region Value only

    /// <summary>
    /// Given a holding with no prices
    /// When the series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_NoPrices_IsValueOnly()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m)], []);

        AssertValueOnly(NoPricesNote, result);
        Assert.True(result.IsOpen);
        Assert.Equal(1234m, result.CurrentValue);
    }

    /// <summary>
    /// Given shares bought before price history starts, and sold before a month-end with a price
    /// When the series is built
    /// Then only the value is shown, since there is nothing to measure from.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Build_SoldBeforePricedMonthEnd_IsValueOnly(int soldMonth)
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m), Sell(new(2025, soldMonth, 20), 10, 55m)], [(new(2025, 3, 5), 56m)]);

        AssertValueOnly(NoPricesNote, result);
        Assert.False(result.IsOpen);
    }

    /// <summary>
    /// Given shares sold before price history starts, with a dividend paid after it does
    /// When the series is built
    /// Then only the value is shown, since no shares were held at a priced month-end.
    /// </summary>
    [Fact]
    public void Build_OnlyADividendAfterFirstPrice_IsValueOnly()
    {
        var result = Build([Buy(new(2025, 1, 10), 10, 50m), Sell(new(2025, 2, 20), 10, 55m), Dividend(new(2025, 4, 10), 20m)], [(new(2025, 3, 5), 56m)]);

        AssertValueOnly(NoPricesNote, result);
    }

    /// <summary>
    /// Given shares in another currency, with no prices either
    /// When the series is built
    /// Then the currency is the reason only its value is shown.
    /// </summary>
    [Fact]
    public void Build_ForeignCurrency_IsValueOnly()
    {
        AssertValueOnly(ForeignNote, Build([Buy(new(2025, 1, 10), 10, 50m)], [], currency: "GBP"));
    }

    /// <summary>
    /// Given shares first bought after the last complete month
    /// When the series is built
    /// Then only its value is shown.
    /// </summary>
    [Fact]
    public void Build_BoughtAfterLastCompleteMonth_IsValueOnly()
    {
        AssertValueOnly(NoCompleteMonthNote, Build([Buy(new(2026, 12, 10), 10, 50m)], [(new(2026, 11, 30), 50m), (new(2026, 12, 10), 50m)]));
    }

    #endregion

    /// <summary>
    /// Given a holding that pays a dividend and rises in price
    /// When its performance is calculated
    /// Then the return is both.
    /// </summary>
    [Fact]
    public void Build_Holding_CalculatesPriceAndDividendAsTheReturn()
    {
        var holding = Build([Buy(new(2025, 1, 15), 10, 50m, 10m), Dividend(_feb, 5.5m)], [(_jan, 51m), (_feb, 53m)]);

        var result = PerformanceCalculator.Calculate(holding.Series!, new(2024, 12, 31), holding.End!.Value, InflationIndex.None);

        Assert.Equal(0.05, result.TimeWeighted!.Value, 8);
        Assert.Equal(504.5m, result.NetPutIn);
        Assert.Equal(25.5m, result.Gain);
    }

    private static InstrumentPerformanceSeries Build(StockTransaction[] transactions, (DateOnly Date, decimal Price)[] prices, DateOnly? closed = null, string currency = "AUD")
    {
        var holding = new StockHolding(Guid.NewGuid())
        {
            Name = "Holding",
            Symbol = "ABC",
            Currency = currency,
            CurrentValue = 1234m,
            ClosedDate = closed,
            Transactions = transactions,
        };

        return ShareSeriesBuilder.Build(holding, [.. prices.Select(p => new StockPriceHistory { Symbol = "ABC", Exchange = "AU", Date = p.Date, Price = p.Price })], "AUD", _lastCompleteMonth);
    }

    private static StockTransaction Buy(DateOnly date, int quantity, decimal price, decimal fees = 0m) => Transaction(date, TransactionType.Credit, quantity, price, fees);

    private static StockTransaction Sell(DateOnly date, int quantity, decimal price, decimal fees = 0m) => Transaction(date, TransactionType.Debit, quantity, price, fees);

    private static StockTransaction Dividend(DateOnly date, decimal amount)
    {
        var dividend = Transaction(date, TransactionType.Credit, 0, 0m, 0m, StockTransactionKind.Dividend);
        dividend.Amount = amount;

        return dividend;
    }

    private static StockTransaction Transaction(DateOnly date, TransactionType type, int quantity, decimal price, decimal fees, StockTransactionKind kind = StockTransactionKind.Trade) => new(Guid.NewGuid())
    {
        TransactionDate = new(date.ToDateTime(new(12, 0)), TimeSpan.FromHours(10)),
        TransactionType = type,
        Kind = kind,
        Quantity = quantity,
        Price = price,
        Fees = fees,
    };

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");

    private static void AssertValueOnly(string note, InstrumentPerformanceSeries result)
    {
        Assert.False(result.IsMeasured);
        Assert.Null(result.End);
        Assert.Empty(result.Income);
        Assert.Equal([note], result.Notes);
    }
}
