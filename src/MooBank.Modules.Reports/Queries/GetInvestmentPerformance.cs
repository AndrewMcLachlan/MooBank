using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Instrument.Specifications;
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Domain.Entities.Reports;
using Asm.MooBank.Domain.Entities.StockHolding;
using Asm.MooBank.Domain.Entities.TagRelationships;
using Asm.MooBank.Models;
using Asm.MooBank.Modules.Reports.Models;
using Asm.MooBank.Modules.Reports.Services;
using Asm.MooBank.Services;
using Microsoft.AspNetCore.Http;
using Transaction = Asm.MooBank.Domain.Entities.Transactions.Transaction;

namespace Asm.MooBank.Modules.Reports.Queries;

/// <summary>
/// Compares the returns on every savings account, share holding and superannuation account the user can access, including closed ones.
/// </summary>
/// <param name="Period">The period to report on.</param>
/// <param name="Basis">Whether returns are after inflation.</param>
/// <param name="FinancialYear">The year the financial year ends in. Required when <paramref name="Period"/> is <see cref="PerformancePeriod.FinancialYear"/>.</param>
public record GetInvestmentPerformance(PerformancePeriod Period = PerformancePeriod.FiveYears, PerformanceBasis Basis = PerformanceBasis.Real, int? FinancialYear = null) : IQuery<InvestmentPerformanceReport>;

internal class GetInvestmentPerformanceHandler(
    IQueryable<LogicalAccount> accounts,
    IQueryable<StockHolding> stockHoldings,
    IQueryable<Transaction> transactions,
    IQueryable<TagRelationship> tagRelationships,
    IQueryable<StockPriceHistory> stockPrices,
    IReportReader reportReader,
    IReferenceDataRepository referenceDataRepository,
    ICurrencyConverter currencyConverter,
    User user) : IQueryHandler<GetInvestmentPerformance, InvestmentPerformanceReport>
{
    private static readonly AccountType[] _accountTypes = [AccountType.Savings, AccountType.Superannuation];

    public async ValueTask<InvestmentPerformanceReport> Handle(GetInvestmentPerformance request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Period) || !Enum.IsDefined(request.Basis)) throw new BadHttpRequestException("The period or basis is not valid.");

        if (request.Period == PerformancePeriod.FinancialYear && request.FinancialYear is not (> 1 and <= 9999))
        {
            throw new BadHttpRequestException("A valid financial year is required when the period is a financial year.");
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var lastCompleteMonth = today.AddDays(-today.Day);

        InstrumentPerformanceSeries[] all = [.. await GetAccounts(lastCompleteMonth, cancellationToken), .. await GetShares(lastCompleteMonth, cancellationToken)];
        var instruments = all.Where(i => i.IsMeasured || i.CurrentValue != 0).ToList();

        Dictionary<Guid, decimal?> convertedValues = [];

        foreach (var instrument in instruments.Where(i => !i.IsMeasured))
        {
            convertedValues[instrument.Id] = await currencyConverter.Convert(instrument.CurrentValue, instrument.Currency, cancellationToken);
        }

        var index = request.Basis == PerformanceBasis.Nominal ? InflationIndex.None : InflationIndex.From(await referenceDataRepository.GetCpiChanges(cancellationToken));

        return new InvestmentPerformanceBuilder(request.Period, request.FinancialYear, index).Build(instruments, convertedValues);
    }

    private async Task<IEnumerable<InstrumentPerformanceSeries>> GetAccounts(DateOnly lastCompleteMonth, CancellationToken cancellationToken)
    {
        var accessible = await accounts
            .Specify(new AccessibleSpecification<LogicalAccount>(user.Id, user.FamilyId))
            .Where(a => _accountTypes.Contains(a.AccountType))
            .Include(a => a.TagPurposes)
            .ToListAsync(cancellationToken);

        var accountIds = accessible.Select(a => a.Id).ToList();

        // Must go back to the start of history, or money already in an account counts as part of its return.
        var balances = await reportReader.GetMonthlyBalancesForAccounts(accountIds, DateOnly.MinValue, lastCompleteMonth, cancellationToken);
        var rows = (await transactions.SelectRows(accountIds).ToListAsync(cancellationToken)).ToLookup(t => t.AccountId, t => t.Row);
        var descendants = await GetDescendants(accessible.SelectMany(a => a.TagPurposes).Select(p => p.TagId).Distinct().ToList(), cancellationToken);

        return accessible.Select(a => AccountSeriesBuilder.Build(
            a,
            [.. balances.GetValueOrDefault(a.Id) ?? []],
            [.. rows[a.Id]],
            a.TagPurposes.ToDictionary(p => p.Purpose, p => (IReadOnlySet<int>)descendants[p.TagId].Append(p.TagId).ToHashSet()),
            user.Currency,
            lastCompleteMonth));
    }

    private async Task<ILookup<int, int>> GetDescendants(List<int> tagIds, CancellationToken cancellationToken)
    {
        var relationships = await tagRelationships.Where(r => tagIds.Contains(r.ParentId)).Select(r => new { r.ParentId, r.Id }).ToListAsync(cancellationToken);

        return relationships.ToLookup(r => r.ParentId, r => r.Id);
    }

    private async Task<IEnumerable<InstrumentPerformanceSeries>> GetShares(DateOnly lastCompleteMonth, CancellationToken cancellationToken)
    {
        var holdings = await stockHoldings
            .Specify(new AccessibleSpecification<StockHolding>(user.Id, user.FamilyId))
            .Specify(new IncludeTransactionsSpecification())
            .ToListAsync(cancellationToken);

        var symbols = holdings.Select(h => h.Symbol.Symbol.Trim()).Distinct().ToList();

        var prices = (await stockPrices.Where(p => symbols.Contains(p.Symbol)).ToListAsync(cancellationToken)).ToLookup(p => (p.Symbol.Trim(), p.Exchange?.Trim()));

        return holdings.Select(h => ShareSeriesBuilder.Build(h, [.. prices[(h.Symbol.Symbol.Trim(), h.Symbol.Exchange?.Trim())]], user.Currency, lastCompleteMonth));
    }
}

internal sealed record AccountRow(Guid AccountId, AccountTransactionRow Row);

internal static class InvestmentPerformanceQueries
{
    /// <summary>
    /// Every transaction in the accounts, with the tags on each split. A deleted tag still says what its transactions were for.
    /// </summary>
    public static IQueryable<AccountRow> SelectRows(this IQueryable<Transaction> transactions, List<Guid> accountIds) =>
        transactions
            .IgnoreQueryFilters(["SoftDelete"])
            .Where(t => accountIds.Contains(t.AccountId))
            .Select(t => new AccountRow(t.AccountId, new AccountTransactionRow(DateOnly.FromDateTime(t.TransactionTime), t.Amount, t.TransactionSubType, t.Splits.Select(s => new SplitRow(s.Amount, s.Tags.Select(g => g.Id).ToList())).ToList(), t.Extra != null)));
}
