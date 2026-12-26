namespace Asm.MooBank.Eodhd;

internal record StockPrice
{
    public DateOnly Date { get; set; }

    public decimal Close { get; set; }
}
