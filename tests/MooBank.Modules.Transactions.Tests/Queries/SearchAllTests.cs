using Asm.MooBank.Security;
using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Infrastructure;
using Asm.MooBank.Modules.Transactions.Queries.Transactions;
using Asm.MooBank.Modules.Transactions.Tests.Support;
using Microsoft.AspNetCore.Http;
using DomainTransaction = Asm.MooBank.Domain.Entities.Transactions.Transaction;

namespace Asm.MooBank.Modules.Transactions.Tests.Queries;

/// <summary>Unit tests for the <see cref="SearchAllHandler"/> handler.</summary>
[Trait("Category", "Unit")]
public class SearchAllTests : IDisposable
{
    private readonly Asm.MooBank.Models.User _user = TestDbContextFactory.CreateTestUser();
    private readonly MooBankContext _context;
    private readonly Mock<ISecurity> _security = new();

    public SearchAllTests()
    {
        _context = TestDbContextFactory.Create(_user);
    }

    public void Dispose() => _context.Dispose();

    /// <summary>
    /// Given matching transactions in two accessible accounts
    /// When searching all accounts
    /// Then both are returned and the total is 2
    /// </summary>
    [Fact]
    public async Task Handle_MatchesDescriptionAcrossAccounts()
    {
        var a = AddAccount("A");
        var b = AddAccount("B");
        _context.Add(NewTransaction(a.Id, "Coffee beans"));
        _context.Add(NewTransaction(b.Id, "COFFEE shop"));
        _context.Add(NewTransaction(b.Id, "Lunch"));
        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 1 });

        Assert.Equal(2, result.Total);
        Assert.Equal(2, result.Results.Count());
    }

    /// <summary>
    /// Given matches in an inaccessible account, a closed account, a closed virtual account and a virtual account of a closed parent
    /// When searching all accounts
    /// Then only the open accessible account and open virtual account matches are returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesInaccessibleAndClosedInstruments()
    {
        var open = AddAccount("Open");
        var hidden = AddAccount("Hidden", accessible: false);
        var closed = AddAccount("Closed", closedDate: new DateOnly(2020, 1, 1));
        var openVirtual = AddVirtual("OpenV", open.Id);
        var closedVirtual = AddVirtual("ClosedV", open.Id, new DateOnly(2020, 1, 1));
        var virtualOfClosed = AddVirtual("VOfClosed", closed.Id);
        foreach (var id in new[] { open.Id, hidden.Id, closed.Id, openVirtual.Id, closedVirtual.Id, virtualOfClosed.Id })
        {
            _context.Add(NewTransaction(id, "Coffee"));
        }

        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 1 });

        Assert.Equal(new[] { open.Id, openVirtual.Id }.Order(), result.Results.Select(t => t.AccountId).Order());
        Assert.Equal(2, result.Total);
    }

    /// <summary>
    /// Given matches in three accounts
    /// When searching with two of them as accountIds
    /// Then each is asserted as viewable and only their matches are returned
    /// </summary>
    [Fact]
    public async Task Handle_AccountIds_AssertsEachAndRestricts()
    {
        var a = AddAccount("A");
        var b = AddAccount("B");
        var c = AddAccount("C");
        foreach (var id in new[] { a.Id, b.Id, c.Id })
        {
            _context.Add(NewTransaction(id, "Coffee"));
        }

        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", AccountIds = [a.Id, b.Id], PageSize = 10, PageNumber = 1 });

        _security.Verify(s => s.AssertInstrumentViewer(a.Id), Times.Once);
        _security.Verify(s => s.AssertInstrumentViewer(b.Id), Times.Once);
        _security.Verify(s => s.AssertInstrumentViewer(c.Id), Times.Never);
        Assert.Equal(new[] { a.Id, b.Id }.Order(), result.Results.Select(t => t.AccountId).Order());
    }

    /// <summary>
    /// Given a closed account the user can access
    /// When searching with it as accountIds
    /// Then nothing is returned and no error is raised
    /// </summary>
    [Fact]
    public async Task Handle_AccountIds_ClosedAccessible_ReturnsEmpty()
    {
        var closed = AddAccount("Closed", closedDate: new DateOnly(2020, 1, 1));
        _context.Add(NewTransaction(closed.Id, "Coffee"));
        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", AccountIds = [closed.Id], PageSize = 10, PageNumber = 1 });

        Assert.Empty(result.Results);
        Assert.Equal(0, result.Total);
    }

    /// <summary>
    /// Given matching transactions at different times
    /// When searching without a sort
    /// Then the newest comes first
    /// </summary>
    [Fact]
    public async Task Handle_DefaultSort_NewestFirst()
    {
        var a = AddAccount("A");
        _context.Add(NewTransaction(a.Id, "Coffee old", DateTime.UtcNow.AddDays(-10)));
        _context.Add(NewTransaction(a.Id, "Coffee new", DateTime.UtcNow));
        _context.Add(NewTransaction(a.Id, "Coffee mid", DateTime.UtcNow.AddDays(-5)));
        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 1 });

        Assert.Equal(["Coffee new", "Coffee mid", "Coffee old"], result.Results.Select(t => t.Description));
    }

    /// <summary>
    /// Given 25 matching transactions
    /// When requesting page 3 of size 10
    /// Then 5 results are returned and the total is 25
    /// </summary>
    [Fact]
    public async Task Handle_PagesResults()
    {
        var a = AddAccount("A");
        for (var i = 0; i < 25; i++)
        {
            _context.Add(NewTransaction(a.Id, $"Coffee {i}"));
        }

        await SaveAsync();

        var result = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 3 });

        Assert.Equal(5, result.Results.Count());
        Assert.Equal(25, result.Total);
    }

    /// <summary>
    /// Given matching transactions in accounts named A and B
    /// When sorting by AccountName ascending and by AccountHolderName
    /// Then the results are ordered by account name and the sort does not throw
    /// </summary>
    [Fact]
    public async Task Handle_SortByMappedFields_Works()
    {
        var a = AddAccount("A");
        var b = AddAccount("B");
        _context.Add(NewTransaction(b.Id, "Coffee b"));
        _context.Add(NewTransaction(a.Id, "Coffee a"));
        await SaveAsync();

        var byAccount = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 1, SortField = "AccountName", SortDirection = SortDirection.Ascending });
        var byHolder = await Handle(new SearchAll { Q = "coffee", PageSize = 10, PageNumber = 1, SortField = "AccountHolderName" });

        Assert.Equal(["Coffee a", "Coffee b"], byAccount.Results.Select(t => t.Description));
        Assert.Equal(2, byHolder.Results.Count());
    }

    /// <summary>
    /// Given a term shorter than two characters once trimmed
    /// When searching
    /// Then a bad request is raised
    /// </summary>
    [Theory]
    [InlineData("a")]
    [InlineData(" a ")]
    public async Task Handle_TermUnderTwoCharacters_Throws(string term)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(async () => await Handle(new SearchAll { Q = term, PageSize = 10, PageNumber = 1 }));
    }

    private async Task<Asm.PagedResult<Asm.MooBank.Models.Transaction>> Handle(SearchAll query)
    {
        var handler = new SearchAllHandler(_context.Set<DomainTransaction>(), _context.Set<Instrument>(), _context.Set<VirtualInstrument>(), _user, _security.Object);

        return await handler.Handle(query, TestContext.Current.CancellationToken);
    }

    private LogicalAccount AddAccount(string name, bool accessible = true, DateOnly? closedDate = null)
    {
        var account = new LogicalAccount(Guid.NewGuid(), []) { Name = name, ClosedDate = closedDate };
        _context.Add(account);

        if (accessible)
        {
            _user.Accounts = _user.Accounts.Append(account.Id);
        }

        return account;
    }

    private VirtualInstrument AddVirtual(string name, Guid parentId, DateOnly? closedDate = null)
    {
        var virtualInstrument = new VirtualInstrument(Guid.NewGuid()) { Name = name, ParentInstrumentId = parentId, ClosedDate = closedDate };
        _context.Add(virtualInstrument);
        _user.Accounts = _user.Accounts.Append(virtualInstrument.Id);
        return virtualInstrument;
    }

    private static DomainTransaction NewTransaction(Guid accountId, string description, DateTime? time = null) => DomainTransaction.Create(accountId, null, -10m, description, time ?? DateTime.UtcNow, null, "Test", null);

    private async Task SaveAsync() => await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
}
