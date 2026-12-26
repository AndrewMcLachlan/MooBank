# Investment Performance Report Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Performance page comparing the real, after-inflation returns of cash savings, shares and super on the same footing.

**Architecture:** Every instrument is reduced to month-end valuations plus dated external flows. A pure calculator turns that into time-weighted and money-weighted returns, deflated by a CPI index. A query handler builds the series, aggregates them per class, and serves one payload to a new React page. Supporting work records dividends on shares and backfills share prices.

**Tech Stack:** .NET / EF Core / Postie CQRS / SQL database project; React, TanStack Router and Query, Chart.js, moo-ds; xUnit v3, Moq, Vitest.

**Spec:** `.agents/plans/2026-12-26-investment-performance-design.md`
**Mockup:** `.superpowers/brainstorm/1404-1798262198/content/investment-performance.html`

## Global Constraints

- Branch `feature/investment-performance` from `origin/main`, in the existing checkout. No worktree.
- Git: never force push, never shallow-fetch (`--depth`, `--shallow-since`, `--single-branch`), never `stash`, `reset`, `restore`, `clean` or `checkout -- <path>`. Stage by explicit path. Changes you didn't make belong to Andrew; leave them alone and report them.
- Local commits only, one per task. Don't push.
- en-AU spelling in copy and comments. No build warnings. Don't use `.WithOpenApi()`.
- Frontend follows `src/MooBank.Web.App/CLAUDE.md`: no utility CSS classes, never hand-edit `api/` or `routeTree.gen.ts`, dates via `utils/dateFns.ts`, amounts via `Amount` or `utils/currency.ts`.
- Don't drive a browser.
- Money is `decimal`. Rates are `double` fractions (`0.05` = 5%). Money in is positive, money out negative.
- Contributions, deposits and purchases never count as return. A figure that can't be computed honestly is `null` with a note, never a guess.
- Unit tests carry `[Trait("Category", "Unit")]`.
- Build: `dotnet build MooBank.slnx`. Test one project: `dotnet test --project tests/<Project>`.

## Review Focus

Each line has a test in the task named.

1. A closed account whose balance was never brought to zero: the residue counts as withdrawn, not as a 100% loss (Task 6).
2. Shares sold, whichever sign the quantity was stored with: the holding goes down (Task 1).
3. Super with contributions imported after 30 June but no earnings yet: figures end at 30 June (Task 6).
4. A dormant open account with a zero balance: it doesn't hold its class back to an old date (Task 7).
5. Shares bought before the first known price: measurement starts at the first price, with no phantom gain (Task 6).

---

### Task 1: Dividend kinds on stock transactions

**Files:**
- Create: `src/MooBank.Primitives/StockTransactionKind.cs`
- Create: `src/MooBank.Modules.Stocks/Commands/Transactions/UpdateKind.cs`, `Validators.cs`
- Modify: `src/MooBank.Domain/Entities/Transactions/StockTransaction.cs`, `src/MooBank.Infrastructure/EntityConfigurations/StockTransaction.cs`
- Modify in `src/MooBank.Database/dbo/`: `Tables/StockTransaction.sql`, `Functions/StockQuantity.sql`, `Functions/StockGainLoss.sql`
- Modify in `src/MooBank.Modules.Stocks/`: `Commands/Transactions/Create.cs`, `Models/StockTransaction.cs`, `Endpoints/StockTransactionsEndpoints.cs`, `Queries/GetStockValueReport.cs`, `Queries/GetCpiAdjustedCapitalGain.cs`
- Test in `tests/MooBank.Modules.Stocks.Tests/`: `Commands/Transactions/CreateTests.cs`, new `UpdateKindTests.cs` and `ValidatorTests.cs` beside it, `Queries/GetStockValueReportTests.cs`, `Queries/GetCpiAdjustedCapitalGainTests.cs`

**Interfaces produced:**

```csharp
public enum StockTransactionKind : byte { Trade = 0, DividendReinvestment = 1, Dividend = 2 }

// StockTransaction entity
public StockTransactionKind Kind { get; set; }
[Precision(12, 4)] public decimal? Amount { get; set; }   // total cash paid; only set for Dividend
[NotMapped] public int SignedQuantity { get; }            // Debit => -|Quantity|, otherwise |Quantity|

// Commands
Create(Guid InstrumentId, int Quantity, decimal Price, decimal Fees, string Description, DateTime Date,
       StockTransactionKind Kind = StockTransactionKind.Trade, decimal? Amount = null)
UpdateKind(Guid InstrumentId, Guid TransactionId, StockTransactionKind Kind) : ICommand<StockTransaction>
```

`PATCH /stocks/{instrumentId}/transactions/{transactionId}/kind`, named "Update Stock Transaction Kind". The `StockTransaction` model gains `Kind` and `Amount`.

- [ ] **Step 1: Write the failing tests**
  - `SignedQuantity`: (Credit, 5) → 5; (Debit, 3) → -3; (Debit, -3) → -3.
  - `Create` with `Kind: Dividend, Quantity: 0, Price: 0, Amount: 120m` → saved as `Credit`, quantity 0, amount 120. The existing zero-quantity `Trade` test must still give `Debit`.
  - `Create` with `Kind: DividendReinvestment, Quantity: 4` → `Credit`.
  - Validator: `Dividend` needs `Amount > 0`, `Quantity == 0`, `Price == 0` and `Fees == 0`. `DividendReinvestment` needs `Quantity > 0`, `Price > 0` and no `Amount`. `Trade` rejects an `Amount`. Undefined kinds are rejected.
  - `UpdateKind`: `Trade` credit → `DividendReinvestment` and back both save. A `Debit`, a `Dividend` row, or a target of `Dividend` throws `InvalidOperationException`. An unknown transaction throws `NotFoundException`.
  - `GetStockValueReport`: buy 10, then sell 3 stored as `Debit, 3` and again as `Debit, -3` → value is 7 × price both ways.
  - `GetCpiAdjustedCapitalGain`: a sale stored as `Debit, -3` gives the same result as `Debit, 3`.
- [ ] **Step 2: Run them.** `dotnet test --project tests/MooBank.Modules.Stocks.Tests`. Expected: compile failure on the new members.
- [ ] **Step 3: Implement.**
  - Table: `Kind TINYINT NOT NULL CONSTRAINT DF_StockTransaction_Kind DEFAULT 0` and `Amount DECIMAL(12, 4) NULL`.
  - `StockQuantity` and `StockGainLoss`: wrap `Quantity` in `ABS()` in both the buy and sell branches.
  - Both queries use `SignedQuantity` in memory, after the rows have loaded.
  - Check how `IStockHoldingRepository.Get` loads transactions before writing `UpdateKind`; load them explicitly if it doesn't.
  - Match an existing PATCH command for binding, and apply the same authorisation `Create` relies on.
- [ ] **Step 4: Run the tests and `dotnet build MooBank.slnx`.** Expected: all pass, no warnings.
- [ ] **Step 5: Commit** `feat(stocks): record dividends and fix the sign of sales`.

### Task 2: Dividend entry in the UI

**Files** (under `src/MooBank.Web.App/src/`):
- Modify: `models/stocks.ts`, `routes/shares/$id/transactions/add.tsx`
- Modify in `routes/shares/$id/transactions/-components/`: `StockTransactionRow.tsx`, `StockTransactionTableHead.tsx`, `StockTransactionList.tsx`
- Create: `routes/shares/-hooks/useUpdateStockTransactionKind.ts`
- Test: `routes/shares/$id/transactions/-components/StockTransactionRow.test.tsx`
- Generated: `api/*` and the OpenAPI spec

**Interfaces consumed:** Task 1's endpoint and model.

- [ ] **Step 1: Build the backend, then run `npm run generate`.** Keep any `info.version` bump in the spec.
- [ ] **Step 2: Write the failing row tests.**
  - A `Dividend` row shows its `amount` as a positive total, with "-" for quantity and price.
  - A `Trade` purchase shows a select containing "Purchase" and "Reinvested dividend"; choosing the second calls the mutation with `DividendReinvestment`.
  - A sale shows the text "Sale" and no select.
  - A `DividendReinvestment` total has no minus sign, since no money left the bank.
- [ ] **Step 3: Implement.**
  - Add a "Type" column and correct every `colSpan` that depends on the column count.
  - The add form gets a Type select: "Purchase or sale", "Reinvested dividend", "Cash dividend". A cash dividend shows only Amount, Date and Description, and submits quantity, price and fees as 0. Other types hide Amount and don't submit it.
  - The hook follows the canonical mutation idiom with `toast.promise`, invalidating `[{ _id: "getStockTransactions" }]`.
- [ ] **Step 4: Run** `npm test -- --run`, `npm run lint` and `npm run build`. Expected: pass, no new lint errors.
- [ ] **Step 5: Commit** `feat(web): enter dividends on share holdings`.

### Task 3: Raw closing prices and backfill

**Files:**
- Modify: `src/MooBank/Integrations/IStockPriceClient.cs`, `src/MooBank.Eodhd/StockPriceClient.cs`
- Modify: `src/MooBank/Services/StockPriceService.cs`, `src/MooBank.Api/Jobs/StockPrices.cs`
- Modify: `src/MooBank.Database/dbo/Tables/StockPriceHistory.sql`
- Test: `tests/MooBank.Core.Tests/Services/StockPriceServiceTests.cs`

**Interfaces produced:**

```csharp
public record HistoricalPrice(DateOnly Date, decimal Close);
Task<IReadOnlyList<HistoricalPrice>> IStockPriceClient.GetPricesAsync(StockSymbol symbol, DateOnly from, DateOnly to, CancellationToken ct = default);
Task IStockPriceService.Backfill(CancellationToken ct = default);
```

- [ ] **Step 1: Write the failing `Backfill` tests.**
  - First transaction 15 Jan 2024, earliest history 10 Apr 2024 → one client call, from 2024-01-01 to 2024-04-09. Of the prices returned, only the last date in each month is stored.
  - History already starts in or before the month of the first transaction → no client call.
  - No history at all → the range ends yesterday.
  - Two holdings of the same symbol → one call, from the earlier first transaction.
  - An empty result for one symbol → nothing stored for it, and the next symbol is still processed.
  - A holding with no transactions → no call.
- [ ] **Step 2: Run** `dotnet test --project tests/MooBank.Core.Tests`. Expected: compile failure.
- [ ] **Step 3: Implement.**
  - `GetPricesAsync` returns `Close`, and an empty list on failure, logged as `GetPriceAsync` does. Never log the URL, which holds the API key.
  - `GetPriceAsync` also returns `Close` instead of `AdjustedClose`.
  - The daily job calls `Update`, then `Backfill`. Unlisted symbols cost one extra call a day, which is accepted.
  - Include sold and closed holdings: check what `stockHoldingRepository.Get` filters, and query more widely if needed.
  - Widen the table's `Symbol` from `CHAR(3)` to `VARCHAR(5)`. Holdings allow five characters, and one longer ticker would fail the whole save.
  - Trim symbols before comparing them in memory.
- [ ] **Step 4: Run the tests and build.** Expected: pass.
- [ ] **Step 5: Commit** `feat(stocks): backfill month-end prices from raw closes`.

### Task 4: Contributions tax and insurance tag purposes

**Files:**
- Modify: `src/MooBank.Primitives/TagPurpose.cs`, `src/MooBank.Models/AccountTagPurposes.cs`
- Modify: `src/MooBank.Web.App/src/routes/accounts/$id/manage/-components/ReportTagSettings.tsx`
- Test: `tests/MooBank.Core.Tests/Models/AccountTagPurposesTests.cs` (create if absent)

**Interfaces produced:** `TagPurpose.ContributionsTax = 5`, `TagPurpose.Insurance = 6`.

- [ ] **Step 1: Write the failing test.** `AccountTagPurposes.For(AccountType.Superannuation)` equals `[EmployerContribution, PersonalContribution, ContributionsTax, Insurance]`; `Savings` is still `[Interest]`.
- [ ] **Step 2: Run it, implement, and run it again.** Confirm nothing in the accounts commands or the database restricts purposes to 1-4.
- [ ] **Step 3: Regenerate the API types and add the UI copy.**
  - Labels: "Contributions tax tag", "Insurance premium tag".
  - Descriptions: "Tag that identifies tax taken from contributions. Used by the Performance report." and "Tag that identifies insurance premiums. Used by the Performance report."
- [ ] **Step 4: Run** `npm run build` and `dotnet build MooBank.slnx`. Expected: pass.
- [ ] **Step 5: Commit** `feat(accounts): add contributions tax and insurance tag purposes`.

### Task 5: CPI index and performance calculator

**Files:**
- Create in `src/MooBank.Modules.Reports/Services/`: `CashFlow.cs`, `PerformanceSeries.cs`, `InflationIndex.cs`, `PerformanceCalculator.cs`
- Test in `tests/MooBank.Modules.Reports.Tests/Services/`: `InflationIndexTests.cs`, `PerformanceCalculatorTests.cs`

**Interfaces produced** (all `internal`, with no EF or clock access):

```csharp
readonly record struct CashFlow(DateOnly Date, decimal Amount);

sealed record PerformanceSeries(IReadOnlyDictionary<DateOnly, decimal> Valuations, IReadOnlyList<CashFlow> Flows)
{
    DateOnly? FirstValuation { get; }                 // earliest key
    decimal ValueAt(DateOnly monthEnd);               // 0 when absent
    static PerformanceSeries Combine(IEnumerable<PerformanceSeries> series);
}

sealed class InflationIndex
{
    static InflationIndex From(IEnumerable<CpiChange> changes);
    static InflationIndex None { get; }               // nominal: factor always 1, covers everything
    Quarter? LatestQuarter { get; }
    bool Covers(DateOnly date);                       // on or after the day before the first quarter starts
    double Factor(DateOnly from, DateOnly to);
}

sealed record GrowthPoint(DateOnly Month, double Value);

sealed record PerformanceResult(DateOnly Start, DateOnly End, decimal Value, decimal? NetPutIn, decimal? Gain,
    double? TimeWeighted, double? MoneyWeighted, bool IsAnnualised, IReadOnlyList<GrowthPoint> Growth);

static class PerformanceCalculator
{
    // start and end are month-ends. start is the opening valuation date; flows count when start < date <= end.
    static PerformanceResult Calculate(PerformanceSeries series, DateOnly start, DateOnly end, InflationIndex index);
}
```

- [ ] **Step 1: Write the failing index tests**, using one CPI row, 2025-Q1 = 3%.
  - `Factor(2024-12-31, 2025-03-31)` = 1.03. Each month within the quarter is 1.03^(1/3).
  - `Factor(2025-03-31, 2025-06-30)` = 1.03: the latest rate carries forward.
  - `Factor(a, b) * Factor(b, a)` = 1.
  - `Covers(2024-12-31)` is true and `Covers(2024-12-30)` is false.
  - An empty table covers nothing.
- [ ] **Step 2: Write the failing calculator tests**, nominal unless stated.

| Case | Input | Expected |
|---|---|---|
| No flows | 1000 at 31 May 2025, 1010 at 30 Jun 2025 | TWR 0.01, MWR 0.01, not annualised |
| Mid-month deposit | 1000 → 1515, +500 on 15 Jun | TWR 15/1250 = 0.012; net put in 1500; gain 15 |
| Reinvested dividend | 1000 → 1050, no flow | TWR 0.05 |
| Cash dividend | 1000 → 1000, -50 on 30 Jun | TWR 0.05 |
| Matches inflation (index above) | 1000 at 31 Dec 2024, growing with the index to 1030 at 31 Mar 2025 | real TWR 0, net put in 1030, gain 0, MWR 0 |
| Two years | 1000 at 30 Jun 2023 → 1210 at 30 Jun 2025 | TWR and MWR 0.0999 (4 dp), annualised |
| Opened mid-month | 0 at 31 May, +1000 on 15 Jun, 1000 at 30 Jun, 1010 at 31 Jul | TWR 0.01 |
| Emptied | 1000 at 31 May, -1000 on 1 Jun, 0 at 30 Jun, 0 at 31 Jul | TWR 0 and finite |
| Super tax | 1000 → 1085, +100 and -15 on 30 Jun | TWR 0, gain 0 |
| Real, starts before CPI data | any | net put in, gain, TWR and MWR null; value set; growth empty |
| Nothing ever invested | no valuations or flows | TWR and MWR null, value 0 |

  Also test that `Combine` sums valuations by date, treating missing dates as 0, and concatenates flows.

- [ ] **Step 3: Run** `dotnet test --project tests/MooBank.Modules.Reports.Tests`. Expected: compile failure.
- [ ] **Step 4: Implement**, following the spec's formulas.
  - Index: within a month, interpolate geometrically by day, `(1 + π)^(day / daysInMonth)`. A quarter missing from the middle uses the previous quarter's rate.
  - Monthly return `(Vend - Vstart - ΣF) / (Vstart + Σ w·F)`, with `w = (daysInMonth - day) / daysInMonth`. A denominator ≤ 0 gives 0 for that month.
  - Real month: `(1 + r) / Factor(monthStart, monthEnd) - 1`. Growth starts at 1.0 on `start`.
  - Net put in: the opening value and each flow, multiplied by `Factor(date, end)`.
  - MWR: scan rates from -0.9999 to 10 for a sign change, then bisect to 1e-9. No sign change gives null. Bisection alone replaces the spec's Newton with fallback; the answer is the same.
  - Annualised when `end >= start.AddYears(1)`. Otherwise TWR is cumulative and MWR is converted to the period, `(1 + r)^(days / 365) - 1`.
- [ ] **Step 5: Run the tests.** Expected: pass.
- [ ] **Step 6: Commit** `feat(reports): add performance calculator and CPI index`.

### Task 6: Turn instruments into series

**Files:**
- Create in `src/MooBank.Modules.Reports/Services/`: `InstrumentPerformanceSeries.cs`, `AccountSeriesBuilder.cs`, `ShareSeriesBuilder.cs`
- Create: `src/MooBank.Modules.Reports/Models/InvestmentClass.cs`
- Test in `tests/MooBank.Modules.Reports.Tests/Services/`: `AccountSeriesBuilderTests.cs`, `ShareSeriesBuilderTests.cs`

**Interfaces consumed:** Task 1's `Kind`, `Amount` and `SignedQuantity`; Task 4's purposes; Task 5's `PerformanceSeries` and `CashFlow`.

**Interfaces produced:**

```csharp
public enum InvestmentClass { Cash, Shares, Super }

sealed record IncomeItem(DateOnly Date, decimal Amount, bool Reinvested);

sealed record InstrumentPerformanceSeries(Guid Id, string Name, InvestmentClass Class, string Currency,
    decimal CurrentValue, bool IsOpen, PerformanceSeries? Series, DateOnly? End,
    IReadOnlyList<IncomeItem> Income, IReadOnlyList<string> Notes)
{ bool IsMeasured => Series is not null; }

sealed record AccountTransactionRow(DateOnly Date, decimal Amount, TransactionSubType? SubType, IReadOnlyList<SplitRow> Splits);
sealed record SplitRow(decimal Amount, IReadOnlyCollection<int> TagIds);

static class AccountSeriesBuilder
{
    // tagIds: each configured purpose, expanded to the tag and its descendants
    static InstrumentPerformanceSeries Build(LogicalAccount account, IReadOnlyList<MonthlyBalance> balances,
        IReadOnlyList<AccountTransactionRow> transactions,
        IReadOnlyDictionary<TagPurpose, IReadOnlySet<int>> tagIds, string userCurrency, DateOnly lastCompleteMonth);
}

static class ShareSeriesBuilder
{
    static InstrumentPerformanceSeries Build(StockHolding holding, IReadOnlyList<StockPriceHistory> prices,
        string userCurrency, DateOnly lastCompleteMonth);
}
```

- [ ] **Step 1: Write the failing account tests.**
  - Savings: an interest credit isn't a flow and is an income item; deposits and withdrawals are flows. A credit split 100 interest / 50 untagged gives a flow of 50 and income of 100.
  - `OpeningBalance` and `BalanceAdjustment` are flows for savings and super, even when tagged as interest.
  - Super: contributions are positive flows; contributions tax and insurance debits are negative flows; other credits and debits aren't flows.
  - Super with earnings on 30 Jun 2026 and contributions to Nov 2026 ends at 2026-06-30. So does one that also has fee debits to Nov 2026.
  - Savings end at the month-end of the last transaction, capped at `lastCompleteMonth`.
  - Closed on 10 Mar 2025 with 25 left → a flow of -25 on 10 Mar, valuations of 0 from 31 Mar, `End` = 2025-03-31, `IsOpen` false.
  - An open account with a zero balance → `IsOpen` false.
  - Super with no contributions tax or insurance tag → measured, with the note "Contributions tax and insurance count against the return until their tags are set."
  - Value-only cases and their notes, checked in this order:

| Condition | Note |
|---|---|
| Currency differs from the user's | "Held in GBP. Returns aren't calculated for foreign currencies." |
| Savings, no interest tag | "Set an interest tag on this account to measure its return." |
| Super, no contribution tag, or no transactions other than contributions and adjustments | "Balance is updated by hand, so contributions can't be separated from earnings." |

- [ ] **Step 2: Write the failing share tests.**
  - Buy 10 at 50 with 9.95 fees → flow 509.95. Sell 4 at 60 with 9.95 fees → flow -230.05.
  - `DividendReinvestment` raises the quantity with no flow, and gives reinvested income of quantity × price. `Dividend` of 120 → flow -120 and income of 120.
  - The month-end valuation uses the last price on or before the month-end.
  - Bought in Jan 2020, first price in Mar 2022 → first valuation 2022-03-31, earlier flows replaced by one flow equal to that valuation on 2022-03-31, note "Measured from Mar 2022, when price history starts."
  - No prices → value only, note "No price history is available for this holding."
  - Fully sold → `IsOpen` false, `End` is the month-end of the last sale. Open → `End` is the month-end of the latest price, capped at `lastCompleteMonth`.
  - A month-on-month price change over 40% → note "Price moved more than 40% in a month. Check for an unrecorded share split."
- [ ] **Step 3: Run the tests, implement both builders, and run them again.** The sign of a split follows the sign of the transaction's `Amount`. `ExcludeFromReporting` is ignored, because the balance includes those transactions. Super's end is the last 30 June on or before the last transaction that isn't a flow. Expected: pass.
- [ ] **Step 4: Commit** `feat(reports): classify investment flows`.

### Task 7: Report query and endpoint

**Files:**
- Create: `src/MooBank.Domain/Entities/Instrument/Specifications/AccessibleSpecification.cs`
- Create in `src/MooBank.Modules.Reports/`: `Queries/GetInvestmentPerformance.cs`, `Models/InvestmentPerformanceReport.cs`, `Endpoints/UserReports.cs`
- Modify: `src/MooBank.Modules.Reports/Module.cs`
- Test: `tests/MooBank.Modules.Reports.Tests/Queries/GetInvestmentPerformanceTests.cs`, `tests/MooBank.Api.Tests/Authorization/ReportsAuthorizationTests.cs`, and a specification test beside the existing instrument specification tests

**Interfaces consumed:** Tasks 5 and 6.

**Interfaces produced:** `GET /reports/investment-performance?period=&basis=&financialYear=`, named "Investment Performance Report".

```csharp
public enum PerformancePeriod { OneYear, ThreeYears, FiveYears, SinceFirst, FinancialYear }
public enum PerformanceBasis { Real, Nominal }

public record GetInvestmentPerformance : IQuery<InvestmentPerformanceReport>
{
    public PerformancePeriod Period { get; init; } = PerformancePeriod.FiveYears;
    public PerformanceBasis Basis { get; init; } = PerformanceBasis.Real;
    public int? FinancialYear { get; init; }          // required when Period is FinancialYear
}

public record InvestmentPerformanceReport
{
    public string? CpiTo { get; init; }                                   // "2026-Q3"
    public required IReadOnlyList<int> AvailableFinancialYears { get; init; }
    public required PerformanceSummary Total { get; init; }               // Class is null
    public required IReadOnlyList<PerformanceSummary> Classes { get; init; }
    public required IReadOnlyList<GrowthSeries> Growth { get; init; }     // Class, Points (Month, Value)
    public required IReadOnlyList<FinancialYearReturn> FinancialYears { get; init; }  // Year, Class, Return
    public required IReadOnlyList<InstrumentPerformance> Instruments { get; init; }
}
// PerformanceSummary: Class?, Start?, End?, Value, NotMeasured, NetPutIn?, Gain?, TimeWeighted?, MoneyWeighted?,
//                     IsAnnualised, Interest, Dividends, DividendsReinvested
// InstrumentPerformance: the same figures without NotMeasured, plus Id, Name, Class, Currency, IsMeasured, Notes
```

- [ ] **Step 1: Write the failing handler tests**, mocking `IReportReader` and using async queryables for the rest.
  - No instruments → an empty report with a zero total, not an exception.
  - Cash to Nov 2026 and super to Jun 2026 → each class keeps its own end; the total ends on 2026-06-30.
  - `OneYear` for a class ending 2026-06-30 starts on 2025-06-30.
  - `SinceFirst` starts on the month-end before the first valuation.
  - An instrument first valued inside the period uses its own start and has the note "Since Mar 2022". One that ended before the period is left out of the table.
  - A closed account is included and doesn't hold its class back. Nor does a dormant open account with a zero balance.
  - Value-only instruments appear in the table and in `NotMeasured`, and in no other summary figure. GBP is converted with `ICurrencyConverter`; if there is no rate, the amount is left out and the instrument notes "No exchange rate available."
  - `FinancialYears` ignores the selected period, follows the basis, and omits years a class only partly covers.
  - `FinancialYear` without a year → validation failure. A year a class doesn't reach → null returns for that class.
  - An interest tag's child tag counts as interest.
  - `AccessibleSpecification` includes closed instruments, the user's own and family-shared ones, and excludes another family's.
- [ ] **Step 2: Write the failing API tests:** unauthenticated → 401; authenticated → 200.
- [ ] **Step 3: Implement.**
  - `AccessibleSpecification<T>(Guid userId, Guid? familyId)` is `OpenAccessibleSpecification` without the `ClosedDate` clause.
  - Accounts: types `Savings` and `Superannuation`, with `TagPurposes`. Balances come from one `GetMonthlyBalancesForAccounts` call. Transactions are projected in the query to `AccountTransactionRow`, not loaded as entities.
  - Expand tags through `IQueryable<TagRelationship>` (`Id` is the child, `ParentId` the ancestor), as `GetByTagReport` does.
  - Class end: the earliest `End` among measured instruments with `IsOpen`; if none are open, the latest `End`. Total end: the earliest class end. Classes with nothing measured are ignored.
  - Calculate each class and the total with `PerformanceSeries.Combine`, never by averaging instrument returns.
  - Income counts items after the start and up to the end of the figure it belongs to.
  - Take "today" from `TimeProvider` if it's already registered; otherwise follow `UserReportQuery`.
  - `UserReports` has `Path => "reports"` and `Tag => "Reports"`, mapped with `.RequireAuthorization()`.
- [ ] **Step 4: Run** both test projects, the specification tests and `dotnet build MooBank.slnx`. Expected: pass, no warnings, and the endpoint in the OpenAPI spec.
- [ ] **Step 5: Commit** `feat(reports): add investment performance report`.

### Task 8: Performance page

**Files** (under `src/MooBank.Web.App/src/`):
- Create: `routes/performance/index.tsx`
- Create in `routes/performance/-components/`: `PerformancePage.tsx`, `PerformanceFilters.tsx`, `PerformanceTiles.tsx`, `GrowthChart.tsx`, `FinancialYearChart.tsx`, `InstrumentTable.tsx`
- Create: `routes/performance/-hooks/useInvestmentPerformance.ts`, `routes/performance/-utils/performance.ts`, `css/performance.css`
- Modify: `App.css`, `Layout.tsx`
- Test in `routes/performance/`: `-utils/performance.test.ts`, `-components/PerformanceTiles.test.tsx`, `-components/InstrumentTable.test.tsx`

**Interfaces consumed:** Task 7's generated query options.

- [ ] **Step 1: Run `npm run generate`.**
- [ ] **Step 2: Write the failing utility tests.**
  - `formatReturn(0.0512)` → "+5.1%", `formatReturn(-0.009)` → "-0.9%", `formatReturn(null)` → "-", `formatReturn(0)` → "0.0%".
  - `returnLabel(isAnnualised, basis)` → "p.a. real", "p.a.", "real, total" or "total".
  - `groupByClass(instruments)` orders the groups Cash, Shares, Super and drops empty ones.
  - `validatePerformanceSearch` accepts the known values, and falls back to `FiveYears` and `Real` for anything else.
- [ ] **Step 3: Write the failing component tests.**
  - A tile shows its end date, shows "Not measured: $X" only when that is above zero, and shows "-" for null returns.
  - The table shows notes; value-only rows show the value in their own currency and "-" elsewhere.
- [ ] **Step 4: Implement the approved mockup.**
  - Period, year and basis live in router search params. The FY option shows a select of `availableFinancialYears`.
  - Four tiles: Cash, Shares, Super, All investments. TWR leads; below it are Your return, Value, Net put in, Gain and Not measured.
  - Two charts side by side, stacked on narrow screens: growth of $1, and return by financial year. Give the three classes fixed colours from `chartColours`, distinct in light and dark themes, with a legend and tooltips.
  - Table columns: Instrument, Value, Net put in, Gain, Your return, Asset return, Income, To, Notes.
  - The header shows "CPI to Sep quarter 2026" when the basis is real.
  - Below the table: "Franking credits aren't included, so returns on Australian shares read a little low."
  - Include loading skeletons, an error state, and an empty state reading "No savings, shares or super to measure yet."
  - Add "Performance" to the sidebar after Planning, with the `BarChart` icon.
  - Don't add the query to the persistence allowlist.
- [ ] **Step 5: Run** `npm test -- --run`, `npm run lint` and `npm run build`. Expected: pass, no new lint errors.
- [ ] **Step 6: Commit** `feat(web): add investment performance page`.

### Task 9: Whole-branch check

- [ ] **Step 1: Run** `dotnet build MooBank.slnx`, `dotnet test --solution MooBank.slnx`, then `npm run test:coverage`, `npm run lint` and `npm run build` in the web app. Expected: all pass, no new warnings.
- [ ] **Step 2: Confirm** the committed OpenAPI spec and generated client match a fresh build and `npm run generate`.
- [ ] **Step 3: Write the setup notes for Andrew:** deploy the database project first; set the interest, contributions tax and insurance tags; mark reinvested dividends in the share transaction lists; enter cash dividends; prices backfill on the next daily run.
