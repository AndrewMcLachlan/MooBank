namespace Asm.MooBank.Modules.Search.Models;

public enum SearchResultType
{
    Account,
    VirtualAccount,
    Share,
    Asset,
    BillAccount,
    Tag,
    Group,
    ForecastPlan,
    RetirementPlan,
    Rule,
}

public record SearchResultItem(SearchResultType Type, string Id, string Name, string? ParentId, string? Subtitle);

public record SearchResultGroup(SearchResultType Type, int Total, IEnumerable<SearchResultItem> Items);

public record TransactionAccountMatch(Guid InstrumentId, string Name, int Count);

public record TransactionMatchSummary(int Total, IEnumerable<TransactionAccountMatch> Accounts);

public record SearchResults(string Query, IEnumerable<SearchResultGroup> Groups, TransactionMatchSummary Transactions);
