using Asm.MooBank.Domain;
using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Asset;
using Asm.MooBank.Domain.Entities.Budget;
using Asm.MooBank.Domain.Entities.Family;
using Asm.MooBank.Domain.Entities.Forecast;
using Asm.MooBank.Domain.Entities.Group;
using Asm.MooBank.Domain.Entities.Institution;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.Reports;
using Asm.MooBank.Domain.Entities.Retirement;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Tag;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Domain.Entities.User;
using Asm.MooBank.Domain.Entities.Utility;
using Asm.MooBank.Importers;
using Asm.MooBank.Infrastructure;
using Asm.MooBank.Infrastructure.Importers;
using Asm.MooBank.Infrastructure.Interceptors;
using Asm.MooBank.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Microsoft.Extensions.DependencyInjection;

public static class IServiceCollectionExtensions
{

    public static IServiceCollection AddMooBankDbContext(this IServiceCollection services, IHostEnvironment env, IConfiguration configuration)
    {
        services.AddSingleton<ExistingTagByIdInterceptor>();

        services.AddDbContext<MooBankContext>((services, options) =>
        {
            options.AddInterceptors(services.GetRequiredService<ExistingTagByIdInterceptor>());

            options.UseAzureSql(configuration.GetConnectionString("MooBank"), options =>
            {
                options.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
            });
            if (env.IsDevelopment())
            {
                options.EnableSensitiveDataLogging();
            }
        });

        //HACK: To be fixed
        services.AddReadOnlyDbContext<IReadOnlyDbContext, MooBankContext>((services, options) => options.UseAzureSql(configuration.GetConnectionString("MooBank"), options =>
        {
            options.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        }));

        services.AddDomainEvents(typeof(Instrument).Assembly);
        services.AddDomainEvents(typeof(MooBankContext).Assembly);

        return services.AddUnitOfWork<MooBankContext>();
    }

    public static IServiceCollection AddRepositories(this IServiceCollection services) =>
        services.AddScoped<ILogicalAccountRepository, LogicalAccountRepository>()
                .AddScoped<IInstrumentRepository, InstrumentRepository>()
                .AddScoped<IGroupRepository, GroupRepository>()
                .AddScoped<IUserRepository, UserRepository>()
                .AddScoped<IAssetRepository, AssetRepository>()
                .AddScoped<IBudgetRepository, BudgetRepository>()
                .AddScoped<IFamilyRepository, FamilyRepository>()
                .AddScoped<IInstitutionRepository, InstitutionRepository>()
                .AddScoped<IReferenceDataRepository, ReferenceDataRepository>()
                .AddScoped<IReportReader, ReportReader>()
                .AddScoped<IAuthorisationReader, AuthorisationReader>()
                .AddScoped<IStockHoldingRepository, StockHoldingRepository>()
                .AddScoped<ITransactionRepository, TransactionRepository>()
                .AddScoped<ITagRepository, TagRepository>()
                .AddScoped<IAccountRepository, UtilityAccountRepository>()
                .AddScoped<IForecastRepository, ForecastRepository>()
                .AddScoped<IRetirementRepository, RetirementRepository>()
        ;

    public static IServiceCollection AddEntities(this IServiceCollection services) =>
        services.AddAggregateRoots<MooBankContext>(typeof(IGroupRepository).Assembly)
                // TagRelationship is a read-model over the TagHierarchies transitive-closure view,
                // not an aggregate root. It stays queryable so consumers can expand ancestor/descendant
                // sets, which cannot be expressed by navigating Tag.Tags (direct children only).
                .AddQueryable<Asm.MooBank.Domain.Entities.TagRelationships.TagRelationship, MooBankContext>()
                // InstrumentOwner is the Instrument-to-User link, not an aggregate root. The
                // retirement member guard reads it to confirm an account belongs to the person it
                // is being recorded against, which navigating from Instrument cannot answer
                // without loading the aggregate.
                .AddQueryable<Asm.MooBank.Domain.Entities.Instrument.InstrumentOwner, MooBankContext>()
                // Age Pension rates are national reference data, read by the retirement projection
                // and edited in settings. Not an aggregate root — nothing owns them.
                .AddQueryable<Asm.MooBank.Domain.Entities.ReferenceData.PensionRate, MooBankContext>()
                .AddQueryable<Asm.MooBank.Domain.Entities.ReferenceData.GrowthStrategyRate, MooBankContext>()
                .AddQueryable<Asm.MooBank.Domain.Entities.ReferenceData.MinimumDrawdownRate, MooBankContext>()
                // The kinds of service charge a bill can carry: seeded reference data, offered to
                // the bill form and the import tool. Not an aggregate root — nothing owns them.
                .AddQueryable<Asm.MooBank.Domain.Entities.Utility.ChargeType, MooBankContext>()
                .AddQueryable<Asm.MooBank.Domain.Entities.Instrument.VirtualInstrument, MooBankContext>();

    public static IServiceCollection AddImporterFactory(this IServiceCollection services) =>
        services.AddTransient<IImporterFactory, ImporterFactory>();
}
