namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// The month-end valuations of an investment, and the money that went in and out of it.
/// </summary>
internal sealed record PerformanceSeries(IReadOnlyDictionary<DateOnly, decimal> Valuations, IReadOnlyList<CashFlow> Flows)
{
    public DateOnly? FirstValuation => Valuations.Count == 0 ? null : Valuations.Keys.Min();

    public decimal ValueAt(DateOnly monthEnd) => Valuations.GetValueOrDefault(monthEnd);

    /// <summary>
    /// Adds series together. On a day when some took money in overall and others paid it out, their flows become one for the total, so that money moved between them doesn't count as new capital.
    /// </summary>
    public static PerformanceSeries Combine(IEnumerable<PerformanceSeries> series)
    {
        var all = series.ToList();

        return new(
            all.SelectMany(s => s.Valuations).GroupBy(v => v.Key, v => v.Value).ToDictionary(g => g.Key, g => g.Sum()),
            [.. all.SelectMany((s, i) => s.Flows.Select(f => (Series: i, Flow: f))).GroupBy(f => f.Flow.Date).SelectMany(NetTransfers)]);
    }

    private static IEnumerable<CashFlow> NetTransfers(IGrouping<DateOnly, (int Series, CashFlow Flow)> day)
    {
        var totals = day.GroupBy(f => f.Series, f => f.Flow.Amount).Select(g => g.Sum()).ToList();

        // Must stay gross without a transfer: netting a purchase and sale within one series would lose the capital its return was earned on.
        if (!totals.Any(t => t > 0) || !totals.Any(t => t < 0)) return day.Select(f => f.Flow);

        var total = totals.Sum();

        return total == 0 ? [] : [new(day.Key, total)];
    }
}
