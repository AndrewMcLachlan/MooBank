using System.Globalization;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Modules.Reports.Models;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// Turns a share holding into valuations, flows and income.
/// </summary>
internal static class ShareSeriesBuilder
{
    private const decimal LargePriceMove = 0.4m;

    private const string NoPricesNote = "No price history is available for this holding.";
    private const string LargePriceMoveNote = "Price moved more than 40% in a month. Check for an unrecorded share split.";

    /// <param name="holding">The holding, with its transactions.</param>
    /// <param name="prices">Unadjusted prices for the holding's symbol, in any order.</param>
    /// <param name="userCurrency">The user's currency.</param>
    /// <param name="lastCompleteMonth">The latest month-end the series may end at.</param>
    public static InstrumentPerformanceSeries Build(StockHolding holding, IReadOnlyList<StockPriceHistory> prices, string userCurrency, DateOnly lastCompleteMonth)
    {
        var closedMonth = holding.ClosedDate?.ToEndOfMonth();

        var recorded = holding.Transactions
            .Select(t => (Date: DateOnly.FromDateTime(t.TransactionDate.DateTime), Transaction: t))
            .Where(t => closedMonth is null || t.Date <= closedMonth || t.Transaction.Kind == StockTransactionKind.Dividend)
            .OrderBy(t => t.Date)
            .ToList();

        var quantityChanges = recorded.Where(t => t.Transaction.SignedQuantity != 0).ToList();

        int QuantityAt(DateOnly date) => quantityChanges.Where(t => t.Date <= date).Sum(t => t.Transaction.SignedQuantity);

        var remaining = QuantityAt(DateOnly.MaxValue);

        // A dividend must be dated while shares were held, or the calculator has no capital to measure it against.
        DateOnly DateHeld(DateOnly date) =>
            remaining != 0 && date > holding.ClosedDate ? holding.ClosedDate.Value
            : QuantityAt(date) == 0 ? quantityChanges.Select(t => t.Date).LastOrDefault(d => d <= date, date)
            : date;

        var transactions = recorded
            .Select(t => (Date: t.Transaction.Kind == StockTransactionKind.Dividend ? DateHeld(t.Date) : t.Date, t.Transaction))
            .OrderBy(t => t.Date)
            .ToList();

        InstrumentPerformanceSeries valueOnly = new(holding.Id, holding.Name, InvestmentClass.Shares, holding.Currency, closedMonth is null ? holding.CurrentValue : 0, closedMonth is null && remaining != 0, null, null, [], []);

        if (holding.Currency != userCurrency) return valueOnly with { Notes = [InstrumentPerformanceSeries.ForeignCurrencyNote(holding.Currency)] };

        var priceHistory = prices.Where(p => holding.ClosedDate is null || p.Date <= holding.ClosedDate).OrderBy(p => p.Date).ToList();

        if (priceHistory.Count == 0) return valueOnly with { Notes = [NoPricesNote] };

        if (quantityChanges.Count == 0) return valueOnly with { Notes = [InstrumentPerformanceSeries.NoCompleteMonthNote] };

        var firstHeld = quantityChanges[0].Date.ToEndOfMonth();
        var firstPriced = priceHistory[0].Date.ToEndOfMonth();
        var pricesStartLate = InstrumentPerformanceSeries.MonthEnds(firstHeld, firstPriced.AddMonths(-1).ToEndOfMonth()).Any(m => QuantityAt(m) != 0);
        var first = pricesStartLate ? firstPriced : firstHeld;

        var end = remaining == 0 ? quantityChanges[^1].Date.ToEndOfMonth() : closedMonth ?? priceHistory[^1].Date.ToEndOfMonth();

        if (end > lastCompleteMonth) end = lastCompleteMonth;

        if (first > lastCompleteMonth) return valueOnly with { Notes = [InstrumentPerformanceSeries.NoCompleteMonthNote] };
        if (end < first) return valueOnly with { Notes = [NoPricesNote] };

        decimal PriceAt(DateOnly date) => priceHistory.LastOrDefault(p => p.Date <= date)?.Price ?? 0;

        bool HasUnexplainedMove(DateOnly from, DateOnly to) => QuantityAt(from) != 0 && QuantityAt(from) == QuantityAt(to) && IsLargeMove(PriceAt(from), PriceAt(to));

        var valuations = InstrumentPerformanceSeries.MonthEnds(first, end).ToDictionary(m => m, m => m >= closedMonth ? 0 : QuantityAt(m) * PriceAt(m));

        if (pricesStartLate && valuations.Values.All(v => v == 0)) return valueOnly with { Notes = [NoPricesNote] };

        List<CashFlow> flows = [.. transactions.Select(t => new CashFlow(t.Date, FlowOf(t.Transaction))).Where(f => f.Amount != 0)];
        List<string> notes = [];

        if (pricesStartLate)
        {
            flows = [new(first, valuations[first]), .. flows.Where(f => f.Date > first)];
            notes.Add($"Measured from {first.ToString("MMM yyyy", CultureInfo.InvariantCulture)}, when price history starts.");
        }

        if (holding.ClosedDate is DateOnly closedDate && remaining != 0) flows.Add(new(closedDate, -remaining * PriceAt(closedDate)));

        if (valuations.Keys.Where(m => m < end).Any(m => HasUnexplainedMove(m, m.AddDays(1).ToEndOfMonth()))) notes.Add(LargePriceMoveNote);

        return valueOnly with
        {
            Series = new(valuations, flows),
            End = end,
            Income = [.. transactions.Select(t => new IncomeItem(t.Date, IncomeOf(t.Transaction), t.Transaction.Kind == StockTransactionKind.DividendReinvestment)).Where(i => i.Amount != 0)],
            Notes = notes,
        };
    }

    private static decimal FlowOf(StockTransaction transaction) => transaction.Kind switch
    {
        StockTransactionKind.Trade => transaction.SignedQuantity * transaction.Price + transaction.Fees,
        StockTransactionKind.Dividend => -(transaction.Amount ?? 0),
        _ => 0,
    };

    private static decimal IncomeOf(StockTransaction transaction) => transaction.Kind switch
    {
        StockTransactionKind.DividendReinvestment => transaction.SignedQuantity * transaction.Price,
        StockTransactionKind.Dividend => transaction.Amount ?? 0,
        _ => 0,
    };

    private static bool IsLargeMove(decimal from, decimal to) => from != 0 && Math.Abs(to / from - 1) > LargePriceMove;
}
