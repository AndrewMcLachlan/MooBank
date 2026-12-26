#nullable enable
using Asm.MooBank.Modules.Stocks.Commands.Transactions;

namespace Asm.MooBank.Modules.Stocks.Tests.Commands.Transactions;

[Trait("Category", "Unit")]
public class ValidatorTests
{
    private readonly CreateValidator _validator = new();

    private static Create Command(int quantity = 5, decimal price = 10m, decimal fees = 0m, StockTransactionKind kind = StockTransactionKind.Trade, decimal? amount = null) =>
        new(Guid.NewGuid(), quantity, price, fees, "Test", DateTime.UtcNow, kind, amount);

    [Fact]
    public void Trade_WithoutAmount_IsValid() =>
        Assert.True(_validator.Validate(Command()).IsValid);

    [Fact]
    public void Trade_WithAmount_IsInvalid() =>
        Assert.False(_validator.Validate(Command(amount: 10m)).IsValid);

    [Fact]
    public void Dividend_WithAmountOnly_IsValid() =>
        Assert.True(_validator.Validate(Command(quantity: 0, price: 0m, kind: StockTransactionKind.Dividend, amount: 120m)).IsValid);

    [Theory]
    [InlineData(null, 0, 0.0, 0.0)]
    [InlineData(0.0, 0, 0.0, 0.0)]
    [InlineData(-1.0, 0, 0.0, 0.0)]
    [InlineData(120.0, 1, 0.0, 0.0)]
    [InlineData(120.0, 0, 1.0, 0.0)]
    [InlineData(120.0, 0, 0.0, 1.0)]
    public void Dividend_BreakingARule_IsInvalid(double? amount, int quantity, double price, double fees) =>
        Assert.False(_validator.Validate(Command(quantity, (decimal)price, (decimal)fees, StockTransactionKind.Dividend, (decimal?)amount)).IsValid);

    [Fact]
    public void DividendReinvestment_WithQuantityAndPrice_IsValid() =>
        Assert.True(_validator.Validate(Command(quantity: 4, price: 25m, kind: StockTransactionKind.DividendReinvestment)).IsValid);

    [Theory]
    [InlineData(0, 25.0, null)]
    [InlineData(4, 0.0, null)]
    [InlineData(4, 25.0, 10.0)]
    public void DividendReinvestment_BreakingARule_IsInvalid(int quantity, double price, double? amount) =>
        Assert.False(_validator.Validate(Command(quantity, (decimal)price, 0m, StockTransactionKind.DividendReinvestment, (decimal?)amount)).IsValid);

    [Theory]
    [InlineData(StockTransactionKind.Trade)]
    [InlineData(StockTransactionKind.DividendReinvestment)]
    [InlineData(StockTransactionKind.Dividend)]
    public void UpdateKind_DefinedKind_IsValid(StockTransactionKind kind) =>
        Assert.True(new UpdateKindValidator().Validate(new UpdateKind(Guid.NewGuid(), Guid.NewGuid(), kind)).IsValid);

    [Fact]
    public void UpdateKind_UndefinedKind_IsInvalid() =>
        Assert.False(new UpdateKindValidator().Validate(new UpdateKind(Guid.NewGuid(), Guid.NewGuid(), (StockTransactionKind)99)).IsValid);

    [Fact]
    public void UndefinedKind_IsInvalid() =>
        Assert.False(_validator.Validate(Command(kind: (StockTransactionKind)99)).IsValid);
}
