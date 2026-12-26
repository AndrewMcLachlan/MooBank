using Asm.MooBank.Domain.Entities.ReferenceData;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// A daily price index built from quarterly CPI changes. The latest quarter's rate carries forward.
/// </summary>
internal sealed class InflationIndex
{
    private const int MonthsPerQuarter = 3;

    private readonly bool _isNominal;
    private readonly int _firstQuarter;

    /// <summary>
    /// The log of each quarter's change, with no gaps, from the first quarter to the latest.
    /// </summary>
    private readonly double[] _changes;

    /// <summary>
    /// The log of the index at the start of each quarter in <see cref="_changes"/>, then at the end of the latest.
    /// </summary>
    private readonly double[] _levels;

    public static InflationIndex None { get; } = new(true, 0, []);

    public Quarter? LatestQuarter => _changes.Length == 0 ? default(Quarter?) : ToQuarter(_firstQuarter + _changes.Length - 1);

    private InflationIndex(bool isNominal, int firstQuarter, double[] changes)
    {
        _isNominal = isNominal;
        _firstQuarter = firstQuarter;
        _changes = changes;
        _levels = new double[changes.Length + 1];

        for (var i = 0; i < changes.Length; i++)
        {
            _levels[i + 1] = _levels[i] + changes[i];
        }
    }

    public static InflationIndex From(IEnumerable<CpiChange> changes)
    {
        SortedDictionary<int, double> byQuarter = [];

        foreach (var change in changes)
        {
            byQuarter[ToOrdinal(change.Quarter)] = Math.Log(1 + (double)change.ChangePercent / 100);
        }

        if (byQuarter.Count == 0) return new(false, 0, []);

        var first = byQuarter.Keys.First();
        var filled = new double[byQuarter.Keys.Last() - first + 1];

        for (var i = 0; i < filled.Length; i++)
        {
            filled[i] = byQuarter.TryGetValue(first + i, out var change) ? change : filled[i - 1];
        }

        return new(false, first, filled);
    }

    /// <summary>
    /// Whether the index reaches back to <paramref name="date"/>. It starts on the day before the first quarter.
    /// </summary>
    public bool Covers(DateOnly date) => _isNominal || (_changes.Length > 0 && date >= StartOf(ToQuarter(_firstQuarter)).AddDays(-1));

    /// <summary>
    /// What a dollar on <paramref name="from"/> is multiplied by to restate it in the dollars of <paramref name="to"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Either date is not covered.</exception>
    public double Factor(DateOnly from, DateOnly to) => _isNominal ? 1 : Math.Exp(LevelAt(to) - LevelAt(from));

    private double LevelAt(DateOnly date)
    {
        if (!Covers(date)) throw new ArgumentOutOfRangeException(nameof(date), date, "The date is before the first CPI quarter.");

        var quarter = Quarter.FromDate(date);
        var index = ToOrdinal(quarter) - _firstQuarter;

        if (index < 0) return 0;

        var monthsElapsed = date.Month - StartOf(quarter).Month + (double)date.Day / DateTime.DaysInMonth(date.Year, date.Month);
        var known = Math.Min(index, _changes.Length);
        var rate = _changes[Math.Min(index, _changes.Length - 1)];

        return _levels[known] + rate * (index - known + monthsElapsed / MonthsPerQuarter);
    }

    private static int ToOrdinal(Quarter quarter) => quarter.Year * 4 + quarter.QuarterNumber - 1;

    private static Quarter ToQuarter(int ordinal) => new(ordinal / 4, ordinal % 4 + 1);

    private static DateOnly StartOf(Quarter quarter) => new(quarter.Year, (quarter.QuarterNumber - 1) * MonthsPerQuarter + 1, 1);
}
