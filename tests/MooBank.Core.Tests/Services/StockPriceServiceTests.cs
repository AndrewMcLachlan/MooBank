#nullable enable

using Asm.Domain;
using Asm.MooBank.Domain.Entities;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Eodhd;
using Asm.MooBank.Models;
using Asm.MooBank.Services;
using Microsoft.Extensions.Logging;

namespace Asm.MooBank.Core.Tests.Services;

/// <summary>
/// Unit tests for the <see cref="StockPriceService"/> service.
/// Tests cover stock price updates from external EODHD API.
/// </summary>
public class StockPriceServiceTests
{
    #region Update

    /// <summary>
    /// Given no stock holdings exist
    /// When Update is called
    /// Then no prices should be fetched
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_NoStockHoldings_FetchesNoPrices()
    {
        // Arrange
        var (service, stockPriceClientMock, _) = CreateService([], []);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        stockPriceClientMock.Verify(c => c.GetPriceAsync(It.IsAny<StockSymbol>()), Times.Never);
    }

    /// <summary>
    /// Given stock holdings exist
    /// When Update is called and prices are returned
    /// Then stock holdings should be updated with new prices
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_WithStockHoldings_UpdatesPrices()
    {
        // Arrange
        var symbol = new StockSymbol("AAPL", "US");
        var holding = CreateStockHolding(symbol, 100m);
        var prices = new Dictionary<StockSymbol, decimal?> { { symbol, 150m } };

        var (service, _, _) = CreateService([holding], prices);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(150m, holding.CurrentPrice);
    }

    /// <summary>
    /// Given multiple stock holdings with different symbols
    /// When Update is called
    /// Then prices should be fetched for each unique symbol
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_MultipleSymbols_FetchesPricesForEach()
    {
        // Arrange
        var symbol1 = new StockSymbol("AAPL", "US");
        var symbol2 = new StockSymbol("GOOGL", "US");
        var holdings = new List<StockHolding>
        {
            CreateStockHolding(symbol1, 100m),
            CreateStockHolding(symbol2, 200m),
        };
        var prices = new Dictionary<StockSymbol, decimal?>
        {
            { symbol1, 150m },
            { symbol2, 2800m },
        };

        var (service, stockPriceClientMock, _) = CreateService(holdings, prices);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        stockPriceClientMock.Verify(c => c.GetPriceAsync(symbol1), Times.Once);
        stockPriceClientMock.Verify(c => c.GetPriceAsync(symbol2), Times.Once);
    }

    /// <summary>
    /// Given stock price API returns null for a symbol
    /// When Update is called
    /// Then that holding should not be updated
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_PriceNotReturned_HoldingNotUpdated()
    {
        // Arrange
        var symbol = new StockSymbol("INVALID", "US");
        var holding = CreateStockHolding(symbol, 100m);
        var prices = new Dictionary<StockSymbol, decimal?> { { symbol, null } };

        var (service, _, _) = CreateService([holding], prices);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert - Price should remain unchanged
        Assert.Equal(100m, holding.CurrentPrice);
    }

    /// <summary>
    /// Given stock prices are updated
    /// When Update completes
    /// Then SaveChangesAsync should be called
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_Always_SavesChanges()
    {
        // Arrange
        var (service, _, unitOfWorkMock) = CreateService([], []);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        unitOfWorkMock.Verify(u => u.SaveChangesAsync(TestContext.Current.CancellationToken), Times.Once);
    }

    /// <summary>
    /// Given a new price that doesn't exist in history
    /// When Update is called
    /// Then the price should be added to history
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_NewPrice_AddsToHistory()
    {
        // Arrange
        var symbol = new StockSymbol("AAPL", "US");
        var holding = CreateStockHolding(symbol, 100m);
        var prices = new Dictionary<StockSymbol, decimal?> { { symbol, 150m } };

        var (service, _, _, repositoryMock) = CreateServiceWithRepository([holding], prices, []);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        repositoryMock.Verify(r => r.AddStockPrice(It.Is<StockPriceHistory>(
            p => p.Symbol == "AAPL" && p.Exchange == "US" && p.Price == 150m), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given a price that already exists in history
    /// When Update is called
    /// Then no duplicate history should be added
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_ExistingPriceHistory_DoesNotAddDuplicate()
    {
        // Arrange
        var symbol = new StockSymbol("AAPL", "US");
        var holding = CreateStockHolding(symbol, 100m);
        var prices = new Dictionary<StockSymbol, decimal?> { { symbol, 150m } };
        var existingHistory = new List<StockPriceHistory>
        {
            new() { Symbol = "AAPL", Exchange = "US", Price = 145m, Date = DateOnly.Today.AddDays(-1) }
        };

        var (service, _, _, repositoryMock) = CreateServiceWithRepository([holding], prices, existingHistory);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert - Should not add duplicate
        repositoryMock.Verify(r => r.AddStockPrice(It.IsAny<StockPriceHistory>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given a stock symbol with no exchange
    /// When Update is called
    /// Then no history row is added, because the exchange column cannot be null
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Update_SymbolWithoutExchange_DoesNotAddHistory()
    {
        // Arrange
        var symbol = new StockSymbol("AAPL", null);
        var holding = CreateStockHolding(symbol, 100m);
        var prices = new Dictionary<StockSymbol, decimal?> { { symbol, 150m } };

        var (service, _, _, repositoryMock) = CreateServiceWithRepository([holding], prices, []);

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(150m, holding.CurrentPrice);
        repositoryMock.Verify(r => r.AddStockPrice(It.IsAny<StockPriceHistory>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given two holdings of the same symbol, one read from the database with padding
    /// When Update is called
    /// Then the price is fetched once, both holdings are updated and the changes are saved
    /// </summary>
    [Theory]
    [InlineData("AAPL")]
    [InlineData("AAPL ")]
    [Trait("Category", "Unit")]
    public async Task Update_TwoHoldingsSameSymbol_UpdatesBothFromOneCall(string secondSymbol)
    {
        // Arrange
        var first = CreateStockHolding(_aapl, 100m);
        var second = CreateStockHolding(new StockSymbol(secondSymbol, "US"), 100m);

        var (service, clientMock, unitOfWorkMock) = CreateService([first, second], new() { { _aapl, 150m } });

        // Act
        await service.Update(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(150m, first.CurrentPrice);
        Assert.Equal(150m, second.CurrentPrice);
        clientMock.Verify(c => c.GetPriceAsync(It.IsAny<StockSymbol>()), Times.Once);
        unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Backfill

    private static readonly StockSymbol _aapl = new("AAPL", "US");

    /// <summary>
    /// Given the first transaction is in January and history starts in April
    /// When Backfill is called
    /// Then one request covers 1 January to the day before the history starts, and only the last price of each month is stored
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_HistoryStartsAfterFirstTransaction_FetchesGapAndStoresMonthEnds()
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var history = new List<StockPriceHistory> { History("AAPL", "US", new DateOnly(2024, 4, 10)) };
        List<HistoricalPrice> returned =
        [
            new(new DateOnly(2024, 1, 30), 10m),
            new(new DateOnly(2024, 1, 31), 11m),
            new(new DateOnly(2024, 2, 28), 12m),
            new(new DateOnly(2024, 2, 29), 13m),
            new(new DateOnly(2024, 3, 28), 14m),
            new(new DateOnly(2024, 4, 8), 15m),
            new(new DateOnly(2024, 4, 9), 16m),
        ];

        var (service, clientMock, _, repositoryMock) = CreateBackfillService([holding], history, (_aapl, returned));

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        clientMock.Verify(c => c.GetPricesAsync(_aapl, new DateOnly(2024, 1, 1), new DateOnly(2024, 4, 9), It.IsAny<CancellationToken>()), Times.Once);
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
        AssertStored(repositoryMock, new DateOnly(2024, 1, 31), 11m);
        AssertStored(repositoryMock, new DateOnly(2024, 2, 29), 13m);
        AssertStored(repositoryMock, new DateOnly(2024, 3, 28), 14m);
        AssertStored(repositoryMock, new DateOnly(2024, 4, 9), 16m);
        repositoryMock.Verify(r => r.AddStockPrice(It.IsAny<StockPriceHistory>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
    }

    /// <summary>
    /// Given history already starts in the month of the first transaction
    /// When Backfill is called
    /// Then the client is not called
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_HistoryCoversFirstTransactionMonth_DoesNotCallClient()
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var history = new List<StockPriceHistory> { History("AAPL", "US", new DateOnly(2024, 1, 20)) };

        var (service, clientMock, _, _) = CreateBackfillService([holding], history);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given a holding with no price history at all
    /// When Backfill is called
    /// Then the range ends yesterday
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_NoHistory_RangeEndsYesterday()
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));

        var (service, clientMock, _, _) = CreateBackfillService([holding], []);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        var yesterday = DateOnly.Today.AddDays(-1);
        clientMock.Verify(c => c.GetPricesAsync(_aapl, new DateOnly(2024, 1, 1), yesterday, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given two holdings of the same symbol
    /// When Backfill is called
    /// Then one request is made, from the earlier first transaction
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_TwoHoldingsSameSymbol_OneCallFromEarlierTransaction()
    {
        // Arrange
        var later = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 6, 15, 0, 0, 0, TimeSpan.Zero));
        var earlier = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 3, 2, 0, 0, 0, TimeSpan.Zero));

        var (service, clientMock, _, _) = CreateBackfillService([later, earlier], []);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        var yesterday = DateOnly.Today.AddDays(-1);
        clientMock.Verify(c => c.GetPricesAsync(_aapl, new DateOnly(2024, 3, 1), yesterday, It.IsAny<CancellationToken>()), Times.Once);
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given the client returns nothing for the first symbol
    /// When Backfill is called
    /// Then nothing is stored for it and the next symbol is still processed
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_EmptyResultForOneSymbol_ProcessesNext()
    {
        // Arrange
        var other = new StockSymbol("MSFT", "US");
        var first = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var second = CreateStockHolding(other, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        List<HistoricalPrice> returned = [new(new DateOnly(2024, 1, 31), 20m)];

        var (service, _, _, repositoryMock) = CreateBackfillService([first, second], [], (_aapl, []), (other, returned));

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        repositoryMock.Verify(r => r.AddStockPrice(It.Is<StockPriceHistory>(p => p.Symbol == "MSFT" && p.Price == 20m), It.IsAny<CancellationToken>()), Times.Once);
        repositoryMock.Verify(r => r.AddStockPrice(It.Is<StockPriceHistory>(p => p.Symbol == "AAPL"), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given a holding with no transactions
    /// When Backfill is called
    /// Then the client is not called
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_HoldingWithoutTransactions_DoesNotCallClient()
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m);

        var (service, clientMock, _, _) = CreateBackfillService([holding], []);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given a symbol with no exchange
    /// When Backfill is called
    /// Then the client is not called, because the history table cannot store it
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_SymbolWithoutExchange_DoesNotCallClient()
    {
        // Arrange
        var holding = CreateStockHolding(new StockSymbol("AAPL", null), 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));

        var (service, clientMock, _, _) = CreateBackfillService([holding], []);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Given symbols padded with trailing spaces, as read from CHAR columns
    /// When Backfill is called
    /// Then they are trimmed and treated as one symbol
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_PaddedSymbols_TrimmedAndGrouped()
    {
        // Arrange
        var padded = CreateStockHolding(new StockSymbol("AAPL  ", "US"), 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var plain = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 2, 15, 0, 0, 0, TimeSpan.Zero));

        var (service, clientMock, _, _) = CreateBackfillService([padded, plain], []);

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        var yesterday = DateOnly.Today.AddDays(-1);
        clientMock.Verify(c => c.GetPricesAsync(_aapl, new DateOnly(2024, 1, 1), yesterday, It.IsAny<CancellationToken>()), Times.Once);
        clientMock.Verify(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given the client throws for one symbol
    /// When Backfill is called
    /// Then the next symbol is still processed
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_ClientThrowsForOneSymbol_ProcessesNext()
    {
        // Arrange
        var other = new StockSymbol("MSFT", "US");
        var first = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var second = CreateStockHolding(other, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        List<HistoricalPrice> returned = [new(new DateOnly(2024, 1, 31), 20m)];

        var (service, clientMock, _, repositoryMock) = CreateBackfillService([first, second], [], (other, returned));
        clientMock.Setup(c => c.GetPricesAsync(_aapl, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        repositoryMock.Verify(r => r.AddStockPrice(It.Is<StockPriceHistory>(p => p.Symbol == "MSFT"), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given the client returns prices, or none
    /// When Backfill is called
    /// Then changes are saved only when a price was added
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Category", "Unit")]
    public async Task Backfill_SavesOnlyWhenPricesAreAdded(bool hasPrices)
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        List<HistoricalPrice> returned = hasPrices ? [new(new DateOnly(2024, 1, 31), 20m)] : [];

        var (service, _, unitOfWorkMock, _) = CreateBackfillService([holding], [], (_aapl, returned));

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), hasPrices ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// Given the last price of a month is zero or negative
    /// When Backfill is called
    /// Then the last positive price of the month is stored instead
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [Trait("Category", "Unit")]
    public async Task Backfill_PriceNotPositive_IsSkipped(int price)
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        List<HistoricalPrice> returned =
        [
            new(new DateOnly(2024, 1, 30), 20m),
            new(new DateOnly(2024, 1, 31), price),
            new(new DateOnly(2024, 2, 29), price),
        ];

        var (service, _, _, repositoryMock) = CreateBackfillService([holding], [], (_aapl, returned));

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        AssertStored(repositoryMock, new DateOnly(2024, 1, 30), 20m);
        repositoryMock.Verify(r => r.AddStockPrice(It.IsAny<StockPriceHistory>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Given the client returns prices dated either side of the range requested
    /// When Backfill is called
    /// Then only prices on or between the first and last dates requested are stored
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public async Task Backfill_PriceOutsideRequestedRange_IsSkipped()
    {
        // Arrange
        var holding = CreateStockHolding(_aapl, 100m, new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        var history = new List<StockPriceHistory> { History("AAPL", "US", new DateOnly(2024, 2, 10)) };
        List<HistoricalPrice> returned =
        [
            new(new DateOnly(2023, 12, 31), 10m),
            new(new DateOnly(2024, 1, 1), 11m),
            new(new DateOnly(2024, 2, 9), 12m),
            new(new DateOnly(2024, 2, 10), 13m),
        ];

        var (service, _, _, repositoryMock) = CreateBackfillService([holding], history, (_aapl, returned));

        // Act
        await service.Backfill(TestContext.Current.CancellationToken);

        // Assert
        AssertStored(repositoryMock, new DateOnly(2024, 1, 1), 11m);
        AssertStored(repositoryMock, new DateOnly(2024, 2, 9), 12m);
        repositoryMock.Verify(r => r.AddStockPrice(It.IsAny<StockPriceHistory>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    #endregion

    private static StockPriceHistory History(string symbol, string? exchange, DateOnly date) =>
        new() { Symbol = symbol, Exchange = exchange, Price = 1m, Date = date };

    private static void AssertStored(Mock<IReferenceDataRepository> repositoryMock, DateOnly date, decimal price) =>
        repositoryMock.Verify(r => r.AddStockPrice(It.Is<StockPriceHistory>(p => p.Symbol == "AAPL" && p.Exchange == "US" && p.Date == date && p.Price == price), It.IsAny<CancellationToken>()), Times.Once);

    private static (IStockPriceService service, Mock<IStockPriceClient> clientMock, Mock<IUnitOfWork> unitOfWorkMock, Mock<IReferenceDataRepository> repositoryMock) CreateBackfillService(
        List<StockHolding> holdings,
        List<StockPriceHistory> history,
        params (StockSymbol Symbol, List<HistoricalPrice> Prices)[] returned)
    {
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var stockHoldingRepoMock = new Mock<IStockHoldingRepository>();
        var referenceDataRepoMock = new Mock<IReferenceDataRepository>();
        var stockPriceClientMock = new Mock<IStockPriceClient>();
        var loggerMock = new Mock<ILogger<StockPriceService>>();

        stockHoldingRepoMock.Setup(r => r.Get(It.IsAny<ISpecification<StockHolding>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(holdings);

        referenceDataRepoMock.Setup(r => r.GetStockPrices(It.IsAny<StockSymbol>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((StockSymbol s, CancellationToken _) => history.Where(h => h.Symbol == s.Symbol && h.Exchange == s.Exchange).ToList());

        stockPriceClientMock.Setup(c => c.GetPricesAsync(It.IsAny<StockSymbol>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<HistoricalPrice>());

        foreach (var (symbol, prices) in returned)
        {
            stockPriceClientMock.Setup(c => c.GetPricesAsync(symbol, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(prices);
        }

        var service = new StockPriceService(unitOfWorkMock.Object, stockHoldingRepoMock.Object, referenceDataRepoMock.Object, stockPriceClientMock.Object, loggerMock.Object);

        return (service, stockPriceClientMock, unitOfWorkMock, referenceDataRepoMock);
    }

    private static StockHolding CreateStockHolding(StockSymbol symbol, decimal currentPrice, DateTimeOffset firstTransaction)
    {
        var holding = CreateStockHolding(symbol, currentPrice);
        holding.Transactions.Add(new StockTransaction { AccountId = holding.Id, TransactionDate = firstTransaction });
        holding.Transactions.Add(new StockTransaction { AccountId = holding.Id, TransactionDate = firstTransaction.AddMonths(2) });
        return holding;
    }

    private static StockHolding CreateStockHolding(StockSymbol symbol, decimal currentPrice) =>
        new(Guid.NewGuid())
        {
            Name = "Test Stock",
            Symbol = symbol, // Implicit conversion from StockSymbol to StockSymbolEntity
            CurrentPrice = currentPrice,
            Quantity = 10,
            Currency = "USD",
        };

    private static (IStockPriceService service, Mock<IStockPriceClient> stockPriceClientMock, Mock<IUnitOfWork> unitOfWorkMock) CreateService(
        List<StockHolding> holdings,
        Dictionary<StockSymbol, decimal?> prices)
    {
        var (service, stockPriceClientMock, unitOfWorkMock, _) = CreateServiceWithRepository(holdings, prices, []);
        return (service, stockPriceClientMock, unitOfWorkMock);
    }

    private static (IStockPriceService service, Mock<IStockPriceClient> stockPriceClientMock, Mock<IUnitOfWork> unitOfWorkMock, Mock<IReferenceDataRepository> repositoryMock) CreateServiceWithRepository(
        List<StockHolding> holdings,
        Dictionary<StockSymbol, decimal?> prices,
        List<StockPriceHistory> existingHistory)
    {
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var stockHoldingRepoMock = new Mock<IStockHoldingRepository>();
        var referenceDataRepoMock = new Mock<IReferenceDataRepository>();
        var stockPriceClientMock = new Mock<IStockPriceClient>();
        var loggerMock = new Mock<ILogger<StockPriceService>>();

        stockHoldingRepoMock.Setup(r => r.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(holdings);

        referenceDataRepoMock.Setup(r => r.GetStockPrices(It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingHistory);

        foreach (var price in prices)
        {
            stockPriceClientMock.Setup(c => c.GetPriceAsync(price.Key))
                .ReturnsAsync(price.Value);
        }

        var service = new StockPriceService(
            unitOfWorkMock.Object,
            stockHoldingRepoMock.Object,
            referenceDataRepoMock.Object,
            stockPriceClientMock.Object,
            loggerMock.Object);

        return (service, stockPriceClientMock, unitOfWorkMock, referenceDataRepoMock);
    }
}
