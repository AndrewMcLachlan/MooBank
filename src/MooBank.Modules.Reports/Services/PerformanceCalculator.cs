using Asm.MooBank.Modules.Reports.Models;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// How an investment performed over a window. Rates are fractions, per annum when <paramref name="IsAnnualised"/>, otherwise for the whole window.
/// A figure that can't be computed is null, or empty in the case of <paramref name="Growth"/>.
/// </summary>
internal sealed record PerformanceResult(DateOnly Start, DateOnly End, decimal Value, decimal? NetPutIn, decimal? Gain, double? TimeWeighted, double? MoneyWeighted, bool IsAnnualised, IReadOnlyList<GrowthPoint> Growth);

/// <summary>
/// Calculates time-weighted and money-weighted returns, after the inflation in the index supplied.
/// </summary>
internal static class PerformanceCalculator
{
    private const double DaysPerYear = 365;
    private const double LowestRate = -0.9999;
    private const double HighestRate = 10;
    private const double RateTolerance = 1e-9;
    private const int ScanSteps = 250;
    private const decimal MinimumCapitalShare = 0.25m;

    /// <summary>
    /// Calculates performance between two month-ends. Flows count when they fall after <paramref name="start"/> and on or before <paramref name="end"/>.
    /// </summary>
    public static PerformanceResult Calculate(PerformanceSeries series, DateOnly start, DateOnly end, InflationIndex index)
    {
        var value = series.ValueAt(end);
        var opening = series.ValueAt(start);
        var flows = series.Flows.Where(f => f.Date > start && f.Date <= end).ToList();
        var heldFrom = HeldFrom(opening, flows, start);
        var isAnnualised = end >= heldFrom.AddYears(1);

        if (!index.Covers(start)) return new(start, end, value, null, null, null, null, isAnnualised, []);

        var netPutIn = flows.Prepend(new(start, opening)).Sum(f => f.Amount * (decimal)index.Factor(f.Date, end));

        var growth = CalculateGrowth(series, flows, start, end, index);
        var hasActivity = flows.Count > 0 || growth.Any(p => series.ValueAt(p.Month) != 0);

        var days = Math.Max(1, end.DayNumber - heldFrom.DayNumber);
        double? timeWeighted = hasActivity && growth.Count > 0 ? growth[^1].Value - 1 : null;
        var moneyWeighted = SolveRate([new(start, opening), .. flows, new(end, -value)], end, isAnnualised ? DaysPerYear : days, index);

        if (isAnnualised && timeWeighted is not null)
        {
            timeWeighted = Math.Pow(1 + timeWeighted.Value, DaysPerYear / days) - 1;
        }

        return new(start, end, value, netPutIn, value - netPutIn, timeWeighted, moneyWeighted, isAnnualised, growth);
    }

    /// <summary>
    /// Chains monthly Modified Dietz returns, after inflation. Growth stays level through a month with no capital. Empty when a month lost more than its capital, since the chain has no meaning from there.
    /// </summary>
    private static List<GrowthPoint> CalculateGrowth(PerformanceSeries series, List<CashFlow> flows, DateOnly start, DateOnly end, InflationIndex index)
    {
        var flowsByMonth = flows.ToLookup(f => f.Date.ToEndOfMonth());
        List<GrowthPoint> growth = [new(start, 1)];

        while (growth[^1].Month < end)
        {
            var (previous, value) = growth[^1];
            var month = previous.AddDays(1).ToEndOfMonth();

            var (opening, closing, monthFlows) = (series.ValueAt(previous), series.ValueAt(month), flowsByMonth[month]);

            if (MonthlyReturn(opening, closing, monthFlows, month.Day) is double monthlyReturn)
            {
                var (from, to) = HeldBetween(opening, closing, monthFlows, previous, month);
                value *= (1 + monthlyReturn) / index.Factor(from, to);
            }

            if (value < 0 || !Double.IsFinite(value)) return [];

            growth.Add(new(month, value));
        }

        return growth;
    }

    /// <summary>
    /// The Modified Dietz return for a month, or null when there was no capital to earn one.
    /// Money in counts as capital for the whole month when it exceeds the opening value, and money out leaves capital untouched when it exceeds the closing value or would leave less than <see cref="MinimumCapitalShare"/> of the opening value. Otherwise flows are weighted by day.
    /// </summary>
    private static double? MonthlyReturn(decimal opening, decimal closing, IEnumerable<CashFlow> flows, int daysInMonth)
    {
        var inflowDays = flows.Where(f => f.Amount > 0).Sum(f => f.Amount) > opening ? daysInMonth : default(int?);
        var isLargeOutflow = -flows.Where(f => f.Amount < 0).Sum(f => f.Amount) > closing;
        var gain = closing - opening - flows.Sum(f => f.Amount);

        // Must stay scaled by the days in the month: dividing here rounds, and capital of exactly zero becomes a tiny denominator.
        var capitalDays = opening * daysInMonth + flows.Where(f => f.Amount > 0).Sum(f => f.Amount * (inflowDays ?? daysInMonth - f.Date.Day));
        var remainingDays = capitalDays + flows.Where(f => f.Amount < 0).Sum(f => f.Amount * (daysInMonth - f.Date.Day));
        var leavesLittleCapital = opening > 0 && remainingDays < opening * daysInMonth * MinimumCapitalShare;

        if (!isLargeOutflow && !leavesLittleCapital) capitalDays = remainingDays;

        return capitalDays <= 0 ? null : (double)(gain * daysInMonth) / (double)capitalDays;
    }

    /// <summary>
    /// The part of a month to deflate: from the first money in when nothing was held at the start, and to the last money out when nothing was held at the end.
    /// </summary>
    private static (DateOnly From, DateOnly To) HeldBetween(decimal opening, decimal closing, IEnumerable<CashFlow> flows, DateOnly previous, DateOnly month)
    {
        var from = HeldFrom(opening, flows, previous);
        var to = closing == 0 ? flows.Where(f => f.Amount < 0).Select(f => f.Date).DefaultIfEmpty(month).Max() : month;

        return (from, to < from ? from : to);
    }

    /// <summary>
    /// The day of the first money in when nothing was held at <paramref name="start"/>, otherwise <paramref name="start"/>.
    /// </summary>
    private static DateOnly HeldFrom(decimal opening, IEnumerable<CashFlow> flows, DateOnly start) =>
        opening == 0 ? flows.Where(f => f.Amount > 0).Select(f => f.Date).DefaultIfEmpty(start).Min() : start;

    /// <summary>
    /// Finds the rate per <paramref name="daysPerPeriod"/> at which the flows, compounded to <paramref name="end"/>, net to zero. Null when no rate, or more than one, does so.
    /// </summary>
    private static double? SolveRate(IEnumerable<CashFlow> flows, DateOnly end, double daysPerPeriod, InflationIndex index)
    {
        // Must net each day before compounding: offsetting amounts otherwise leave rounding noise that looks like a sign change.
        var terms = flows
            .GroupBy(f => f.Date, f => f.Amount)
            .Select(g => (Date: g.Key, Amount: g.Sum()))
            .Where(t => t.Amount != 0)
            .Select(t => (Amount: (double)t.Amount * index.Factor(t.Date, end), Periods: (end.DayNumber - t.Date.DayNumber) / daysPerPeriod))
            .ToList();

        double NetAt(double rate) => terms.Sum(t => t.Amount * Math.Pow(1 + rate, t.Periods));

        (double Low, double High, int LowSign)? bracket = null;
        var low = LowestRate;
        var lowSign = Math.Sign(NetAt(low));

        for (var step = 1; step <= ScanSteps; step++)
        {
            var high = (1 + LowestRate) * Math.Pow((1 + HighestRate) / (1 + LowestRate), (double)step / ScanSteps) - 1;
            var highSign = Math.Sign(NetAt(high));

            if (highSign == 0) continue;

            if (lowSign * highSign < 0)
            {
                if (bracket is not null) return null;

                bracket = (low, high, lowSign);
            }

            (low, lowSign) = (high, highSign);
        }

        return bracket is null ? null : Bisect(NetAt, bracket.Value.Low, bracket.Value.High, bracket.Value.LowSign);
    }

    private static double Bisect(Func<double, double> function, double low, double high, int lowSign)
    {
        while (high - low > RateTolerance)
        {
            var middle = (low + high) / 2;

            if (Math.Sign(function(middle)) == lowSign)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return (low + high) / 2;
    }
}
