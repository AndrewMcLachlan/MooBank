using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Reports;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Reports.Models;

namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// An account transaction. Its amount is signed, and its splits take the same sign whatever theirs is.
/// </summary>
/// <param name="Date">The date.</param>
/// <param name="Amount">The amount.</param>
/// <param name="SubType">The sub-type.</param>
/// <param name="Splits">The splits.</param>
/// <param name="HasImportDetails">Whether the importer stored extra details. For superannuation, only contributions have them.</param>
internal sealed record AccountTransactionRow(DateOnly Date, decimal Amount, TransactionSubType? SubType, IReadOnlyList<SplitRow> Splits, bool HasImportDetails = false);

internal sealed record SplitRow(decimal Amount, IReadOnlyCollection<int> TagIds);

/// <summary>
/// Turns a savings or superannuation account into valuations, flows and income.
/// </summary>
internal static class AccountSeriesBuilder
{
    private const decimal LargeTransactionShare = 0.25m;

    private const string NoInterestTagNote = "Set an interest tag on this account to measure its return.";
    private const string HandKeptNote = "Balance is updated by hand, so contributions can't be separated from earnings.";
    private const string NoFinancialYearNote = "There isn't a full financial year of data yet.";
    private const string NoDeductionTagsNote = "Contributions tax and insurance count against the return until their tags are set.";
    private const string LargeTransactionNote = "A large untagged transaction counts as a return. If it was a rollover or withdrawal, tag it as a contribution.";

    /// <param name="account">The account.</param>
    /// <param name="balances">The account's month-end balances.</param>
    /// <param name="transactions">All of the account's transactions.</param>
    /// <param name="tagIds">Each configured purpose, expanded to the tag and its descendants.</param>
    /// <param name="userCurrency">The user's currency.</param>
    /// <param name="lastCompleteMonth">The latest month-end the series may end at.</param>
    public static InstrumentPerformanceSeries Build(LogicalAccount account, IReadOnlyList<MonthlyBalance> balances, IReadOnlyList<AccountTransactionRow> transactions, IReadOnlyDictionary<TagPurpose, IReadOnlySet<int>> tagIds, string userCurrency, DateOnly lastCompleteMonth)
    {
        var isSuper = account.AccountType == AccountType.Superannuation;
        var closedMonth = account.ClosedDate?.ToEndOfMonth();

        InstrumentPerformanceSeries valueOnly = new(account.Id, account.Name, isSuper ? InvestmentClass.Super : InvestmentClass.Cash, account.Currency, closedMonth is null ? account.Balance : 0, closedMonth is null && account.Balance != 0, null, null, [], []);

        if (account.Currency != userCurrency) return valueOnly with { Notes = [InstrumentPerformanceSeries.ForeignCurrencyNote(account.Currency)] };

        var interestTags = TagsFor(tagIds, TagPurpose.Interest);
        var contributionTags = TagsFor(tagIds, TagPurpose.EmployerContribution, TagPurpose.PersonalContribution);
        var superFlowTags = TagsFor(tagIds, TagPurpose.EmployerContribution, TagPurpose.PersonalContribution, TagPurpose.ContributionsTax, TagPurpose.Insurance);

        if (!isSuper && interestTags.Count == 0) return valueOnly with { Notes = [NoInterestTagNote] };
        if (isSuper && contributionTags.Count == 0 && !transactions.Any(t => t.HasImportDetails)) return valueOnly with { Notes = [HandKeptNote] };

        var rows = transactions
            .Where(t => closedMonth is null || t.Date <= closedMonth)
            .OrderBy(t => t.Date)
            .Select(t => (t.Date, t.Amount, Flow: isSuper ? SuperFlow(t, superFlowTags) : SavingsFlow(t, interestTags), Untagged: t.Splits.Where(s => s.TagIds.Count == 0).Sum(s => Math.Abs(s.Amount))))
            .ToList();

        var returnDates = rows.Where(r => r.Flow != r.Amount).Select(r => r.Date).ToList();

        if (isSuper && returnDates.Count == 0) return valueOnly with { Notes = [HandKeptNote] };

        var monthlyBalances = balances.OrderBy(b => b.PeriodEnd).ToList();

        decimal BalanceAt(DateOnly month) => monthlyBalances.LastOrDefault(b => b.PeriodEnd <= month)?.Balance ?? 0;

        var remaining = closedMonth is null ? 0 : BalanceAt(closedMonth.Value);

        var end = rows.Count == 0 ? null
            : remaining != 0 ? closedMonth
            : isSuper && closedMonth is null ? LastFinancialYearEnd(returnDates[^1], lastCompleteMonth)
            : rows[^1].Date.ToEndOfMonth();

        if (end > lastCompleteMonth) end = lastCompleteMonth;

        if (end is null || monthlyBalances.Count == 0 || end < monthlyBalances[0].PeriodEnd)
        {
            return valueOnly with { Notes = [isSuper ? NoFinancialYearNote : InstrumentPerformanceSeries.NoCompleteMonthNote] };
        }

        List<CashFlow> flows = [.. rows.Where(r => r.Flow != 0).Select(r => new CashFlow(r.Date, r.Flow))];

        if (account.ClosedDate is DateOnly closedDate && remaining != 0) flows.Add(new(closedDate, -remaining));

        // Must run past End: super emptied but left open ends on a 30 June, but still counts in its class until it was emptied.
        var valuations = InstrumentPerformanceSeries.MonthEnds(monthlyBalances[0].PeriodEnd, lastCompleteMonth).ToDictionary(m => m, m => m >= closedMonth ? 0 : BalanceAt(m));

        List<string> notes = [];

        if (isSuper)
        {
            if (TagsFor(tagIds, TagPurpose.ContributionsTax).Count == 0 || TagsFor(tagIds, TagPurpose.Insurance).Count == 0) notes.Add(NoDeductionTagsNote);
            if (rows.Any(r => r.Flow != r.Amount && IsLarge(r.Untagged, BalanceAt(r.Date.AddDays(-r.Date.Day))))) notes.Add(LargeTransactionNote);
        }

        return valueOnly with
        {
            Series = new(valuations, flows),
            End = end,
            Income = isSuper ? [] : [.. rows.Where(r => r.Amount > 0 && r.Flow != r.Amount).Select(r => new IncomeItem(r.Date, r.Amount - r.Flow, false))],
            Notes = notes,
        };
    }

    private static decimal SavingsFlow(AccountTransactionRow transaction, HashSet<int> interestTags) =>
        IsAdjustment(transaction) ? transaction.Amount : transaction.Amount - TaggedAmount(transaction, interestTags);

    private static decimal SuperFlow(AccountTransactionRow transaction, HashSet<int> flowTags) =>
        IsAdjustment(transaction) || transaction.SubType == TransactionSubType.Transfer || transaction.HasImportDetails ? transaction.Amount : TaggedAmount(transaction, flowTags);

    private static bool IsLarge(decimal amount, decimal previousBalance) => previousBalance > 0 && amount > previousBalance * LargeTransactionShare;

    private static bool IsAdjustment(AccountTransactionRow transaction) => transaction.SubType is TransactionSubType.OpeningBalance or TransactionSubType.BalanceAdjustment;

    private static HashSet<int> TagsFor(IReadOnlyDictionary<TagPurpose, IReadOnlySet<int>> tagIds, params TagPurpose[] purposes) =>
        [.. purposes.SelectMany(p => tagIds.TryGetValue(p, out var tags) ? tags : Enumerable.Empty<int>())];

    private static decimal TaggedAmount(AccountTransactionRow transaction, HashSet<int> tags) =>
        Math.Sign(transaction.Amount) * transaction.Splits.Where(s => s.TagIds.Any(tags.Contains)).Sum(s => Math.Abs(s.Amount));

    /// <summary>
    /// The last 30 June on or before both <paramref name="date"/> and <paramref name="lastCompleteMonth"/>.
    /// </summary>
    private static DateOnly LastFinancialYearEnd(DateOnly date, DateOnly lastCompleteMonth)
    {
        var latest = date < lastCompleteMonth ? date : lastCompleteMonth;

        DateOnly yearEnd = new(latest.Year, 6, 30);

        return yearEnd <= latest ? yearEnd : yearEnd.AddYears(-1);
    }
}
