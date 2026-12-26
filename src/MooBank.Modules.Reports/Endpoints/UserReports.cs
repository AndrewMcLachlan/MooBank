using Asm.AspNetCore;
using Asm.AspNetCore.Routing;
using Asm.MooBank.Modules.Reports.Models;
using Asm.MooBank.Modules.Reports.Queries;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Postie.AspNetCore;

namespace Asm.MooBank.Modules.Reports.Endpoints;

internal class UserReports : EndpointGroupBase
{
    public override string Path => "reports";

    public override string? Tag => "Reports";

    protected override void MapEndpoints(IEndpointRouteBuilder builder)
    {
        builder.MapQuery<GetInvestmentPerformance, InvestmentPerformanceReport>("investment-performance")
            .WithNames("Investment Performance Report");
    }
}
