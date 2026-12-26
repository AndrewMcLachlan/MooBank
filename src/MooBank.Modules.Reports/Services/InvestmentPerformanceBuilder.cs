using System.Diagnostics;
using System.Globalization;
using Asm.MooBank.Modules.Reports.Models;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// Works out the figures in the investment performance report from each instrument's series.
/// </summary>
/// <param name="period">The period to report on.</param>
/// <param name="financialYear">The financial year, when that is the period.</param>
/// <param name="index">The inflation to take off returns.</param>
internal sealed class InvestmentPerformanceBuilder(PerformancePeriod period, int? financialYear, InflationIndex index)
{
    private const string NoExchangeRateNote = "No exchange rate available.";
    private const string NoInflationNote = "Inflation data doesn't go back to the start of this period.";

    /// <param name="instruments">Every instrument to report on.</param>
    /// <param name="convertedValues">The value, in the user's currency, of each instrument that isn't measured. Null when there is no exchange rate.</param>
    public InvestmentPerformanceReport Build(IEnumerable<InstrumentPerformanceSeries> instruments, IReadOnlyDictionary<Guid, decimal?> convertedValues)
    {
        var classes = instruments.GroupBy(i => i.Class).OrderBy(g => g.Key).Select(g => CreateClass(g.Key, g, convertedValues)).ToList();
        var total = CreateTotal(classes);

        var classFigures = classes.Select(c => (c.Class, Figure: Measure(c))).ToList();
        var measured = classes.Where(c => c.End is not null).ToList();

        return new()
        {
            CpiTo = index.LatestQuarter?.ToString(),
            AvailableFinancialYears = AvailableYears(measured),
            Total = ToSummary(total, Measure(total)),
            Classes = [.. classes.Zip(classFigures, (c, f) => ToSummary(c, f.Figure))],
            Growth = [.. classFigures.Where(c => c.Figure.Result?.Growth.Count > 0).Select(c => new GrowthSeries { Class = c.Class!.Value, Points = c.Figure.Result!.Growth })],
            FinancialYears = [.. measured.SelectMany(FinancialYearReturns)],
            Instruments = [.. classes.SelectMany(c => c.Instruments.OrderBy(i => i.Name).Select(i => ToInstrument(i, c, convertedValues))).OfType<InstrumentPerformance>()],
        };
    }

    private static Portfolio CreateClass(InvestmentClass investmentClass, IEnumerable<InstrumentPerformanceSeries> instruments, IReadOnlyDictionary<Guid, decimal?> convertedValues)
    {
        var all = instruments.ToList();
        var measured = all.Where(i => i.IsMeasured).ToList();

        return new(investmentClass, all, PerformanceSeries.Combine(measured.Select(i => i.Series!)), EndOf(measured), all.Where(i => !i.IsMeasured).Sum(i => convertedValues[i.Id] ?? 0));
    }

    private static Portfolio CreateTotal(List<Portfolio> classes)
    {
        var all = classes.SelectMany(c => c.Instruments).ToList();

        return new(null, all, PerformanceSeries.Combine(classes.Select(c => c.Series)), EndOf(all.Where(i => i.IsMeasured)), classes.Sum(c => c.NotMeasured));
    }

    /// <summary>
    /// The earliest end among the instruments still open, or the latest end when none are.
    /// </summary>
    private static DateOnly? EndOf(IEnumerable<InstrumentPerformanceSeries> measured) => measured.Where(i => i.IsOpen).Min(i => i.End) ?? measured.Max(i => i.End);

    private Figure Measure(Portfolio portfolio) =>
        portfolio.End is DateOnly end ? Measure(portfolio.Series, portfolio.Instruments, PeriodTo(end)) : new(null, null, 0, null, 0, 0, 0);

    private Figure Measure(PerformanceSeries series, IEnumerable<InstrumentPerformanceSeries> instruments, (DateOnly? Start, DateOnly End) requested)
    {
        var start = Latest(requested.Start, Opening(series));
        var end = requested.End;

        if (start >= end) return new(null, end, series.ValueAt(end), null, 0, 0, 0);

        var income = instruments.SelectMany(i => i.Income.Where(n => n.Date > start && n.Date <= end).Select(n => (i.Class, n.Amount, n.Reinvested))).ToList();
        var dividends = income.Where(i => i.Class == InvestmentClass.Shares).ToList();

        var result = PerformanceCalculator.Calculate(series, start, end, index);

        return new(start, end, result.Value, result, income.Where(i => i.Class == InvestmentClass.Cash).Sum(i => i.Amount), dividends.Sum(i => i.Amount), dividends.Where(i => i.Reinvested).Sum(i => i.Amount));
    }

    private static PerformanceSummary ToSummary(Portfolio portfolio, Figure figure) =>
        WithFigure(new PerformanceSummary { Class = portfolio.Class, NotMeasured = portfolio.NotMeasured, Value = figure.Value }, figure);

    private static T WithFigure<T>(T figures, Figure figure) where T : PerformanceFigures => (T)((PerformanceFigures)figures with
    {
        Start = figure.Start,
        End = figure.End,
        NetPutIn = figure.Result?.NetPutIn,
        Gain = figure.Result?.Gain,
        TimeWeighted = figure.Result?.TimeWeighted,
        MoneyWeighted = figure.Result?.MoneyWeighted,
        IsAnnualised = figure.Result?.IsAnnualised ?? false,
        Interest = figure.Interest,
        Dividends = figure.Dividends,
        DividendsReinvested = figure.DividendsReinvested,
    });

    /// <summary>
    /// An instrument's row, or null when it finished before the period started.
    /// </summary>
    private InstrumentPerformance? ToInstrument(InstrumentPerformanceSeries instrument, Portfolio portfolio, IReadOnlyDictionary<Guid, decimal?> convertedValues)
    {
        if (instrument.Series is null || instrument.End is not DateOnly instrumentEnd)
        {
            return ToRow(instrument, instrument.CurrentValue, convertedValues[instrument.Id] is null ? [.. instrument.Notes, NoExchangeRateNote] : instrument.Notes);
        }

        var requested = PeriodTo(instrumentEnd);

        if (!instrument.IsOpen)
        {
            requested.Start = PeriodTo(portfolio.End!.Value).Start;

            if (instrumentEnd <= requested.Start) return null;
        }

        var figure = Measure(instrument.Series, [instrument], requested);

        List<string> notes = [.. instrument.Notes];

        if (requested.Start < Opening(instrument.Series)) notes.Add($"Since {instrument.Series.FirstValuation!.Value.ToString("MMM yyyy", CultureInfo.InvariantCulture)}");
        if (figure.Start is DateOnly start && !index.Covers(start)) notes.Add(NoInflationNote);

        return WithFigure(ToRow(instrument, figure.Value, notes), figure);
    }

    private static InstrumentPerformance ToRow(InstrumentPerformanceSeries instrument, decimal value, IReadOnlyList<string> notes) => new()
    {
        Id = instrument.Id,
        Name = instrument.Name,
        Class = instrument.Class,
        Currency = instrument.Currency,
        IsMeasured = instrument.IsMeasured,
        Value = value,
        Notes = notes,
    };

    /// <summary>
    /// The return for each financial year the class covers in full.
    /// </summary>
    private IEnumerable<FinancialYearReturn> FinancialYearReturns(Portfolio portfolio)
    {
        var opening = Opening(portfolio.Series);

        for (var year = FinancialYear.For(opening.AddDays(1)).Year; YearEnd(year) <= portfolio.End; year++)
        {
            if (YearEnd(year - 1) < opening) continue;

            if (PerformanceCalculator.Calculate(portfolio.Series, YearEnd(year - 1), YearEnd(year), index).TimeWeighted is double timeWeighted)
            {
                yield return new() { Year = year, Class = portfolio.Class!.Value, Return = timeWeighted };
            }
        }
    }

    private static List<int> AvailableYears(List<Portfolio> measured)
    {
        if (measured.Count == 0) return [];

        var first = FinancialYear.For(measured.Min(c => c.Series.FirstValuation)!.Value).Year;
        var last = FinancialYear.For(measured.Max(c => c.End)!.Value).Year;

        return [.. Enumerable.Range(first, last - first + 1)];
    }

    /// <summary>
    /// The period for a figure whose data ends at <paramref name="end"/>. It has no start when it goes back as far as the data does.
    /// </summary>
    private (DateOnly? Start, DateOnly End) PeriodTo(DateOnly end) => period switch
    {
        PerformancePeriod.OneYear => (YearsBefore(end, 1), end),
        PerformancePeriod.ThreeYears => (YearsBefore(end, 3), end),
        PerformancePeriod.FiveYears => (YearsBefore(end, 5), end),
        PerformancePeriod.SinceFirst => (null, end),
        PerformancePeriod.FinancialYear => (YearEnd(financialYear!.Value - 1), end < YearEnd(financialYear.Value) ? end : YearEnd(financialYear.Value)),
        _ => throw new UnreachableException(),
    };

    /// <summary>
    /// The month-end before the first valuation, when nothing was held.
    /// </summary>
    private static DateOnly Opening(PerformanceSeries series)
    {
        var first = series.FirstValuation!.Value;

        return first.AddDays(-first.Day);
    }

    private static DateOnly Latest(DateOnly? start, DateOnly opening) => start > opening ? start.Value : opening;

    private static DateOnly YearsBefore(DateOnly monthEnd, int years) => monthEnd.AddYears(-years).ToEndOfMonth();

    private static DateOnly YearEnd(int year) => new(year, 6, 30);

    /// <summary>
    /// Everything in a class, or in all of them when <paramref name="Class"/> is null. <paramref name="Series"/> combines the measured instruments, and <paramref name="End"/> is null when there are none.
    /// </summary>
    private sealed record Portfolio(InvestmentClass? Class, IReadOnlyList<InstrumentPerformanceSeries> Instruments, PerformanceSeries Series, DateOnly? End, decimal NotMeasured);

    private sealed record Figure(DateOnly? Start, DateOnly? End, decimal Value, PerformanceResult? Result, decimal Interest, decimal Dividends, decimal DividendsReinvested);
}
