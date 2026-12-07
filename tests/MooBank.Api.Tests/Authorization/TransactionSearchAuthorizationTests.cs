#nullable enable
using Asm.MooBank.Api.Tests.Infrastructure;

namespace Asm.MooBank.Api.Tests.Authorization;

/// <summary>
/// Integration tests for cross-account transaction search authorisation. Any authenticated user may search;
/// an explicit accountIds value must be viewable by the caller.
/// </summary>
[Collection(AuthorizationTestCollection.Name)]
[Trait("Category", "Integration")]
public class TransactionSearchAuthorizationTests(MooBankWebApplicationFactory factory)
{
    private readonly MooBankWebApplicationFactory _factory = factory;

    /// <summary>
    /// Given I am not authenticated
    /// When I search transactions
    /// Then the response status should be 401 Unauthorized
    /// </summary>
    [Fact]
    public async Task SearchTransactions_Unauthenticated_Returns401()
    {
        var client = _factory.CreateUnauthenticatedClient();

        var response = await client.GetAsync("/api/search/transactions/10/1?q=coffee&sortDirection=Descending", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Given I am authenticated and pass another family's instrument in accountIds
    /// When I search transactions
    /// Then the response status should be 403 Forbidden
    /// </summary>
    [Fact]
    public async Task SearchTransactions_ForeignAccountId_Returns403()
    {
        var user = new TestUser { AccountIds = [Guid.NewGuid()] };
        var client = _factory.CreateAuthenticatedClient(user);

        var response = await client.GetAsync($"/api/search/transactions/10/1?q=coffee&sortDirection=Descending&accountIds={Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
