using Asm.Domain;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Eodhd;
using Asm.MooBank.Models;
using Microsoft.Extensions.Logging;

namespace Asm.MooBank.Services;

public interface IStockPriceService
{
    Task Update(CancellationToken cancellationToken = default);

    Task Backfill(CancellationToken cancellationToken = default);
}

public class StockPriceService(IUnitOfWork unitOfWork, IStockHoldingRepository stockHoldingRepository, IReferenceDataRepository referenceDataRepository, IStockPriceClient stockPriceClient, ILogger<StockPriceService> logger) : IStockPriceService
{
    public async Task Update(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Updating stock prices...");

        var stocks = await stockHoldingRepository.Get(cancellationToken);

        var symbols = stocks.Select(SymbolOf).Distinct();

        Dictionary<StockSymbol, decimal> prices = [];

        foreach (var symbol in symbols)
        {
            var price = await stockPriceClient.GetPriceAsync(symbol);
            if (price == null) continue;

            prices.Add(symbol, price.Value);
        }

        foreach (var stock in stocks)
        {
            var symbol = SymbolOf(stock);

            if (!prices.TryGetValue(symbol, out var price))
            {
                logger.LogWarning("Unable to set the prices for {symbol}", symbol);
                continue;
            }

            stock.CurrentPrice = price;
            stock.LastUpdated = DateTimeOffset.UtcNow;
        }

        var existingPrices = await referenceDataRepository.GetStockPrices(DateOnly.Today.AddDays(-1), cancellationToken);

        foreach (var price in prices.Where(p => p.Key.Exchange != null).Where(p => !existingPrices.Select(e => new StockSymbol(e.Symbol, e.Exchange)).Contains(p.Key)))
        {
            logger.LogInformation("Setting {symbol} to {price}", price.Key, price.Value);
            await referenceDataRepository.AddStockPrice(new StockPriceHistory()
            {
                Symbol = price.Key.Symbol,
                Exchange = price.Key.Exchange,
                Date = DateOnly.Today.AddDays(-1),
                Price = price.Value,
            }, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Completed stock price update");
    }

    public async Task Backfill(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Backfilling stock prices...");

        var holdings = await stockHoldingRepository.Get(new IncludeTransactionsSpecification(), cancellationToken);

        var firstTransactions = holdings
            .Where(h => h.Transactions.Count > 0)
            .GroupBy(SymbolOf)
            .Select(g => (Symbol: g.Key, First: DateOnly.FromDateTime(g.SelectMany(h => h.Transactions).Min(t => t.TransactionDate).DateTime)));

        var yesterday = DateOnly.Today.AddDays(-1);
        var added = false;

        foreach (var (symbol, first) in firstTransactions)
        {
            if (String.IsNullOrEmpty(symbol.Exchange))
            {
                logger.LogWarning("Unable to backfill prices for {symbol}: no exchange", symbol);
                continue;
            }

            try
            {
                var existing = (await referenceDataRepository.GetStockPrices(symbol, cancellationToken)).ToList();
                DateOnly? earliest = existing.Any() ? existing.Min(e => e.Date) : null;

                var from = new DateOnly(first.Year, first.Month, 1);

                if (earliest is { } e && e <= from.AddMonths(1).AddDays(-1)) continue;

                var to = earliest?.AddDays(-1) ?? yesterday;
                if (from > to) continue;

                var prices = await stockPriceClient.GetPricesAsync(symbol, from, to, cancellationToken);
                var usable = prices.Where(p => p.Close > 0 && p.Date >= from && p.Date <= to);

                foreach (var monthEnd in usable.GroupBy(p => (p.Date.Year, p.Date.Month)).Select(g => g.MaxBy(p => p.Date)!))
                {
                    await referenceDataRepository.AddStockPrice(new StockPriceHistory()
                    {
                        Symbol = symbol.Symbol,
                        Exchange = symbol.Exchange,
                        Date = monthEnd.Date,
                        Price = monthEnd.Close,
                    }, cancellationToken);
                    added = true;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Unable to backfill prices for {symbol}", symbol);
            }
        }

        if (added) await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Completed stock price backfill");
    }

    /// <summary>
    /// The holding's symbol, without the padding its fixed-width columns add.
    /// </summary>
    private static StockSymbol SymbolOf(StockHolding holding) => new(holding.Symbol.Symbol.Trim(), holding.Symbol.Exchange?.Trim());
}
