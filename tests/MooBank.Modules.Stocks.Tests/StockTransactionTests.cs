#nullable enable
using Asm.MooBank.Modules.Stocks.Tests.Support;

namespace Asm.MooBank.Modules.Stocks.Tests;

[Trait("Category", "Unit")]
public class StockTransactionTests
{
    [Theory]
    [InlineData(TransactionType.Credit, 5, 5)]
    [InlineData(TransactionType.Debit, 3, -3)]
    [InlineData(TransactionType.Debit, -3, -3)]
    public void SignedQuantity_ReflectsTransactionType(TransactionType type, int quantity, int expected)
    {
        var transaction = TestEntities.CreateStockTransaction(quantity: quantity, transactionType: type);

        Assert.Equal(expected, transaction.SignedQuantity);
    }
}
