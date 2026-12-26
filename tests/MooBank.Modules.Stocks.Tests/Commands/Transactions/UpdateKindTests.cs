#nullable enable
using Asm.Domain;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Stocks.Commands.Transactions;
using Asm.MooBank.Modules.Stocks.Tests.Support;
using DomainStockHolding = Asm.MooBank.Domain.Entities.StockHolding.StockHolding;
using DomainStockTransaction = Asm.MooBank.Domain.Entities.Transactions.StockTransaction;

namespace Asm.MooBank.Modules.Stocks.Tests.Commands.Transactions;

[Trait("Category", "Unit")]
public class UpdateKindTests
{
    private readonly TestMocks _mocks = new();
    private readonly Guid _instrumentId = Guid.NewGuid();

    private UpdateKindHandler CreateHandler(DomainStockTransaction transaction)
    {
        var holding = TestEntities.CreateStockHolding(id: _instrumentId, transactions: [transaction]);

        _mocks.StockHoldingRepositoryMock
            .Setup(r => r.Get(_instrumentId, It.IsAny<ISpecification<DomainStockHolding>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(holding);

        return new UpdateKindHandler(_mocks.StockHoldingRepositoryMock.Object, _mocks.UnitOfWorkMock.Object);
    }

    [Theory]
    [InlineData(StockTransactionKind.Trade, StockTransactionKind.DividendReinvestment)]
    [InlineData(StockTransactionKind.DividendReinvestment, StockTransactionKind.Trade)]
    public async Task Handle_CreditChangingBetweenTradeAndReinvestment_Saves(StockTransactionKind from, StockTransactionKind to)
    {
        var transaction = TestEntities.CreateStockTransaction(accountId: _instrumentId, kind: from);
        var handler = CreateHandler(transaction);

        var result = await handler.Handle(new UpdateKind(_instrumentId, transaction.Id, to), TestContext.Current.CancellationToken);

        Assert.Equal(to, result.Kind);
        Assert.Equal(to, transaction.Kind);
        _mocks.UnitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_Debit_Throws()
    {
        var transaction = TestEntities.CreateStockTransaction(accountId: _instrumentId, transactionType: TransactionType.Debit);
        var handler = CreateHandler(transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new UpdateKind(_instrumentId, transaction.Id, StockTransactionKind.DividendReinvestment), TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task Handle_DividendRow_Throws()
    {
        var transaction = TestEntities.CreateStockTransaction(accountId: _instrumentId, quantity: 0, kind: StockTransactionKind.Dividend, amount: 120m);
        var handler = CreateHandler(transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new UpdateKind(_instrumentId, transaction.Id, StockTransactionKind.Trade), TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task Handle_TargetDividend_Throws()
    {
        var transaction = TestEntities.CreateStockTransaction(accountId: _instrumentId);
        var handler = CreateHandler(transaction);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new UpdateKind(_instrumentId, transaction.Id, StockTransactionKind.Dividend), TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task Handle_UnknownTransaction_ThrowsNotFound()
    {
        var transaction = TestEntities.CreateStockTransaction(accountId: _instrumentId);
        var handler = CreateHandler(transaction);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new UpdateKind(_instrumentId, Guid.NewGuid(), StockTransactionKind.Trade), TestContext.Current.CancellationToken).AsTask());
    }
}
