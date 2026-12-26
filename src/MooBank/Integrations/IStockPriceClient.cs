namespace Asm.MooBank.Eodhd;

public record HistoricalPrice(DateOnly Date, decimal Close);

public interface IStockPriceClient
{
    Task<decimal?> GetPriceAsync(StockSymbol symbol);

    Task<IReadOnlyList<HistoricalPrice>> GetPricesAsync(StockSymbol symbol, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
