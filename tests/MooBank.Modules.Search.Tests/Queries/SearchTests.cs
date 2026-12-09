using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Forecast;
using Asm.MooBank.Domain.Entities.Group;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Domain.Entities.Retirement;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Tag;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Domain.Entities;
using Asm.MooBank.Infrastructure;
using Asm.MooBank.Modules.Search.Models;
using Asm.MooBank.Modules.Search.Queries;
using Asm.MooBank.Modules.Search.Tests.Support;
using Microsoft.AspNetCore.Http;
using DomainAsset = Asm.MooBank.Domain.Entities.Asset.Asset;
using DomainUtilityAccount = Asm.MooBank.Domain.Entities.Utility.Account;
using SearchQuery = Asm.MooBank.Modules.Search.Queries.Search;

namespace Asm.MooBank.Modules.Search.Tests.Queries;

/// <summary>Unit tests for the <see cref="SearchHandler"/> handler.</summary>
[Trait("Category", "Unit")]
public class SearchTests : IDisposable
{
    private readonly Asm.MooBank.Models.User _user = TestDbContextFactory.CreateTestUser();
    private readonly MooBankContext _context;

    public SearchTests()
    {
        _context = TestDbContextFactory.Create(_user);
    }

    public void Dispose() => _context.Dispose();

    /// <summary>
    /// Given a term shorter than two characters once trimmed
    /// When the search is run
    /// Then a bad request is raised
    /// </summary>
    [Theory]
    [InlineData("a")]
    [InlineData(" a ")]
    public async Task Handle_TermUnderTwoCharacters_Throws(string term)
    {
        var handler = CreateHandler();

        await Assert.ThrowsAsync<BadHttpRequestException>(async () => await handler.Handle(new SearchQuery(term), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Given an accessible account named "ING Offset"
    /// When searching for "offset"
    /// Then the account is returned as an Account
    /// </summary>
    [Fact]
    public async Task Handle_MatchesAccountNameCaseInsensitively()
    {
        var account = AddAccount("ING Offset");
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("offset"), TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(results.Groups).Items);
        Assert.Equal(SearchResultType.Account, item.Type);
        Assert.Equal(account.Id.ToString(), item.Id);
    }

    /// <summary>
    /// Given an account the user neither owns nor has shared with them, and a transaction on it
    /// When searching
    /// Then neither the account nor the transaction is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesInstrumentsNotAccessible()
    {
        var account = AddAccount("Hidden Savings", accessible: false);
        _context.Add(NewTransaction(account.Id, "Hidden Savings deposit"));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("hidden"), TestContext.Current.CancellationToken);

        Assert.Empty(results.Groups);
        Assert.Equal(0, results.Transactions.Total);
        Assert.Empty(results.Transactions.Accounts);
    }

    /// <summary>
    /// Given an account that is only in the user's shared accounts
    /// When searching
    /// Then it is returned
    /// </summary>
    [Fact]
    public async Task Handle_IncludesSharedAccounts()
    {
        var account = AddAccount("Family Joint", accessible: false);
        _user.SharedAccounts = [account.Id];
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("joint"), TestContext.Current.CancellationToken);

        Assert.Single(Assert.Single(results.Groups).Items);
    }

    /// <summary>
    /// Given a closed account, a closed virtual account and an open virtual account under a closed parent, each with a transaction
    /// When searching
    /// Then none are returned and no transactions are counted
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesClosedInstruments()
    {
        var closed = AddAccount("Zeta Closed", closedDate: DateOnly.FromDateTime(DateTime.Today));
        var open = AddAccount("Zeta Open Parent");
        var closedVirtual = AddVirtual("Zeta Closed Virtual", open.Id, closedDate: DateOnly.FromDateTime(DateTime.Today));
        var orphaned = AddVirtual("Zeta Orphaned Virtual", closed.Id);
        _context.Add(NewTransaction(closed.Id, "zeta one"));
        _context.Add(NewTransaction(closedVirtual.Id, "zeta two"));
        _context.Add(NewTransaction(orphaned.Id, "zeta three"));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("zeta"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.Account, group.Type);
        Assert.Equal("Zeta Open Parent", Assert.Single(group.Items).Name);
        Assert.Equal(0, results.Transactions.Total);
    }

    /// <summary>
    /// Given an open virtual account under an open accessible parent
    /// When searching
    /// Then the item carries the parent id and the parent name as subtitle
    /// </summary>
    [Fact]
    public async Task Handle_VirtualAccount_CarriesParent()
    {
        var parent = AddAccount("Everyday");
        AddVirtual("Holiday Pot", parent.Id);
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("holiday"), TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(results.Groups).Items);
        Assert.Equal(SearchResultType.VirtualAccount, item.Type);
        Assert.Equal(parent.Id.ToString(), item.ParentId);
        Assert.Equal("Everyday", item.Subtitle);
    }

    /// <summary>
    /// Given an accessible share holding with symbol CBA
    /// When searching for "cba"
    /// Then the share is returned with the symbol as subtitle
    /// </summary>
    [Fact]
    public async Task Handle_ShareMatchesSymbol()
    {
        var share = new StockHolding(Guid.NewGuid()) { Name = "Commonwealth Bank", Symbol = new StockSymbolEntity("CBA", "AX") };
        _context.Add(share);
        _user.Accounts = _user.Accounts.Append(share.Id);
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("cba"), TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(results.Groups).Items);
        Assert.Equal(SearchResultType.Share, item.Type);
        Assert.Equal("CBA", item.Subtitle);
    }

    /// <summary>
    /// Given a soft-deleted tag and a tag belonging to another family
    /// When searching
    /// Then only the user's live tag is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesSoftDeletedAndOtherFamilyTags()
    {
        _context.Add(new Tag(1) { Name = "Groceries", FamilyId = _user.FamilyId });
        _context.Add(new Tag(2) { Name = "Groceries Old", FamilyId = _user.FamilyId, Deleted = true });
        _context.Add(new Tag(3) { Name = "Groceries Other", FamilyId = Guid.NewGuid() });
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("groceries"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.Tag, group.Type);
        Assert.Equal("Groceries", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given an archived forecast plan and a live one
    /// When searching
    /// Then only the live plan is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesArchivedForecastPlans()
    {
        _context.Add(NewForecastPlan("Plan Live", false));
        _context.Add(NewForecastPlan("Plan Archived", true));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("plan"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.ForecastPlan, group.Type);
        Assert.Equal("Plan Live", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given seven matching tags
    /// When searching with the default limit and with a limit of 100
    /// Then five items are returned with a total of seven, then all seven
    /// </summary>
    [Fact]
    public async Task Handle_CapsItemsButReportsTotal()
    {
        for (var i = 1; i <= 7; i++)
        {
            _context.Add(new Tag(i) { Name = $"Tag {i}", FamilyId = _user.FamilyId });
        }

        await SaveAsync();

        var capped = Assert.Single((await CreateHandler().Handle(new SearchQuery("tag"), TestContext.Current.CancellationToken)).Groups);
        var all = Assert.Single((await CreateHandler().Handle(new SearchQuery("tag", 100), TestContext.Current.CancellationToken)).Groups);

        Assert.Equal(5, capped.Items.Count());
        Assert.Equal(7, capped.Total);
        Assert.Equal(7, all.Items.Count());
    }

    /// <summary>
    /// Given tags "Scar Fund", "Car Wash" and "Car Loan"
    /// When searching for "Car"
    /// Then names starting with the term come first, then by name
    /// </summary>
    [Fact]
    public async Task Handle_OrdersStartsWithFirst()
    {
        _context.Add(new Tag(1) { Name = "Scar Fund", FamilyId = _user.FamilyId });
        _context.Add(new Tag(2) { Name = "Car Wash", FamilyId = _user.FamilyId });
        _context.Add(new Tag(3) { Name = "Car Loan", FamilyId = _user.FamilyId });
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("Car"), TestContext.Current.CancellationToken);

        Assert.Equal(["Car Loan", "Car Wash", "Scar Fund"], Assert.Single(results.Groups).Items.Select(i => i.Name));
    }

    /// <summary>
    /// Given matches in several types and none in others
    /// When searching
    /// Then empty groups are omitted and the rest follow enum order
    /// </summary>
    [Fact]
    public async Task Handle_EmptyGroupsOmitted_AndGroupsInFixedOrder()
    {
        _context.Add(new Group(Guid.NewGuid()) { Name = "Mix Group", OwnerId = _user.Id });
        _context.Add(new Tag(1) { Name = "Mix Tag", FamilyId = _user.FamilyId });
        AddAccount("Mix Account");
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("mix"), TestContext.Current.CancellationToken);

        Assert.Equal([SearchResultType.Account, SearchResultType.Tag, SearchResultType.Group], results.Groups.Select(g => g.Type));
    }

    /// <summary>
    /// Given tags "50% Off" and "500 Club"
    /// When searching for "50%"
    /// Then only "50% Off" matches
    /// </summary>
    [Fact]
    public async Task Handle_LikeMetacharactersMatchLiterally()
    {
        _context.Add(new Tag(1) { Name = "50% Off", FamilyId = _user.FamilyId });
        _context.Add(new Tag(2) { Name = "500 Club", FamilyId = _user.FamilyId });
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("50%"), TestContext.Current.CancellationToken);

        Assert.Equal("50% Off", Assert.Single(Assert.Single(results.Groups).Items).Name);
    }

    /// <summary>
    /// Given three matching transactions in account A and one in account B
    /// When searching
    /// Then the summary totals four with A (3) before B (1)
    /// </summary>
    [Fact]
    public async Task Handle_TransactionSummary_CountsPerAccount()
    {
        var a = AddAccount("Account A");
        var b = AddAccount("Account B");
        _context.Add(NewTransaction(b.Id, "Coffee shop"));
        _context.Add(NewTransaction(a.Id, "Coffee beans"));
        _context.Add(NewTransaction(a.Id, "Coffee machine"));
        _context.Add(NewTransaction(a.Id, "COFFEE"));
        _context.Add(NewTransaction(a.Id, "Lunch"));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("coffee"), TestContext.Current.CancellationToken);

        Assert.Equal(4, results.Transactions.Total);
        Assert.Equal([(a.Id, 3), (b.Id, 1)], results.Transactions.Accounts.Select(m => (m.InstrumentId, m.Count)));
        Assert.Equal("Account A", results.Transactions.Accounts.First().Name);
    }

    /// <summary>
    /// Given a group owned by the user and a same-named group owned by another user
    /// When searching
    /// Then only the user's group is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesOtherUsersGroups()
    {
        _context.Add(new Group(Guid.NewGuid()) { Name = "Holiday Group", OwnerId = _user.Id });
        _context.Add(new Group(Guid.NewGuid()) { Name = "Holiday Group Other", OwnerId = Guid.NewGuid() });
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("holiday group"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.Group, group.Type);
        Assert.Equal("Holiday Group", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given a forecast plan in the user's family and a same-named plan in another family
    /// When searching
    /// Then only the user's family plan is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesOtherFamilyForecastPlans()
    {
        _context.Add(NewForecastPlan("Scope Plan", false));
        var other = NewForecastPlan("Scope Plan Other", false);
        other.FamilyId = Guid.NewGuid();
        _context.Add(other);
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("scope plan"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.ForecastPlan, group.Type);
        Assert.Equal("Scope Plan", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given a retirement plan in the user's family and a same-named plan in another family
    /// When searching
    /// Then only the user's family plan is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesOtherFamilyRetirementPlans()
    {
        var assumptions = new RetirementAssumptions(0.03m, 0.12m, 0.15m, 90, 60000m, 2);
        _context.Add(RetirementPlan.Create(_user.FamilyId, "Nest Egg", assumptions));
        _context.Add(RetirementPlan.Create(Guid.NewGuid(), "Nest Egg Other", assumptions));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("nest egg"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.RetirementPlan, group.Type);
        Assert.Equal("Nest Egg", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given accessible and inaccessible shares, and an accessible closed share, with matching names
    /// When searching
    /// Then only the accessible open share is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesInaccessibleAndClosedShares()
    {
        AddShare("Scope Share Open", accessible: true);
        AddShare("Scope Share Hidden", accessible: false);
        AddShare("Scope Share Closed", accessible: true, closedDate: DateOnly.FromDateTime(DateTime.Today));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("scope share"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.Share, group.Type);
        Assert.Equal("Scope Share Open", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given accessible and inaccessible assets, and an accessible closed asset, with matching names
    /// When searching
    /// Then only the accessible open asset is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesInaccessibleAndClosedAssets()
    {
        AddAsset("Scope Asset Open", accessible: true);
        AddAsset("Scope Asset Hidden", accessible: false);
        AddAsset("Scope Asset Closed", accessible: true, closedDate: DateOnly.FromDateTime(DateTime.Today));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("scope asset"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.Asset, group.Type);
        Assert.Equal("Scope Asset Open", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given accessible and inaccessible bill accounts, and an accessible closed bill account, with matching names
    /// When searching
    /// Then only the accessible open bill account is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesInaccessibleAndClosedBillAccounts()
    {
        AddBillAccount("Scope Bills Open", accessible: true);
        AddBillAccount("Scope Bills Hidden", accessible: false);
        AddBillAccount("Scope Bills Closed", accessible: true, closedDate: DateOnly.FromDateTime(DateTime.Today));
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("scope bills"), TestContext.Current.CancellationToken);

        var group = Assert.Single(results.Groups);
        Assert.Equal(SearchResultType.BillAccount, group.Type);
        Assert.Equal("Scope Bills Open", Assert.Single(group.Items).Name);
    }

    /// <summary>
    /// Given a rule on an accessible account that applies when a transaction contains "WOOLWORTHS"
    /// When searching for "woolworths"
    /// Then the rule is returned with its account as parent and subtitle
    /// </summary>
    [Fact]
    public async Task Handle_MatchesRuleContains()
    {
        var account = AddAccount("Everyday");
        AddRule(account.Id, "WOOLWORTHS");
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("woolworths"), TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(results.Groups).Items);
        Assert.Equal(SearchResultType.Rule, item.Type);
        Assert.Equal("WOOLWORTHS", item.Name);
        Assert.Equal(account.Id.ToString(), item.ParentId);
        Assert.Equal("Everyday", item.Subtitle);
    }

    /// <summary>
    /// Given a rule whose description is "Weekly groceries"
    /// When searching for "groceries"
    /// Then the rule is returned
    /// </summary>
    [Fact]
    public async Task Handle_MatchesRuleDescription()
    {
        var account = AddAccount("Everyday");
        AddRule(account.Id, "WOOLWORTHS", "Weekly groceries");
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("groceries"), TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(results.Groups).Items);
        Assert.Equal(SearchResultType.Rule, item.Type);
    }

    /// <summary>
    /// Given matching rules on an inaccessible account and on a closed account
    /// When searching
    /// Then neither rule is returned
    /// </summary>
    [Fact]
    public async Task Handle_ExcludesRulesOnInaccessibleOrClosedAccounts()
    {
        var hidden = AddAccount("Someone Else's", accessible: false);
        var closed = AddAccount("Old Account", closedDate: new DateOnly(2020, 1, 1));
        AddRule(hidden.Id, "WOOLWORTHS");
        AddRule(closed.Id, "WOOLWORTHS");
        await SaveAsync();

        var results = await CreateHandler().Handle(new SearchQuery("woolworths"), TestContext.Current.CancellationToken);

        Assert.DoesNotContain(results.Groups, g => g.Type == SearchResultType.Rule);
    }

    private SearchHandler CreateHandler() => new(
        _context.Set<LogicalAccount>(),
        _context.Set<VirtualInstrument>(),
        _context.Set<StockHolding>(),
        _context.Set<DomainAsset>(),
        _context.Set<DomainUtilityAccount>(),
        _context.Set<Tag>(),
        _context.Set<Group>(),
        _context.Set<ForecastPlan>(),
        _context.Set<RetirementPlan>(),
        _context.Set<Rule>(),
        _context.Set<Transaction>(),
        _user);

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

    private void AddShare(string name, bool accessible, DateOnly? closedDate = null)
    {
        var share = new StockHolding(Guid.NewGuid()) { Name = name, Symbol = new StockSymbolEntity("XYZ", "AX"), ClosedDate = closedDate };
        _context.Add(share);
        Grant(share.Id, accessible);
    }

    private void AddAsset(string name, bool accessible, DateOnly? closedDate = null)
    {
        var asset = DomainAsset.Create(name, "Test", 100m, false, null);
        asset.ClosedDate = closedDate;
        _context.Add(asset);
        Grant(asset.Id, accessible);
    }

    private void AddBillAccount(string name, bool accessible, DateOnly? closedDate = null)
    {
        var account = DomainUtilityAccount.Create(name, null, "AUD", false, UtilityType.Electricity, "123", null);
        account.ClosedDate = closedDate;
        _context.Add(account);
        Grant(account.Id, accessible);
    }

    private void Grant(Guid id, bool accessible)
    {
        if (accessible)
        {
            _user.Accounts = _user.Accounts.Append(id);
        }
    }

    private static Transaction NewTransaction(Guid accountId, string description) => Transaction.Create(accountId, null, -10m, description, DateTime.UtcNow, null, "Test", null);

    private ForecastPlan NewForecastPlan(string name, bool archived) => new(Guid.NewGuid())
    {
        FamilyId = _user.FamilyId,
        Name = name,
        IsArchived = archived,
        StartDate = DateOnly.FromDateTime(DateTime.Today),
        EndDate = DateOnly.FromDateTime(DateTime.Today.AddYears(1)),
    };

    private void AddRule(Guid instrumentId, string contains, string? description = null) =>
        _context.Add(new Rule { InstrumentId = instrumentId, Contains = contains, Description = description });

    private async Task SaveAsync() => await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
}
