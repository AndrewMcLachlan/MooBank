using System.Reflection;
using Asm.AspNetCore.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Asm.MooBank.Modules.Reports;

public class Module : IModule
{
    private static readonly Assembly _assembly = typeof(Module).Assembly;

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        new Endpoints.Reports().MapGroup(endpoints).RequireAuthorization(Policies.GetInstrumentViewerPolicy("accountId"));
        new Endpoints.GroupReports().MapGroup(endpoints).RequireAuthorization(Policies.GetGroupOwnerPolicy("groupId"));
        new Endpoints.UserReports().MapGroup(endpoints).RequireAuthorization();

        return endpoints;
    }

    public IServiceCollection AddServices(IServiceCollection services)
    {
        services.AddCommandHandlers(_assembly);
        services.AddQueryHandlers(_assembly);

        return services;
    }
}
