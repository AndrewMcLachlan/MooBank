#nullable enable
using Asm.MooBank.Api.Tests.Authorization;
using Asm.MooBank.Api.Tests.Infrastructure;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Transactions;

namespace Asm.MooBank.Api.Tests.Errors;

/// <summary>
/// Changing the kind of a stock transaction through the API.
/// </summary>
[Collection(AuthorizationTestCollection.Name)]
[Trait("Category", "Integration")]
public class StockTransactionKindTests(MooBankWebApplicationFactory factory)
{
    private readonly MooBankWebApplicationFactory _factory = factory;

    private async Task<(Guid InstrumentId, Guid TransactionId, HttpClient Client)> SeedAsync(TransactionType transactionType)
    {
        var holding = StockHolding.Create("Test", "Test", "TST", false, 10m);
        var transaction = new StockTransaction(Guid.NewGuid())
        {
            Quantity = 5,
            Price = 10m,
            TransactionDate = DateTimeOffset.UtcNow,
            TransactionType = transactionType,
        };
        holding.Transactions.Add(transaction);
        holding.Events.Clear();

        await _factory.SeedDataAsync(async context =>
        {
            context.Add(holding);
            await context.SaveChangesAsync();
        });

        var client = _factory.CreateAuthenticatedClient(TestUser.WithAccount(holding.Id));
        return (holding.Id, transaction.Id, client);
    }

    private static StringContent Body(string kind) => new($"{{\"kind\":\"{kind}\"}}", System.Text.Encoding.UTF8, "application/json");

    /// <summary>
    /// Given a purchase on a stock holding I can access
    /// When I change it to a dividend reinvestment
    /// Then the response is successful and reports the new kind
    /// </summary>
    [Fact]
    public async Task UpdateKind_Purchase_ReturnsSuccess()
    {
        var (instrumentId, transactionId, client) = await SeedAsync(TransactionType.Credit);

        var response = await client.PatchAsync($"/api/stocks/{instrumentId}/transactions/{transactionId}/kind", Body("DividendReinvestment"), TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Contains("DividendReinvestment", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Given a sale on a stock holding I can access
    /// When I change it to a dividend reinvestment
    /// Then the response is a 400 Bad Request, not a 500
    /// </summary>
    [Fact]
    public async Task UpdateKind_Sale_ReturnsClientError()
    {
        var (instrumentId, transactionId, client) = await SeedAsync(TransactionType.Debit);

        var response = await client.PatchAsync($"/api/stocks/{instrumentId}/transactions/{transactionId}/kind", Body("DividendReinvestment"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Given a purchase on a stock holding I can access
    /// When I send a null body, or a kind that doesn't exist
    /// Then the response is a 400 Bad Request, not a 500
    /// </summary>
    [Theory]
    [InlineData("null")]
    [InlineData("{\"kind\":99}")]
    public async Task UpdateKind_InvalidBody_ReturnsClientError(string body)
    {
        var (instrumentId, transactionId, client) = await SeedAsync(TransactionType.Credit);

        var response = await client.PatchAsync($"/api/stocks/{instrumentId}/transactions/{transactionId}/kind", new StringContent(body, System.Text.Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Given a stock holding I can access
    /// When I record a dividend with an amount, or without one
    /// Then it is accepted only with an amount, and otherwise is a 400 Bad Request
    /// </summary>
    [Theory]
    [InlineData("120", true)]
    [InlineData("null", false)]
    public async Task Create_Dividend_RequiresAnAmount(string amount, bool isAccepted)
    {
        var (instrumentId, _, client) = await SeedAsync(TransactionType.Credit);
        var body = $"{{\"quantity\":0,\"price\":0,\"fees\":0,\"description\":\"Test\",\"date\":\"2025-06-30T00:00:00\",\"kind\":\"Dividend\",\"amount\":{amount}}}";

        var response = await client.PostAsync($"/api/stocks/{instrumentId}/transactions", new StringContent(body, System.Text.Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);

        if (isAccepted)
        {
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    /// <summary>
    /// Given a purchase on a stock holding I cannot access
    /// When I change its kind
    /// Then the response is 403 Forbidden
    /// </summary>
    [Fact]
    public async Task UpdateKind_NotMyHolding_Returns403()
    {
        var (instrumentId, transactionId, _) = await SeedAsync(TransactionType.Credit);
        var client = _factory.CreateAuthenticatedClient(TestUser.WithAccount(Guid.NewGuid()));

        var response = await client.PatchAsync($"/api/stocks/{instrumentId}/transactions/{transactionId}/kind", Body("DividendReinvestment"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
