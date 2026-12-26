using Asm.MooBank.Modules.Reports.Models;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// Interest or a dividend received.
/// </summary>
internal sealed record IncomeItem(DateOnly Date, decimal Amount, bool Reinvested);

/// <summary>
/// An instrument ready for its performance to be calculated up to <paramref name="End"/>. <paramref name="Series"/> and <paramref name="End"/> are null when only its value can be shown, and <paramref name="Notes"/> says why.
/// </summary>
internal sealed record InstrumentPerformanceSeries(Guid Id, string Name, InvestmentClass Class, string Currency, decimal CurrentValue, bool IsOpen, PerformanceSeries? Series, DateOnly? End, IReadOnlyList<IncomeItem> Income, IReadOnlyList<string> Notes)
{
    public const string NoCompleteMonthNote = "There isn't a complete month of data yet.";

    public bool IsMeasured => Series is not null;

    public static string ForeignCurrencyNote(string currency) => $"Held in {currency}. Returns aren't calculated for foreign currencies.";

    /// <summary>
    /// Every month-end from <paramref name="first"/> to <paramref name="last"/>.
    /// </summary>
    public static IEnumerable<DateOnly> MonthEnds(DateOnly first, DateOnly last)
    {
        for (var month = first; month <= last; month = month.AddDays(1).ToEndOfMonth())
        {
            yield return month;
        }
    }
}
