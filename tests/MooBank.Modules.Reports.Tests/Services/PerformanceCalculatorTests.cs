#nullable enable
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Modules.Reports.Services;

namespace Asm.MooBank.Modules.Reports.Tests.Services;

/// <summary>
/// Unit tests for <see cref="PerformanceCalculator"/> and <see cref="PerformanceSeries"/>. Figures are nominal unless a test says otherwise.
/// </summary>
[Trait("Category", "Unit")]
public class PerformanceCalculatorTests
{
    private const int RatePrecision = 8;

    private static readonly DateOnly _may = new(2025, 5, 31);
    private static readonly DateOnly _june = new(2025, 6, 30);
    private static readonly DateOnly _july = new(2025, 7, 31);

    private static readonly InflationIndex _cpi = InflationIndex.From([new CpiChange { Quarter = new(2025, 1), ChangePercent = 3m }]);

    /// <summary>
    /// Given a value that grows with no money in or out
    /// When performance is calculated over one month
    /// Then both returns are the growth, for the period.
    /// </summary>
    [Fact]
    public void Calculate_NoFlows_BothReturnsAreTheGrowth()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1010m)]), _may, _june);

        AssertRate(0.01, result.TimeWeighted);
        AssertRate(0.01, result.MoneyWeighted);
        Assert.False(result.IsAnnualised);
        Assert.Equal(_may, result.Start);
        Assert.Equal(_june, result.End);
        Assert.Equal(1010m, result.Value);
    }

    /// <summary>
    /// Given a deposit half way through the month
    /// When performance is calculated
    /// Then the deposit is money put in, weighted for half the month, and only the rest is return.
    /// </summary>
    [Fact]
    public void Calculate_MidMonthDeposit_IsNotReturn()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1515m)], (new(2025, 6, 15), 500m)), _may, _june);

        AssertRate(0.012, result.TimeWeighted);
        Assert.Equal(1500m, result.NetPutIn);
        Assert.Equal(15m, result.Gain);
    }

    /// <summary>
    /// Given the same dividend either reinvested or paid out in cash
    /// When performance is calculated
    /// Then the time-weighted return is the same.
    /// </summary>
    [Theory]
    [InlineData(1050, 0)]
    [InlineData(1000, -50)]
    public void Calculate_Dividend_CountsAsReturnHoweverPaid(int closing, int flow)
    {
        var series = flow == 0 ? Series([(_may, 1000m), (_june, closing)]) : Series([(_may, 1000m), (_june, closing)], (_june, flow));

        var result = Nominal(series, _may, _june);

        AssertRate(0.05, result.TimeWeighted);
        Assert.Equal(50m, result.Gain);
    }

    /// <summary>
    /// Given a value that grows exactly with CPI
    /// When real performance is calculated
    /// Then nothing was gained.
    /// </summary>
    [Fact]
    public void Calculate_MatchesInflation_HasNoRealReturn()
    {
        DateOnly start = new(2024, 12, 31), jan = new(2025, 1, 31), feb = new(2025, 2, 28), end = new(2025, 3, 31);
        var series = Series([(start, 1000m), (jan, 1000m * (decimal)_cpi.Factor(start, jan)), (feb, 1000m * (decimal)_cpi.Factor(start, feb)), (end, 1030m)]);

        var result = PerformanceCalculator.Calculate(series, start, end, _cpi);

        AssertRate(0, result.TimeWeighted);
        AssertRate(0, result.MoneyWeighted);
        Assert.Equal(1030m, result.NetPutIn!.Value, 8);
        Assert.Equal(0m, result.Gain!.Value, 8);
        Assert.All(result.Growth, p => Assert.Equal(1d, p.Value, RatePrecision));
    }

    /// <summary>
    /// Given a deposit part way through the window
    /// When real net put in is calculated
    /// Then the opening value and the deposit are each restated from their own date.
    /// </summary>
    [Fact]
    public void Calculate_RealWithFlow_RestatesEachAmountFromItsDate()
    {
        DateOnly start = new(2025, 3, 31), april = new(2025, 4, 30), may = new(2025, 5, 31), end = new(2025, 6, 30);
        var series = Series([(start, 1000m), (april, 1500m), (may, 1500m), (end, 1500m)], (april, 500m));

        var result = PerformanceCalculator.Calculate(series, start, end, _cpi);

        Assert.Equal(1030m + 500m * (decimal)Math.Pow(1.03, 2d / 3), result.NetPutIn!.Value, 8);
        AssertRate(1 / 1.03 - 1, result.TimeWeighted);
        Assert.True(result.Gain < 0);
        Assert.True(result.MoneyWeighted < 0);
    }

    /// <summary>
    /// Given 21% growth over two years
    /// When performance is calculated
    /// Then both returns are annual rates.
    /// </summary>
    [Fact]
    public void Calculate_TwoYears_IsAnnualised()
    {
        DateOnly start = new(2023, 6, 30), end = new(2025, 6, 30);

        var result = Nominal(Series(MonthEnds(start, end).Select(m => (m, m == end ? 1210m : 1000m))), start, end);

        Assert.True(result.IsAnnualised);
        Assert.Equal(0.0999, result.TimeWeighted!.Value, 4);
        Assert.Equal(0.0999, result.MoneyWeighted!.Value, 4);
    }

    /// <summary>
    /// Given windows either side of one year, including from a leap day
    /// When performance is calculated
    /// Then only a full year is annualised.
    /// </summary>
    [Theory]
    [InlineData(2024, 6, 30, 2025, 5, 31, false)]
    [InlineData(2024, 6, 30, 2025, 6, 30, true)]
    [InlineData(2024, 2, 29, 2025, 2, 28, true)]
    public void Calculate_AnnualisesFromExactlyOneYear(int sy, int sm, int sd, int ey, int em, int ed, bool expected)
    {
        DateOnly start = new(sy, sm, sd), end = new(ey, em, ed);

        var result = Nominal(Series(MonthEnds(start, end).Select(m => (m, m == end ? 1100m : 1000m))), start, end);

        Assert.Equal(expected, result.IsAnnualised);
    }

    /// <summary>
    /// Given an investment bought late in the first month that has grown 21% since
    /// When its performance is calculated
    /// Then its rate is worked out from the purchase, and is per annum only when that was at least a year ago.
    /// </summary>
    [Theory]
    [InlineData(2023, 10, 27, true, 0.0993)]
    [InlineData(2024, 10, 27, false, 0.21)]
    public void Calculate_BoughtLateInFirstMonth_IsAnnualisedFromThePurchase(int year, int month, int day, bool isAnnualised, double expected)
    {
        DateOnly bought = new(year, month, day), end = isAnnualised ? new(2025, 10, 31) : new(2025, 9, 30);
        var months = InstrumentPerformanceSeries.MonthEnds(bought.ToEndOfMonth(), end).ToList();
        PerformanceSeries series = new(months.ToDictionary(m => m, m => m == end ? 1210m : 1000m), [new(bought, 1000m)]);

        var result = PerformanceCalculator.Calculate(series, bought.AddDays(-bought.Day), end, InflationIndex.None);

        Assert.Equal(isAnnualised, result.IsAnnualised);
        Assert.Equal(expected, result.TimeWeighted!.Value, 3);
        Assert.Equal(result.TimeWeighted.Value, result.MoneyWeighted!.Value, 6);
    }

    /// <summary>
    /// Given an investment opened mid-month
    /// When performance is calculated from before it opened
    /// Then the opening month returns nothing and later months count.
    /// </summary>
    [Fact]
    public void Calculate_OpenedMidMonth_CountsFromOpening()
    {
        var result = Nominal(Series([(_june, 1000m), (_july, 1010m)], (new(2025, 6, 15), 1000m)), _may, _july);

        AssertRate(0.01, result.TimeWeighted);
        Assert.Equal(1000m, result.NetPutIn);
        Assert.Equal(10m, result.Gain);
    }

    /// <summary>
    /// Given an investment that is emptied
    /// When performance is calculated past that date
    /// Then the empty months return nothing.
    /// </summary>
    [Fact]
    public void Calculate_Emptied_IsZeroAndFinite()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 0m), (_july, 0m)], (new(2025, 6, 1), -1000m)), _may, _july);

        AssertRate(0, result.TimeWeighted);
        AssertRate(0, result.MoneyWeighted);
        Assert.Equal(0m, result.Value);
        Assert.Equal(0m, result.Gain);
    }

    /// <summary>
    /// Given a super contribution and the tax on it
    /// When performance is calculated
    /// Then neither is return.
    /// </summary>
    [Fact]
    public void Calculate_SuperContributionAndTax_AreNotReturn()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1085m)], (_june, 100m), (_june, -15m)), _may, _june);

        AssertRate(0, result.TimeWeighted);
        Assert.Equal(1085m, result.NetPutIn);
        Assert.Equal(0m, result.Gain);
    }

    /// <summary>
    /// Given a window that starts before the CPI data
    /// When real performance is calculated
    /// Then only the value is available.
    /// </summary>
    [Fact]
    public void Calculate_RealBeforeCpiData_IsUnavailable()
    {
        DateOnly start = new(2024, 11, 30), end = new(2024, 12, 31);

        var result = PerformanceCalculator.Calculate(Series([(start, 1000m), (end, 1010m)]), start, end, _cpi);

        Assert.Equal(1010m, result.Value);
        Assert.Null(result.NetPutIn);
        Assert.Null(result.Gain);
        Assert.Null(result.TimeWeighted);
        Assert.Null(result.MoneyWeighted);
        Assert.Empty(result.Growth);
    }

    /// <summary>
    /// Given no valuations or flows
    /// When performance is calculated
    /// Then there is no return to report.
    /// </summary>
    [Fact]
    public void Calculate_NothingInvested_HasNoReturns()
    {
        var result = Nominal(Series([]), _may, _july);

        Assert.Null(result.TimeWeighted);
        Assert.Null(result.MoneyWeighted);
        Assert.Equal(0m, result.Value);
    }

    /// <summary>
    /// Given money outside the window
    /// When performance is calculated
    /// Then flows on or before the start and after the end are ignored.
    /// </summary>
    [Fact]
    public void Calculate_FlowsOutsideWindow_AreIgnored()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1100m), (_july, 5000m)], (_may, 700m), (_june, 100m), (new(2025, 7, 1), 3900m)), _may, _june);

        Assert.Equal(1100m, result.NetPutIn);
        AssertRate(0, result.TimeWeighted);
    }

    /// <summary>
    /// Given 1% growth then 2% growth
    /// When growth is read
    /// Then there is one chained point per month-end, starting at 1.
    /// </summary>
    [Fact]
    public void Calculate_Growth_ChainsFromOneAtStart()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1010m), (_july, 1030.2m)]), _may, _july);

        Assert.Equal([_may, _june, _july], result.Growth.Select(p => p.Month));
        Assert.Equal(1d, result.Growth[0].Value);
        Assert.Equal(1.01, result.Growth[1].Value, RatePrecision);
        Assert.Equal(1.0302, result.Growth[2].Value, RatePrecision);
    }

    /// <summary>
    /// Given a deposit on the last day, equal to the closing value
    /// When the money-weighted return is calculated
    /// Then it is unavailable, because every rate fits.
    /// </summary>
    [Fact]
    public void Calculate_MoneyArrivesOnLastDay_HasNoMoneyWeightedReturn()
    {
        var result = Nominal(Series([(_june, 1000m)], (_june, 1000m)), _may, _june);

        AssertRate(0, result.TimeWeighted);
        Assert.Null(result.MoneyWeighted);
    }

    /// <summary>
    /// Given an investment that loses everything
    /// When performance is calculated
    /// Then the time-weighted return is -100% and no money-weighted rate exists.
    /// </summary>
    [Fact]
    public void Calculate_TotalLoss_IsMinusOneHundredPercent()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 0m)]), _may, _june);

        AssertRate(-1, result.TimeWeighted);
        Assert.Null(result.MoneyWeighted);
    }

    /// <summary>
    /// Given a month that lost more than its weighted capital, over more than a year
    /// When performance is calculated
    /// Then the time-weighted return and growth are unavailable, never NaN.
    /// </summary>
    [Fact]
    public void Calculate_LossGreaterThanCapital_HasNoTimeWeightedReturn()
    {
        DateOnly start = new(2023, 6, 30), end = new(2025, 6, 30);
        var series = Series(MonthEnds(start, end).Select(m => (m, m == start ? 1000m : 500m)), (new(2023, 7, 31), 1000m));

        var result = Nominal(series, start, end);

        Assert.Null(result.TimeWeighted);
        Assert.Empty(result.Growth);
        Assert.Equal(-1500m, result.Gain);
        Assert.InRange(result.MoneyWeighted!.Value, -1, 0);
    }

    /// <summary>
    /// Given nothing held at the start, and a withdrawal that exactly offsets the money put in, where a day weight has no exact decimal
    /// When performance is calculated
    /// Then the zero denominator is recognised.
    /// </summary>
    [Fact]
    public void Calculate_ZeroCapitalWithRecurringWeight_ReturnsZeroForMonth()
    {
        var result = Nominal(Series([(_june, 310m)], (new(2025, 6, 5), 100m), (new(2025, 6, 20), -300m)), _may, _june);

        AssertRate(0, result.TimeWeighted);
    }

    /// <summary>
    /// Given money arriving late in a month
    /// When it exceeds the opening value
    /// Then it counts as capital for the whole month.
    /// </summary>
    [Theory]
    [InlineData(0, 1000, 30, 960, -40d / 1000)]
    [InlineData(100, 10000, 30, 9700, -400d / 10100)]
    public void Calculate_LargeInflow_IsWeightedForTheWholeMonth(int opening, int inflow, int day, int closing, double expected)
    {
        DateOnly april = new(2025, 4, 30);

        var result = Nominal(Series([(april, opening), (_may, closing)], (new(2025, 5, day), inflow)), april, _may);

        AssertRate(expected, result.TimeWeighted);
    }

    /// <summary>
    /// Given an inflow equal to the opening value
    /// When performance is calculated
    /// Then the inflow keeps its day weighting.
    /// </summary>
    [Fact]
    public void Calculate_InflowEqualToOpening_KeepsDayWeighting()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 2015m)], (new(2025, 6, 15), 1000m)), _may, _june);

        AssertRate(0.01, result.TimeWeighted);
    }

    /// <summary>
    /// Given a large inflow and a withdrawal in the same month
    /// When performance is calculated
    /// Then the withdrawal keeps its day weighting.
    /// </summary>
    [Fact]
    public void Calculate_LargeInflowWithWithdrawal_WeightsTheWithdrawalByDay()
    {
        var result = Nominal(Series([(_june, 815m)], (new(2025, 6, 3), 1000m), (new(2025, 6, 15), -200m)), _may, _june);

        AssertRate(15d / 900, result.TimeWeighted);
    }

    /// <summary>
    /// Given a 30% gain in one month
    /// When performance is calculated
    /// Then the money-weighted return is the return for the month.
    /// </summary>
    [Fact]
    public void Calculate_LargeGainInShortWindow_HasMoneyWeightedReturn()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 1300m)]), _may, _june);

        AssertRate(0.30, result.MoneyWeighted);
    }

    /// <summary>
    /// Given an investment sold or mostly withdrawn during a month
    /// When the money out exceeds the closing value
    /// Then the money out leaves the month's capital untouched.
    /// </summary>
    [Theory]
    [InlineData(1000, 3, -1050, 0, 0.05)]
    [InlineData(1000, 2, -1050, 0, 0.05)]
    [InlineData(1000, 1, -1050, 0, 0.05)]
    [InlineData(1000, 2, -950, 0, -0.05)]
    [InlineData(1000, 3, -1040, 10, 0.05)]
    [InlineData(100, 20, -300, 10, 2.1)]
    public void Calculate_LargeOutflow_DoesNotReduceCapital(int opening, int day, int outflow, int closing, double expected)
    {
        var result = Nominal(Series([(_may, opening), (_june, closing)], (new(2025, 6, day), outflow)), _may, _june);

        AssertRate(expected, result.TimeWeighted);
    }

    /// <summary>
    /// Given money taken out early in a month and put back late
    /// When day weighting would leave less than a quarter of the opening value as capital
    /// Then the money out leaves the month's capital untouched.
    /// </summary>
    [Theory]
    [InlineData(1000, 2, -1000, 29, 1000, 1030, 30 / (1000 + 1000 * 1d / 30))]
    [InlineData(1000, 2, -1000, 29, 1000, 970, -30 / (1000 + 1000 * 1d / 30))]
    [InlineData(1000, 2, -900, 28, 900, 1020, 20 / (1000 + 900 * 2d / 30))]
    [InlineData(100, 20, -300, 30, 0, 310, 5.1)]
    public void Calculate_OutflowLeavesLittleCapital_DoesNotReduceCapital(int opening, int outDay, int outflow, int inDay, int inflow, int closing, double expected)
    {
        var result = Nominal(Series([(_may, opening), (_june, closing)], (new(2025, 6, outDay), outflow), (new(2025, 6, inDay), inflow)), _may, _june);

        AssertRate(expected, result.TimeWeighted);
    }

    /// <summary>
    /// Given a withdrawal that leaves most of the capital in place
    /// When performance is calculated
    /// Then the withdrawal keeps its day weighting.
    /// </summary>
    [Fact]
    public void Calculate_OutflowLeavesEnoughCapital_KeepsDayWeighting()
    {
        var result = Nominal(Series([(_may, 1000m), (_june, 705m)], (new(2025, 6, 2), -300m)), _may, _june);

        AssertRate(5 / (1000 - 300 * 28d / 30), result.TimeWeighted);
    }

    /// <summary>
    /// Given a month that opens and closes with nothing held, and whose money out is dated before its money in
    /// When real performance is calculated
    /// Then no inflation is applied, in either direction.
    /// </summary>
    [Fact]
    public void Calculate_RealOutflowDatedBeforeInflow_IsNotDeflated()
    {
        var series = Series([], (new(2025, 6, 5), -1050m), (new(2025, 6, 20), 1000m));

        var result = PerformanceCalculator.Calculate(series, _may, _june, _cpi);

        AssertRate(0.05, result.TimeWeighted);
    }

    /// <summary>
    /// Given an investment bought and sold within one month
    /// When performance is calculated
    /// Then the return is the gain on the money put in.
    /// </summary>
    [Fact]
    public void Calculate_BoughtAndSoldInOneMonth_IsReturnOnMoneyPutIn()
    {
        var result = Nominal(Series([], (new(2025, 6, 5), 1000m), (new(2025, 6, 20), -1050m)), _may, _june);

        AssertRate(0.05, result.TimeWeighted);
    }

    /// <summary>
    /// Given nothing held until money arrives, which then grows with CPI
    /// When real performance is calculated from before it arrived
    /// Then the time with nothing held doesn't lose value to inflation.
    /// </summary>
    [Fact]
    public void Calculate_RealBeforeMoneyArrives_KeepsGrowthLevel()
    {
        DateOnly start = new(2024, 12, 31), opened = new(2025, 9, 30), end = new(2025, 12, 31);
        var series = Series(MonthEnds(opened, end).Select(m => (m, 1000m * (decimal)_cpi.Factor(opened, m))), (opened, 1000m));

        var result = PerformanceCalculator.Calculate(series, start, end, _cpi);

        Assert.Equal(13, result.Growth.Count);
        Assert.All(result.Growth, p => Assert.Equal(1d, p.Value, RatePrecision));
        AssertRate(0, result.TimeWeighted);
    }

    /// <summary>
    /// Given an investment that grows with CPI until it is sold mid-month
    /// When real performance is calculated past the sale
    /// Then inflation stops counting on the day of the sale.
    /// </summary>
    [Fact]
    public void Calculate_RealSoldMidMonth_DeflatesToTheSale()
    {
        DateOnly start = new(2024, 12, 31), january = new(2025, 1, 31), sold = new(2025, 2, 10), end = new(2025, 3, 31);
        var series = Series([(start, 1000m), (january, 1000m * (decimal)_cpi.Factor(start, january))], (sold, -1000m * (decimal)_cpi.Factor(start, sold)));

        var result = PerformanceCalculator.Calculate(series, start, end, _cpi);

        AssertRate(0, result.TimeWeighted);
    }

    /// <summary>
    /// Given an investment bought and sold within one month for a gain that matches CPI
    /// When real performance is calculated
    /// Then only inflation between the two dates counts.
    /// </summary>
    [Fact]
    public void Calculate_RealOpenedAndClosedInOneMonth_DeflatesBetweenTheFlows()
    {
        DateOnly bought = new(2025, 2, 10), sold = new(2025, 2, 20);
        var series = Series([], (bought, 1000m), (sold, -1000m * (decimal)_cpi.Factor(bought, sold)));

        var result = PerformanceCalculator.Calculate(series, new(2025, 1, 31), new(2025, 2, 28), _cpi);

        AssertRate(0, result.TimeWeighted);
    }

    /// <summary>
    /// Given an account emptied in January
    /// When real performance is calculated to December
    /// Then growth stays level after January.
    /// </summary>
    [Fact]
    public void Calculate_RealAfterEmptied_KeepsGrowthLevel()
    {
        DateOnly start = new(2024, 12, 31), emptied = new(2025, 1, 31), end = new(2025, 12, 31);

        var result = PerformanceCalculator.Calculate(Series([(start, 1000m)], (emptied, -1000m)), start, end, _cpi);

        Assert.Equal(13, result.Growth.Count);
        Assert.All(result.Growth.Skip(1), p => Assert.Equal(Math.Pow(1.03, -1d / 3), p.Value, RatePrecision));
    }

    /// <summary>
    /// Given flows that 10% and 20% a year both satisfy
    /// When the money-weighted return is calculated
    /// Then it is unavailable, because neither rate is the answer.
    /// </summary>
    [Fact]
    public void Calculate_SeveralRatesFit_HasNoMoneyWeightedReturn()
    {
        DateOnly start = new(2021, 6, 30), end = new(2023, 6, 30);

        var result = Nominal(Series([(start, 1000m)], (new(2022, 6, 30), -2300m), (end, 1320m)), start, end);

        Assert.Null(result.MoneyWeighted);
    }

    /// <summary>
    /// Given a dated deposit in a 3% CPI quarter
    /// When the real money-weighted return is calculated
    /// Then it solves 1030x + 500 * 1.03^0.5 * x^0.5 = 1560, the deposit being half way through the 90 days.
    /// </summary>
    [Fact]
    public void Calculate_RealWithDatedFlow_HasKnownMoneyWeightedReturn()
    {
        DateOnly start = new(2024, 12, 31), end = new(2025, 3, 31);

        var result = PerformanceCalculator.Calculate(Series([(start, 1000m), (end, 1560m)], (new(2025, 2, 14), 500m)), start, end, _cpi);

        var root = (Math.Sqrt(500 * 500 * 1.03 + 4 * 1030 * 1560) - 500 * Math.Sqrt(1.03)) / (2 * 1030);
        AssertRate(root * root - 1, result.MoneyWeighted);
    }

    /// <summary>
    /// Given irregular flows, and a closing value that is each amount compounded at 10% a year for its days held
    /// When the money-weighted return is calculated
    /// Then it is 10%.
    /// </summary>
    [Fact]
    public void Calculate_IrregularFlows_HasKnownMoneyWeightedReturn()
    {
        DateOnly start = new(2022, 6, 30), end = new(2025, 6, 30);
        var closing = (decimal)(1000 * Math.Pow(1.1, 1096 / 365d) + 500 * Math.Pow(1.1, 853 / 365d) - 300 * Math.Pow(1.1, 487 / 365d) + 200 * Math.Pow(1.1, 181 / 365d));

        var result = Nominal(Series([(start, 1000m), (end, closing)], (new(2023, 2, 28), 500m), (new(2024, 2, 29), -300m), (new(2024, 12, 31), 200m)), start, end);

        Assert.Equal(1825.09m, closing, 2);
        AssertRate(0.10, result.MoneyWeighted);
    }

    /// <summary>
    /// Given an investment bought and sold on the same day, alone or combined with an idle one
    /// When performance is calculated
    /// Then the return is the gain or loss on the money put in.
    /// </summary>
    [Theory]
    [InlineData(0, 1010, -990, -20d / 1010)]
    [InlineData(0, 1010, -1090, 80d / 1010)]
    [InlineData(100, 10000, -9800, -200d / 10100)]
    public void Calculate_BoughtAndSoldOnOneDay_IsReturnOnMoneyPutIn(int held, int bought, int sold, double expected)
    {
        DateOnly traded = new(2025, 6, 10);
        var series = Series([(_may, held), (_june, held)], (traded, bought), (traded, sold));

        AssertRate(expected, Nominal(series, _may, _june).TimeWeighted);
        AssertRate(expected, Nominal(PerformanceSeries.Combine([series, Series([])]), _may, _june).TimeWeighted);
    }

    /// <summary>
    /// Given an investment bought and sold on the same day at a loss, then bought again and grown
    /// When performance is calculated over both months
    /// Then growth recovers from the loss.
    /// </summary>
    [Fact]
    public void Calculate_GrowthAfterSameDayLoss_Recovers()
    {
        DateOnly traded = new(2025, 6, 10);
        var series = Series([(_june, 0m), (_july, 5500m)], (traded, 1010m), (traded, -990m), (new(2025, 7, 1), 5000m));

        var result = Nominal(series, _may, _july);

        AssertRate(990d / 1010 * 1.1 - 1, result.TimeWeighted);
        Assert.True(result.TimeWeighted > 0);
    }

    /// <summary>
    /// Given two savings accounts, with 100,000 moved from one to the other on the 15th, a deposit and ordinary interest
    /// When their combined performance is calculated
    /// Then both returns are the same as if it had all happened in one account.
    /// </summary>
    [Fact]
    public void Calculate_TransferBetweenSavingsAccounts_MatchesOneAccount()
    {
        DateOnly moved = new(2025, 6, 15), deposited = new(2025, 6, 20);
        var from = Series([(_may, 100000m), (_june, 200m), (_july, 201m)], (moved, -100000m));
        var to = Series([(_may, 500m), (_june, 101700m), (_july, 102100m)], (moved, 100000m), (deposited, 1000m));
        var single = Series([(_may, 100500m), (_june, 101900m), (_july, 102301m)], (deposited, 1000m));

        AssertSameReturns(Nominal(single, _may, _july), Nominal(PerformanceSeries.Combine([from, to]), _may, _july));
    }

    /// <summary>
    /// Given a super fund rolled over into another late in June, with a contribution that month and earnings booked on 30 June
    /// When their combined performance is calculated for the year
    /// Then both returns are the same as if it had all happened in one fund.
    /// </summary>
    [Fact]
    public void Calculate_SuperRollover_MatchesOneFund()
    {
        DateOnly start = new(2024, 6, 30), contributed = new(2025, 6, 10), rolledOver = new(2025, 6, 25);
        var months = MonthEnds(start, _june).ToList();
        var from = Series(months.Select(m => (m, m == _june ? 0m : 100000m)), (rolledOver, -100000m));
        var to = Series(months.Select(m => (m, m == _june ? 108500m : 500m)), (contributed, 1000m), (rolledOver, 100000m));
        var single = Series(months.Select(m => (m, m == _june ? 108500m : 100500m)), (contributed, 1000m));

        AssertSameReturns(Nominal(single, start, _june), Nominal(PerformanceSeries.Combine([from, to]), start, _june));
    }

    /// <summary>
    /// Given two series with different dates
    /// When they are combined
    /// Then valuations are summed by date, treating missing dates as 0, and flows in the same direction are concatenated.
    /// </summary>
    [Fact]
    public void Combine_SumsValuationsAndConcatenatesFlows()
    {
        var a = Series([(_may, 100m), (_june, 110m)], (new(2025, 6, 2), 5m));
        var b = Series([(_june, 200m), (_july, 210m)], (new(2025, 6, 2), 200m));

        var result = PerformanceSeries.Combine([a, b]);

        Assert.Equal(100m, result.ValueAt(_may));
        Assert.Equal(310m, result.ValueAt(_june));
        Assert.Equal(210m, result.ValueAt(_july));
        Assert.Equal([new CashFlow(new(2025, 6, 2), 5m), new CashFlow(new(2025, 6, 2), 200m)], result.Flows);
        Assert.Equal(_may, result.FirstValuation);
    }

    /// <summary>
    /// Given money that leaves one series and arrives in another on the same day
    /// When they are combined
    /// Then that day has one flow for the total, or none when it is zero.
    /// </summary>
    [Theory]
    [InlineData(100, new int[0])]
    [InlineData(130, new[] { 30 })]
    public void Combine_OpposingFlowsOnOneDay_AreNetted(int arrived, int[] expected)
    {
        DateOnly moved = new(2025, 6, 2), later = new(2025, 6, 3);
        var from = Series([], (moved, -60m), (moved, -40m));
        var to = Series([], (moved, arrived), (later, 7m));

        var result = PerformanceSeries.Combine([from, to]);

        Assert.Equal([.. expected.Select(e => new CashFlow(moved, e)), new CashFlow(later, 7m)], result.Flows.OrderBy(f => f.Date));
    }

    /// <summary>
    /// Given nothing to combine
    /// When an empty series is read
    /// Then it has no first valuation and is worth 0.
    /// </summary>
    [Fact]
    public void Combine_Nothing_IsEmpty()
    {
        var result = PerformanceSeries.Combine([]);

        Assert.Null(result.FirstValuation);
        Assert.Equal(0m, result.ValueAt(_may));
        Assert.Empty(result.Flows);
    }

    private static PerformanceResult Nominal(PerformanceSeries series, DateOnly start, DateOnly end) =>
        PerformanceCalculator.Calculate(series, start, end, InflationIndex.None);

    private static PerformanceSeries Series(IEnumerable<(DateOnly Month, decimal Value)> valuations, params (DateOnly Date, decimal Amount)[] flows) =>
        new(valuations.ToDictionary(v => v.Month, v => v.Value), [.. flows.Select(f => new CashFlow(f.Date, f.Amount))]);

    private static IEnumerable<DateOnly> MonthEnds(DateOnly start, DateOnly end)
    {
        for (var month = start; month <= end; month = month.AddDays(1).ToEndOfMonth())
        {
            yield return month;
        }
    }

    private static void AssertSameReturns(PerformanceResult expected, PerformanceResult actual)
    {
        AssertRate(expected.TimeWeighted!.Value, actual.TimeWeighted);
        AssertRate(expected.MoneyWeighted!.Value, actual.MoneyWeighted);
        Assert.Equal(expected.NetPutIn, actual.NetPutIn);
        Assert.Equal(expected.Gain, actual.Gain);
    }

    private static void AssertRate(double expected, double? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected, actual.Value, RatePrecision);
    }
}
