using Asm.MooBank.Domain.Entities.Transactions;

namespace Asm.MooBank.Infrastructure.EntityConfigurations;

internal class StockTransactionConfiguration : IEntityTypeConfiguration<StockTransaction>
{
    public void Configure(EntityTypeBuilder<StockTransaction> builder)
    {
        builder.Property(e => e.TransactionType)
            .HasColumnName($"{nameof(Transaction.TransactionType)}Id")
            .HasConversion(e => (int)e, e => (TransactionType)e)
            .HasDefaultValue(TransactionType.Debit)
            .HasSentinel(TransactionType.NotSet);

        builder.Property(e => e.Kind)
            .HasConversion(e => (byte)e, e => (StockTransactionKind)e)
            .HasDefaultValue(StockTransactionKind.Trade);
    }
}
