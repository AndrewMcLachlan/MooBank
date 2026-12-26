namespace Asm.MooBank.Modules.Reports.Models;

public enum PerformancePeriod
{
    OneYear,
    ThreeYears,
    FiveYears,
    SinceFirst,
    FinancialYear,
}

public enum PerformanceBasis
{
    Real,
    Nominal,
}

public record InvestmentPerformanceReport
{
    /// <summary>
    /// The latest quarter of inflation data, such as 2026-Q3. Null when inflation wasn't taken into account.
    /// </summary>
    public string? CpiTo { get; init; }

    /// <summary>
    /// Every financial year with any data, including those only partly covered.
    /// </summary>
    public required IReadOnlyList<int> AvailableFinancialYears { get; init; }

    public required PerformanceSummary Total { get; init; }

    public required IReadOnlyList<PerformanceSummary> Classes { get; init; }

    public required IReadOnlyList<GrowthSeries> Growth { get; init; }

    public required IReadOnlyList<FinancialYearReturn> FinancialYears { get; init; }

    public required IReadOnlyList<InstrumentPerformance> Instruments { get; init; }
}

/// <summary>
/// How an investment performed between two month-ends. Rates are fractions, per annum when <see cref="IsAnnualised"/>, otherwise for the whole period. A figure that can't be computed is null.
/// </summary>
public abstract record PerformanceFigures
{
    /// <summary>
    /// The month-end the figures run from. Null when there is nothing to measure in the period.
    /// </summary>
    public DateOnly? Start { get; init; }

    /// <summary>
    /// The month-end the figures run to, and the date of <see cref="Value"/>.
    /// </summary>
    public DateOnly? End { get; init; }

    public required decimal Value { get; init; }

    public decimal? NetPutIn { get; init; }

    public decimal? Gain { get; init; }

    public double? TimeWeighted { get; init; }

    public double? MoneyWeighted { get; init; }

    public bool IsAnnualised { get; init; }

    public decimal Interest { get; init; }

    /// <summary>
    /// All dividends, including those reinvested.
    /// </summary>
    public decimal Dividends { get; init; }

    public decimal DividendsReinvested { get; init; }
}

public record PerformanceSummary : PerformanceFigures
{
    /// <summary>
    /// The asset class. Null for the total.
    /// </summary>
    public InvestmentClass? Class { get; init; }

    /// <summary>
    /// The current value, in the user's currency, of instruments whose return can't be measured. It is in no other figure.
    /// </summary>
    public required decimal NotMeasured { get; init; }
}

public record InstrumentPerformance : PerformanceFigures
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required InvestmentClass Class { get; init; }

    public required string Currency { get; init; }

    /// <summary>
    /// Whether a return can be measured. If not, <see cref="PerformanceFigures.Value"/> is the current value and there are no other figures.
    /// </summary>
    public required bool IsMeasured { get; init; }

    public required IReadOnlyList<string> Notes { get; init; }
}

public record GrowthSeries
{
    public required InvestmentClass Class { get; init; }

    public required IReadOnlyList<GrowthPoint> Points { get; init; }
}

/// <summary>
/// The growth of $1 up to a month-end.
/// </summary>
public record GrowthPoint(DateOnly Month, double Value);

public record FinancialYearReturn
{
    public required int Year { get; init; }

    public required InvestmentClass Class { get; init; }

    public required double Return { get; init; }
}
