using Microsoft.EntityFrameworkCore;

namespace Asm.MooBank.Domain.Entities.StockHolding;

public class IncludeTransactionsSpecification : ISpecification<StockHolding>
{
    public IQueryable<StockHolding> Apply(IQueryable<StockHolding> query) =>
        query.Include(s => s.Transactions);
}
