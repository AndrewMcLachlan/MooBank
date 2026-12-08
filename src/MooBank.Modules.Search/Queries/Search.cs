using Asm.MooBank.Domain;
using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Forecast;
using Asm.MooBank.Domain.Entities.Group;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Domain.Entities.Retirement;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.Tag;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Modules.Search.Models;
using Microsoft.AspNetCore.Http;

namespace Asm.MooBank.Modules.Search.Queries;

public record Search(string Q, int? Limit = null) : IQuery<SearchResults>;

internal class SearchHandler(IQueryable<LogicalAccount> logicalAccounts, IQueryable<VirtualInstrument> virtualInstruments, IQueryable<StockHolding> stockHoldings, IQueryable<Domain.Entities.Asset.Asset> assets, IQueryable<Domain.Entities.Utility.Account> billAccounts, IQueryable<Tag> tags, IQueryable<Group> groups, IQueryable<ForecastPlan> forecastPlans, IQueryable<RetirementPlan> retirementPlans, IQueryable<Rule> rules, IQueryable<Transaction> transactions, Asm.MooBank.Models.User user) : IQueryHandler<Search, SearchResults>
{
    private const int MinimumTermLength = 2;
    private const int DefaultLimit = 5;
    private const int MaximumLimit = 100;

    public async ValueTask<SearchResults> Handle(Search request, CancellationToken cancellationToken = default)
    {
        var term = request.Q?.Trim() ?? String.Empty;

        if (term.Length < MinimumTermLength)
        {
            throw new BadHttpRequestException($"The search term must be at least {MinimumTermLength} characters.");
        }

        var limit = Math.Clamp(request.Limit ?? DefaultLimit, 1, MaximumLimit);
        var pattern = LikePattern.Contains(term);
        var lowerTerm = term.ToLower();
        var accessibleIds = user.Accounts.Concat(user.SharedAccounts).Distinct().ToList();

        var openAccounts = await logicalAccounts.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null).Select(i => new InstrumentName { Id = i.Id, Name = i.Name }).ToListAsync(cancellationToken);
        var openAccountIds = openAccounts.Select(a => a.Id).ToList();

        var parents = new List<InstrumentName>(openAccounts);
        parents.AddRange(await stockHoldings.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null).Select(i => new InstrumentName { Id = i.Id, Name = i.Name }).ToListAsync(cancellationToken));
        parents.AddRange(await assets.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null).Select(i => new InstrumentName { Id = i.Id, Name = i.Name }).ToListAsync(cancellationToken));
        parents.AddRange(await billAccounts.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null).Select(i => new InstrumentName { Id = i.Id, Name = i.Name }).ToListAsync(cancellationToken));

        var parentIds = parents.Select(p => p.Id).ToList();

        var openVirtuals = await virtualInstruments.Where(v => v.ClosedDate == null && parentIds.Contains(v.ParentInstrumentId)).Select(v => new InstrumentName { Id = v.Id, Name = v.Name }).ToListAsync(cancellationToken);

        var openIds = parentIds.Concat(openVirtuals.Select(v => v.Id)).ToList();
        var names = parents.Concat(openVirtuals).ToDictionary(i => i.Id, i => i.Name);
        var parentNames = parents.ToDictionary(p => p.Id, p => p.Name);

        var groupResults = new List<SearchResultGroup?>
        {
            await GetGroup(SearchResultType.Account, logicalAccounts.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null && EF.Functions.Like(i.Name, pattern, LikePattern.EscapeCharacter)).Select(i => new Row { Id = new RowId(i.Id), Name = i.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.VirtualAccount, virtualInstruments.Where(v => v.ClosedDate == null && parentIds.Contains(v.ParentInstrumentId) && EF.Functions.Like(v.Name, pattern, LikePattern.EscapeCharacter)).Select(v => new Row { Id = new RowId(v.Id), Name = v.Name, ParentGuid = v.ParentInstrumentId }), lowerTerm, limit, cancellationToken, row => row with { Subtitle = parentNames[row.ParentGuid!.Value] }),
            await GetGroup(SearchResultType.Share, stockHoldings.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null && (EF.Functions.Like(i.Name, pattern, LikePattern.EscapeCharacter) || EF.Functions.Like(i.Symbol.Symbol, pattern, LikePattern.EscapeCharacter))).Select(i => new Row { Id = new RowId(i.Id), Name = i.Name, Subtitle = i.Symbol.Symbol }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.Asset, assets.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null && EF.Functions.Like(i.Name, pattern, LikePattern.EscapeCharacter)).Select(i => new Row { Id = new RowId(i.Id), Name = i.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.BillAccount, billAccounts.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null && EF.Functions.Like(i.Name, pattern, LikePattern.EscapeCharacter)).Select(i => new Row { Id = new RowId(i.Id), Name = i.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.Tag, tags.Where(t => EF.Functions.Like(t.Name, pattern, LikePattern.EscapeCharacter)).Select(t => new Row { Id = new RowId(t.Id), Name = t.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.Group, groups.Where(g => g.OwnerId == user.Id && EF.Functions.Like(g.Name, pattern, LikePattern.EscapeCharacter)).Select(g => new Row { Id = new RowId(g.Id), Name = g.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.ForecastPlan, forecastPlans.Where(p => p.FamilyId == user.FamilyId && !p.IsArchived && EF.Functions.Like(p.Name, pattern, LikePattern.EscapeCharacter)).Select(p => new Row { Id = new RowId(p.Id), Name = p.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.RetirementPlan, retirementPlans.Where(p => p.FamilyId == user.FamilyId && EF.Functions.Like(p.Name, pattern, LikePattern.EscapeCharacter)).Select(p => new Row { Id = new RowId(p.Id), Name = p.Name }), lowerTerm, limit, cancellationToken),
            await GetGroup(SearchResultType.Rule, rules.Where(r => openAccountIds.Contains(r.InstrumentId) && (EF.Functions.Like(r.Contains, pattern, LikePattern.EscapeCharacter) || EF.Functions.Like(r.Description!, pattern, LikePattern.EscapeCharacter))).Select(r => new Row { Id = new RowId(r.Id), Name = r.Contains, ParentGuid = r.InstrumentId }), lowerTerm, limit, cancellationToken, row => row with { Subtitle = parentNames[row.ParentGuid!.Value] }),
        };

        var counts = await transactions.Where(t => openIds.Contains(t.AccountId) && EF.Functions.Like(t.Description, pattern, LikePattern.EscapeCharacter)).GroupBy(t => t.AccountId).Select(g => new { InstrumentId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        var accounts = counts.OrderByDescending(c => c.Count).ThenBy(c => names[c.InstrumentId]).Select(c => new TransactionAccountMatch(c.InstrumentId, names[c.InstrumentId], c.Count)).ToList();

        return new SearchResults(term, groupResults.OfType<SearchResultGroup>().ToList(), new TransactionMatchSummary(accounts.Sum(a => a.Count), accounts));
    }

    private static async Task<SearchResultGroup?> GetGroup(SearchResultType type, IQueryable<Row> matches, string lowerTerm, int limit, CancellationToken cancellationToken, Func<Row, Row>? enrich = null)
    {
        var total = await matches.CountAsync(cancellationToken);

        if (total == 0)
        {
            return null;
        }

        var rows = await matches.OrderByDescending(r => r.Name.ToLower().StartsWith(lowerTerm)).ThenBy(r => r.Name).Take(limit).ToListAsync(cancellationToken);

        return new SearchResultGroup(type, total, rows.Select(r => enrich?.Invoke(r) ?? r).Select(r => new SearchResultItem(type, r.Id.Value!.ToString()!, r.Name, r.ParentGuid?.ToString(), r.Subtitle)).ToList());
    }

    private readonly union RowId(Guid, int);

    private sealed record Row
    {
        public RowId Id { get; init; }

        public string Name { get; init; } = String.Empty;

        public Guid? ParentGuid { get; init; }

        public string? Subtitle { get; init; }
    }

    private sealed record InstrumentName
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = String.Empty;
    }
}
