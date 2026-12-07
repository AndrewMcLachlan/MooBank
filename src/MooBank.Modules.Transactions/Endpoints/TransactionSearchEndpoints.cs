using Asm.AspNetCore;
using Asm.AspNetCore.Routing;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Transactions.Queries.Transactions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Postie.AspNetCore;

namespace Asm.MooBank.Modules.Transactions.Endpoints;

internal class TransactionSearchEndpoints : EndpointGroupBase
{
    public override string Path => "search/transactions";

    public override string? Tag => "Transactions";

    protected override void MapEndpoints(IEndpointRouteBuilder builder)
    {
        builder.MapPagedQuery<SearchAll, Transaction>("{pageSize}/{pageNumber}")
            .WithNames("Search All Transactions");
    }
}
