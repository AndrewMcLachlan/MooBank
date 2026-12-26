#nullable enable
using System.Net;
using Asm.MooBank.Eodhd;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asm.MooBank.Core.Tests.Services;

/// <summary>
/// Unit tests for <see cref="StockPriceClient"/>. Responses are canned; nothing leaves the process.
/// </summary>
[Trait("Category", "Unit")]
public class StockPriceClientTests
{
    /// <summary>
    /// Given a day whose volume is larger than an int
    /// When prices are fetched for a range
    /// Then every day's unadjusted close is returned
    /// </summary>
    [Fact]
    public async Task GetPricesAsync_VolumeLargerThanInt_ReturnsPrices()
    {
        const string json = """
            [
                {"date":"2024-01-30","open":1.1,"high":1.2,"low":1.0,"close":1.15,"adjusted_close":0.9,"volume":100},
                {"date":"2024-01-31","open":1.1,"high":1.2,"low":1.0,"close":1.17,"adjusted_close":0.9,"volume":3000000000}
            ]
            """;

        var prices = await CreateClient(json).GetPricesAsync(new StockSymbol("TST", "AU"), new(2024, 1, 1), new(2024, 1, 31), TestContext.Current.CancellationToken);

        Assert.Equal([new HistoricalPrice(new(2024, 1, 30), 1.15m), new HistoricalPrice(new(2024, 1, 31), 1.17m)], prices);
    }

    private static StockPriceClient CreateClient(string json)
    {
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(new CannedHandler(json)) { BaseAddress = new("https://unused.invalid/") });

        return new(factoryMock.Object, Options.Create(new EodhdConfig { ApiKey = "test" }), NullLogger<StockPriceClient>.Instance);
    }

    private sealed class CannedHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}
