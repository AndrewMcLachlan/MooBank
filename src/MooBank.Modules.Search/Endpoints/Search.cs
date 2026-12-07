using Asm.AspNetCore;
using Asm.AspNetCore.Routing;
using Asm.MooBank.Modules.Search.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Postie.AspNetCore;

namespace Asm.MooBank.Modules.Search.Endpoints;

public class Search : EndpointGroupBase
{
    public override string Path => "/search";

    public override string? Tag => "Search";

    protected override void MapEndpoints(IEndpointRouteBuilder routeGroupBuilder)
    {
        routeGroupBuilder.MapQuery<Queries.Search, SearchResults>("/")
            .WithNames("Search");
    }
}
