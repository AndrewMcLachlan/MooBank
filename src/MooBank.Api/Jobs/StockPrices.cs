using Microsoft.Azure.WebJobs;

namespace Asm.MooBank.Api.Jobs;

public class StockPrices(IServiceScopeFactory serviceScopeFactory, ILogger<StockPrices> logger)
{
#if DEBUG
    private const bool RunOnStartup = true;
#else
    private const bool RunOnStartup = false;
#endif

    [FunctionName("StockPrices")]
    public async Task Run([TimerTrigger("0 0 0 * * *", RunOnStartup = RunOnStartup)] TimerInfo _, CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<Asm.MooBank.Services.IStockPriceService>();
        await service.Update(cancellationToken);

        try
        {
            await service.Backfill(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Stock price backfill failed");
        }
    }
}
