using System.ComponentModel;
using Asm.MooBank.Commands;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Modules.Stocks.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Asm.MooBank.Modules.Stocks.Commands.Transactions;

[DisplayName("UpdateStockTransactionKind")]
public sealed record UpdateKind(Guid InstrumentId, Guid TransactionId, StockTransactionKind Kind) : InstrumentIdCommand(InstrumentId), ICommand<StockTransaction>
{
    public static async ValueTask<UpdateKind?> BindAsync(HttpContext httpContext)
    {
        var options = httpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>();

        if (!Guid.TryParse(httpContext.Request.RouteValues["instrumentId"] as string, out Guid instrumentId)) throw new BadHttpRequestException("Invalid instrument ID");
        if (!Guid.TryParse(httpContext.Request.RouteValues["transactionId"] as string, out Guid transactionId)) throw new BadHttpRequestException("Invalid transaction ID");

        var command = await System.Text.Json.JsonSerializer.DeserializeAsync<UpdateKind>(httpContext.Request.Body, options.Value.SerializerOptions, cancellationToken: httpContext.RequestAborted)
            ?? throw new BadHttpRequestException("A request body is required");

        return command with { InstrumentId = instrumentId, TransactionId = transactionId };
    }
}

internal class UpdateKindHandler(IStockHoldingRepository stockHoldingRepository, IUnitOfWork unitOfWork) : ICommandHandler<UpdateKind, StockTransaction>
{
    public async ValueTask<StockTransaction> Handle(UpdateKind command, CancellationToken cancellationToken)
    {
        var stockHolding = await stockHoldingRepository.Get(command.InstrumentId, new IncludeTransactionsSpecification(), cancellationToken);

        var transaction = stockHolding.Transactions.SingleOrDefault(t => t.Id == command.TransactionId)
            ?? throw new NotFoundException($"Transaction with ID {command.TransactionId} not found in stock holding {command.InstrumentId}");

        if (command.Kind == StockTransactionKind.Dividend) throw new InvalidOperationException("A transaction cannot be changed to a dividend.");
        if (transaction.Kind == StockTransactionKind.Dividend) throw new InvalidOperationException("A dividend cannot be changed to another kind.");
        if (transaction.TransactionType != TransactionType.Credit) throw new InvalidOperationException("Only a purchase can be changed to or from a dividend reinvestment.");

        transaction.Kind = command.Kind;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return transaction.ToModel();
    }
}
