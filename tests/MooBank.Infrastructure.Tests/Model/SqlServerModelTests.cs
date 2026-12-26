#nullable enable
using Asm.Domain.Infrastructure;
using Asm.MooBank.Domain.Entities;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Modules.Reports.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Asm.MooBank.Infrastructure.Tests.Model;

/// <summary>
/// Unit tests for the SQL Server mapping of the <see cref="MooBankContext"/> model.
/// </summary>
[Trait("Category", "Unit")]
public class SqlServerModelTests
{
    /// <summary>
    /// Given the MooBank model built for SQL Server
    /// When the model is finalised
    /// Then no decimal property falls back to EF's default store type
    /// </summary>
    [Fact]
    public void Model_EveryDecimalProperty_HasAStoreType()
    {
        List<string> unconfigured = [];

        var options = new DbContextOptionsBuilder<MooBankContext>()
            .UseSqlServer("Server=unused")
            .EnableServiceProviderCaching(false)
            .LogTo(
                (eventId, _) => eventId == SqlServerEventId.DecimalTypeDefaultWarning,
                eventData => unconfigured.Add(eventData is PropertyEventData p ? $"{p.Property.DeclaringType.DisplayName()}.{p.Property.Name}" : eventData.ToString()))
            .Options;

        using var context = new MooBankContext(options, new Mock<IPublisher>().Object);

        _ = context.Model;

        Assert.True(unconfigured.Count == 0, String.Join(Environment.NewLine, unconfigured));
    }

    /// <summary>
    /// Given the MooBank model built for SQL Server
    /// When a stock holding's symbol is mapped
    /// Then its lengths match the CHAR(5) and CHAR(2) columns
    /// </summary>
    [Fact]
    public void StockHoldingSymbol_LengthsMatchTheColumns()
    {
        var options = new DbContextOptionsBuilder<MooBankContext>().UseSqlServer("Server=unused").Options;

        using var context = new MooBankContext(options, new Mock<IPublisher>().Object);

        var symbol = context.Model.FindEntityType(typeof(StockHolding))!.FindNavigation(nameof(StockHolding.Symbol))!.TargetEntityType;

        Assert.Equal(5, symbol.FindProperty(nameof(StockSymbolEntity.Symbol))!.GetMaxLength());
        Assert.Equal(2, symbol.FindProperty(nameof(StockSymbolEntity.Exchange))!.GetMaxLength());
    }

    /// <summary>
    /// Given the MooBank model built for SQL Server
    /// When the transactions for the investment performance report are queried
    /// Then the query translates, and includes deleted tags but only the family's own
    /// </summary>
    [Fact]
    public void InvestmentPerformanceTransactions_Translate()
    {
        var options = new DbContextOptionsBuilder<MooBankContext>().UseSqlServer("Server=unused").Options;

        using var context = new MooBankContext(options, new Mock<IPublisher>().Object);

        var sql = context.Set<Domain.Entities.Transactions.Transaction>().SelectRows([Guid.NewGuid()]).ToQueryString();

        Assert.Contains("[TransactionTime]", sql);
        Assert.Contains("[FamilyId]", sql);
        Assert.DoesNotContain("[Deleted]", sql);
    }
}
