using Asm.MooBank.Domain;
using Asm.MooBank.Domain.Entities.Transactions.Specifications;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Transactions.Models.Extensions;
using Microsoft.AspNetCore.Http;
using DomainInstrument = Asm.MooBank.Domain.Entities.Instrument.Instrument;
using DomainVirtualInstrument = Asm.MooBank.Domain.Entities.Instrument.VirtualInstrument;
using PagedResult = Asm.PagedResult<Asm.MooBank.Models.Transaction>;

namespace Asm.MooBank.Modules.Transactions.Queries.Transactions;

public record SearchAll : IQuery<PagedResult>, ISortable
{
    public required string Q { get; init; }

    public Guid[]? AccountIds { get; init; }

    public required int PageSize { get; init; }

    public required int PageNumber { get; init; }

    public string? SortField { get; init; }

    public SortDirection SortDirection { get; init; } = SortDirection.Descending;
}

internal class SearchAllHandler(IQueryable<Domain.Entities.Transactions.Transaction> transactions, IQueryable<DomainInstrument> instruments, IQueryable<DomainVirtualInstrument> virtualInstruments, User user, ISecurity security) : IQueryHandler<SearchAll, PagedResult>
{
    private const int MinimumTermLength = 2;

    public async ValueTask<PagedResult> Handle(SearchAll query, CancellationToken cancellationToken)
    {
        var term = query.Q?.Trim() ?? String.Empty;

        if (term.Length < MinimumTermLength)
        {
            throw new BadHttpRequestException($"The search term must be at least {MinimumTermLength} characters.");
        }

        foreach (var accountId in query.AccountIds ?? [])
        {
            await security.AssertInstrumentViewer(accountId);
        }

        var accessibleIds = user.Accounts.Concat(user.SharedAccounts).Distinct().ToList();

        var parentIds = await instruments.Where(i => accessibleIds.Contains(i.Id) && i.ClosedDate == null && !(i is DomainVirtualInstrument)).Select(i => i.Id).ToListAsync(cancellationToken);
        var openVirtualIds = await virtualInstruments.Where(v => v.ClosedDate == null && parentIds.Contains(v.ParentInstrumentId)).Select(v => v.Id).ToListAsync(cancellationToken);

        var openIds = parentIds.Concat(openVirtualIds).ToList();

        if (query.AccountIds is { Length: > 0 })
        {
            openIds = openIds.Intersect(query.AccountIds).ToList();
        }

        var pattern = LikePattern.Contains(term);
        var matches = transactions.Where(t => openIds.Contains(t.AccountId) && EF.Functions.Like(t.Description, pattern, LikePattern.EscapeCharacter));

        var total = await matches.IgnoreQueryFilters(["SoftDelete"]).CountAsync(cancellationToken);

        var results = await matches.Specify(new IncludeAllSpecification()).Specify(new SortSpecification(query with { SortField = TransactionSortFields.Map(query.SortField) })).IgnoreQueryFilters(["SoftDelete"]).Page(query.PageSize, query.PageNumber).ToModel().ToListAsync(cancellationToken);

        return new PagedResult
        {
            Results = results,
            Total = total,
        };
    }
}
