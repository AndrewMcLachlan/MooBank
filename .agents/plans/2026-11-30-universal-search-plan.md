# Universal Search Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A desktop header search box that jumps to named MooBank artefacts and finds transactions across accounts, with a `/search` results page.

**Architecture:** A new `MooBank.Modules.Search` serves the grouped quick search (`GET /api/search?q=`). The cross-account paged transaction search lives in `MooBank.Modules.Transactions` (`GET /api/search/transactions/{pageSize}/{pageNumber}`) because it reuses that module's internal `ToModel()`. Frontend: `HeaderSearch` in moo-app's `header.search` slot, and a `/search` route with grouped matches plus a paged transaction grid.

**Tech Stack:** .NET 11 / ASP.NET Core minimal APIs, Postie CQRS, EF Core (SQL Server; InMemory in tests), xUnit v3 + Moq on Microsoft Testing Platform; React + TypeScript 7, TanStack Router/Query, @hey-api/openapi-ts, moo-ds/moo-app 6.0.3, Vitest + RTL.

**Spec:** `.agents/plans/2026-11-30-universal-search-design.md` (read it; it is the source of truth for scope, routes and decisions).

## Global Constraints

- Git: **never force push, never shallow fetch/clone (`--depth`, `--shallow-since`, `--single-branch`)**, never revert/discard/stash working-tree changes, stage by explicit path only (no `git add -A`/`.`). Branch is `feature/universal-search`. **Commit steps are skipped until Andrew asks to commit**: leave work uncommitted and report the files a task changed.
- C#: `String.`/`Int32.` for static members, `string`/`int` for declarations. No warnings. Member order const → static readonly → fields → properties → ctors → methods (public→private). Don't wrap lines to a column limit.
- Comments: default to none. Never write a comment explaining why something is absent or what was rejected.
- Tests: xUnit v3, `[Trait("Category", "Unit")]`, Gherkin `/// <summary>Given… When… Then…</summary>` on every test, `TestContext.Current.CancellationToken`.
- Accessible instruments = `user.Accounts ∪ user.SharedAccounts`, **and `ClosedDate == null`** — closed instruments and closed virtual accounts appear nowhere.
- Tags: never `IgnoreQueryFilters()` in the quick search (Family + SoftDelete stay on). The transaction grid lifts only `"SoftDelete"`, as `Transactions/Queries/Transactions/Get.cs` does.
- Matching: case-insensitive substring `EF.Functions.Like(field, LikePattern.Contains(term), LikePattern.EscapeCharacter)`. Term trimmed; under 2 characters → `BadHttpRequestException` (400).
- Mobile out of scope. No `.WithOpenApi()`. No Swashbuckle.
- Frontend: generated API client only (`npm run generate` after `dotnet build`); never hand-edit `src/api/**` or `routeTree.gen.ts`; camelCase constants; no utility CSS classes; dates via `utils/dateFns`, amounts via `Amount`; never add transactions to the query persister allowlist.

## Review Focus

1. **Term with LIKE metacharacters** (`50%`, `a_b`, `[x]`) — must match literally, not as wildcards. Pinned in Task 1 (`LikePattern`) and Task 2 (handler).
2. **Shared (family) instrument vs other family's instrument** — a `SharedAccounts` instrument appears; an instrument in neither list never does, including via `accountIds`. Pinned in Tasks 2 and 3, plus the Task 3 Api.Tests 403.
3. **Virtual account whose parent is closed, or that is itself closed** — excluded. Pinned in Task 2.
4. **Rapid typing / stale responses** — the dropdown must render the latest term's results only (query keyed by debounced term; old results not shown under a newer term). Pinned in Task 5.
5. **Editing a transaction's tags from the search grid** — the grid reflects it without a manual refresh. Pinned in Task 6 (`invalidateTransactionLists` includes the search key).

---

### Task 1: Shared LIKE pattern helper

**Files:**
- Create: `src/MooBank.Domain/LikePattern.cs` (namespace `Asm.MooBank.Domain`)
- Modify: `src/MooBank.Domain/Entities/Transactions/Specifications/FilterSpecification.cs` (replace private `EscapeLikePattern` with `LikePattern.Contains`)
- Test: `tests/MooBank.Domain.Tests/LikePatternTests.cs`

**Interfaces:**
- Produces: `public static class LikePattern { public const string EscapeCharacter = @"\"; public static string Contains(string term); }` — `Contains` returns `%{escaped}%`, escaping `\`→`\\`, `%`→`\%`, `_`→`\_`, `[`→`\[` (same order as today).

- [ ] **Step 1: Write failing tests** — `Contains_PlainTerm_WrapsInWildcards` (`"plumb"` → `"%plumb%"`); theory `Contains_Metacharacters_AreEscaped` with `("50%", @"%50\%%")`, `("a_b", @"%a\_b%")`, `("[x]", @"%\[x]%")`, `(@"a\b", @"%a\\b%")`.
- [ ] **Step 2: Run** `dotnet test --project tests/MooBank.Domain.Tests --filter "FullyQualifiedName~LikePatternTests"` — expect FAIL (type missing).
- [ ] **Step 3: Implement** `LikePattern`; switch `FilterSpecification` to `EF.Functions.Like(t.Description, LikePattern.Contains(f), LikePattern.EscapeCharacter)` and delete its private helper.
- [ ] **Step 4: Run** the new tests plus `--filter "FullyQualifiedName~TransactionRepositoryTests"` — expect PASS.
- [ ] **Step 5: Commit** `src/MooBank.Domain/LikePattern.cs`, `FilterSpecification.cs`, the test file — "Extract LIKE pattern escaping into LikePattern".

---

### Task 2: Search module — quick search query and endpoint

**Files:**
- Create: `src/MooBank.Modules.Search/MooBank.Modules.Search.csproj` (copy `MooBank.Modules.Groups.csproj` shape: refs to `MooBank`, `MooBank.Domain`, `MooBank.Models`, `MooBank.Security`)
- Create: `src/MooBank.Modules.Search/Module.cs`, `Endpoints/Search.cs`, `Queries/Search.cs`, `Models/SearchResults.cs`
- Modify: `src/MooBank.Api/MooBank.Api.csproj` (ProjectReference), `MooBank.slnx` (src + tests entries, alphabetical), `.github/workflows/build.yml` matrix (add `MooBank.Modules.Search.Tests` after `Retirement`)
- Create: `tests/MooBank.Modules.Search.Tests/MooBank.Modules.Search.Tests.csproj` (Groups.Tests shape plus refs to `MooBank.Infrastructure` and `Microsoft.EntityFrameworkCore.InMemory`), `Support/TestDbContextFactory.cs` (copy of `tests/MooBank.Domain.Tests/Support/TestDbContextFactory.cs` user-scoped overload), `Queries/SearchTests.cs`

**Interfaces:**
- Consumes: `LikePattern` (Task 1).
- Produces (namespace `Asm.MooBank.Modules.Search.Models`; give each record `[DisplayName("Search…")]` if its name collides in the OpenAPI schema):
  - `public enum SearchResultType { Account, VirtualAccount, Share, Asset, BillAccount, Tag, Group, ForecastPlan, RetirementPlan }` (serialised as strings, as other enums are)
  - `public record SearchResultItem(SearchResultType Type, string Id, string Name, string? ParentId, string? Subtitle)`
  - `public record SearchResultGroup(SearchResultType Type, int Total, IEnumerable<SearchResultItem> Items)`
  - `public record TransactionAccountMatch(Guid InstrumentId, string Name, int Count)`
  - `public record TransactionMatchSummary(int Total, IEnumerable<TransactionAccountMatch> Accounts)`
  - `public record SearchResults(string Query, IEnumerable<SearchResultGroup> Groups, TransactionMatchSummary Transactions)`
  - Query: `public record Search(string Q, int? Limit = null) : IQuery<SearchResults>` — `Limit` defaults to 5 per group; the `/search` page passes `100`. Max accepted 100.
  - Endpoint: group `Path => "/search"`, `Tag => "Search"`; `MapQuery<Search, SearchResults>("/").WithNames("Search")`; module maps the group with `.RequireAuthorization()`. Generated TS name: `search` / `searchOptions`.
- Handler: `internal class SearchHandler(IQueryable<LogicalAccount>, IQueryable<VirtualInstrument>, IQueryable<StockHolding>, IQueryable<Asset>, IQueryable<Domain.Entities.Utility.Account>, IQueryable<Tag>, IQueryable<Group>, IQueryable<ForecastPlan>, IQueryable<RetirementPlan>, IQueryable<Transaction>, User user)`.
  - Scopes per spec table: instrument types by accessible + open; virtual by `ClosedDate == null` and open accessible parent (`ParentInstrumentId` in accessible-open ids), `ParentId`/`Subtitle` = parent id/name; Share also matches `Symbol.Symbol`, `Subtitle` = symbol; Tag by Family filter (no `IgnoreQueryFilters`); Group `OwnerId == user.Id`; ForecastPlan `FamilyId == user.FamilyId && !IsArchived`; RetirementPlan `FamilyId == user.FamilyId`.
  - Per group: `Total` = full count; `Items` ordered by name-starts-with-term first, then `Name`, `Take(limit)`. Omit empty groups; groups in enum order.
  - Transactions: `Description` LIKE, `AccountId` in accessible-open ids (including open virtual ids), grouped by `AccountId` → count + instrument name; `Accounts` ordered by count desc.
  - Run queries sequentially (one `DbContext`).

- [ ] **Step 1: Scaffold** the module, test project, slnx, Api reference and CI matrix entry; `dotnet build MooBank.slnx` — expect success, 0 warnings.
- [ ] **Step 2: Write failing tests** in `SearchTests.cs`, seeding an InMemory `MooBankContext` (user-scoped) and passing `context.Set<T>()` to the handler:
  - `Handle_TermUnderTwoCharacters_Throws` (`"a"`, `" a "`) → `BadHttpRequestException`
  - `Handle_MatchesAccountNameCaseInsensitively` — "ING Offset" found by `"offset"`, item `Type == Account`
  - `Handle_ExcludesInstrumentsNotAccessible` — account owned by another user, not in `Accounts`/`SharedAccounts`, never returned; same for its transactions in the summary
  - `Handle_IncludesSharedAccounts` — id only in `SharedAccounts` is returned
  - `Handle_ExcludesClosedInstruments` — closed account, closed virtual, open virtual under closed parent: none returned, their transactions not counted
  - `Handle_VirtualAccount_CarriesParent` — `ParentId` = parent id, `Subtitle` = parent name
  - `Handle_ShareMatchesSymbol`
  - `Handle_ExcludesSoftDeletedAndOtherFamilyTags`
  - `Handle_ExcludesArchivedForecastPlans`
  - `Handle_CapsItemsButReportsTotal` — 7 matching tags → `Items.Count() == 5`, `Total == 7`; with `Limit: 100` → 7
  - `Handle_OrdersStartsWithFirst` — `"Car"` returns "Car Loan" before "Scar Fund", then by name
  - `Handle_EmptyGroupsOmitted_AndGroupsInFixedOrder`
  - `Handle_LikeMetacharactersMatchLiterally` — `"50%"` matches "50% Off" only, not "500 Club"
  - `Handle_TransactionSummary_CountsPerAccount` — 3 in A, 1 in B → `Total == 4`, `Accounts` = [(A,3),(B,1)]
- [ ] **Step 3: Run** `dotnet test --project tests/MooBank.Modules.Search.Tests` — expect FAIL.
- [ ] **Step 4: Implement** models, query, handler, endpoint, module.
- [ ] **Step 5: Run** the tests — expect PASS. `dotnet build MooBank.slnx` — 0 warnings; confirm `openapi-v1.json` gained `GET /api/search` with the schemas above.
- [ ] **Step 6: Commit** the new module, test project, `MooBank.Api.csproj`, `MooBank.slnx`, `build.yml`, and the regenerated `openapi-v1.json` — "Add quick search endpoint".

---

### Task 3: Cross-account transaction search

**Files:**
- Create: `src/MooBank.Modules.Transactions/Queries/Transactions/SearchAll.cs`, `src/MooBank.Modules.Transactions/Endpoints/TransactionSearchEndpoints.cs`
- Modify: `src/MooBank.Modules.Transactions/Module.cs` (map the new group with `.RequireAuthorization()` only)
- Test: `tests/MooBank.Modules.Transactions.Tests/Queries/SearchAllTests.cs` (InMemory context; add `Microsoft.EntityFrameworkCore.InMemory`/`MooBank.Infrastructure` refs to that test project if absent), `tests/MooBank.Api.Tests/` new authorisation test file following the existing patterns there

**Interfaces:**
- Consumes: `LikePattern` (Task 1); existing `IncludeAllSpecification`, `SortSpecification`, `ToModel()`, `ISecurity.AssertInstrumentViewer(Guid)`.
- Produces:
  - `public record SearchAll : IQuery<PagedResult<Transaction>>, ISortable { required string Q; Guid[]? AccountIds; required int PageSize; required int PageNumber; string? SortField; SortDirection SortDirection = SortDirection.Descending; }`
  - Endpoint group `Path => "search/transactions"`, `Tag => "Transactions"`; `MapPagedQuery<SearchAll, Transaction>("{pageSize}/{pageNumber}").WithNames("Search Transactions")`. Generated TS: `searchTransactions`, `getSearchTransactionsQueryKey`/`searchTransactionsQueryKey` (use whatever `npm run generate` emits).
- Handler `SearchAllHandler(IQueryable<Transaction>, User, ISecurity)`: validate term (≥2 after trim); scope `AccountId` to accessible **open** instrument ids (logical + virtual; resolve open ids from `IQueryable<Instrument>` or the concrete sets); if `AccountIds` given, `await security.AssertInstrumentViewer(id)` for each, then intersect (a closed-but-accessible id yields nothing, no error). Default sort `TransactionTime` desc when `SortField` empty. `IgnoreQueryFilters(["SoftDelete"])` as `Get` does.

- [ ] **Step 1: Write failing tests:**
  - `Handle_MatchesDescriptionAcrossAccounts` — matches in A and B both returned, `Total == 2`
  - `Handle_ExcludesInaccessibleAndClosedInstruments`
  - `Handle_AccountIds_AssertsEachAndRestricts` — verify `AssertInstrumentViewer` called per id; results only from those ids
  - `Handle_AccountIds_ClosedAccessible_ReturnsEmpty`
  - `Handle_DefaultSort_NewestFirst`
  - `Handle_PagesResults` — 25 matches, `PageSize 10, PageNumber 3` → 5 results, `Total == 25`
  - `Handle_TermUnderTwoCharacters_Throws`
  - Api.Tests: `SearchTransactions_ForeignAccountId_Returns403` — authenticated user passes another family's instrument in `accountIds`
- [ ] **Step 2: Run** `dotnet test --project tests/MooBank.Modules.Transactions.Tests --filter "FullyQualifiedName~SearchAllTests"` — expect FAIL.
- [ ] **Step 3: Implement** query, handler, endpoint group, module mapping.
- [ ] **Step 4: Run** the unit tests and `dotnet test --project tests/MooBank.Api.Tests` — expect PASS; `dotnet build MooBank.slnx` 0 warnings.
- [ ] **Step 5: Commit** the new files, `Module.cs`, tests, `openapi-v1.json` — "Add cross-account transaction search".

---

### Task 4: Plan pages accept a `plan` search param

**Files:**
- Modify: `src/MooBank.Web.App/src/routes/planning/forecast.tsx`, `src/MooBank.Web.App/src/routes/planning/retirement.tsx`
- Test: `src/MooBank.Web.App/src/routes/planning/-utils/planSearch.test.ts` + `planSearch.ts`

**Interfaces:**
- Produces: `validatePlanSearch(search: Record<string, unknown>): { plan?: string }` (string only, else undefined). Both routes use it as `validateSearch`; initial plan selection prefers `plan` when it is in the loaded plan list, else the current first-plan default. Changing plan in the page updates the param (`navigate({ search: { plan } , replace: true })`).

- [ ] **Step 1: Write failing tests** — `validatePlanSearch` keeps a string id, drops numbers/empty/absent.
- [ ] **Step 2: Run** `npm test -- planSearch` (from `src/MooBank.Web.App`) — FAIL.
- [ ] **Step 3: Implement** and wire both routes.
- [ ] **Step 4: Run** tests and `npm run build` — PASS.
- [ ] **Step 5: Commit** — "Select forecast and retirement plan from URL".

---

### Task 5: Header search with quick results dropdown

**Files:**
- Run first: `dotnet build MooBank.slnx` then `npm run generate` (commit generated `src/api/**` changes in this task)
- Create: `src/MooBank.Web.App/src/components/search/HeaderSearch.tsx`, `components/search/searchResultRoutes.ts`, `components/search/useQuickSearch.ts`, `components/search/HeaderSearch.test.tsx`, `components/search/searchResultRoutes.test.ts`, `src/css/search.css`
- Modify: `src/MooBank.Web.App/src/Layout.tsx` (`header={{ ..., search: <HeaderSearch /> }}`), `src/App.css` (`@import "css/search" layer(moobank);`)

**Interfaces:**
- Consumes: generated `searchOptions({ query: { Q, Limit } })` and `SearchResults` types (Task 2); `validatePlanSearch` param name `plan` (Task 4).
- Produces:
  - `searchResultLink(item: SearchResultItem): { to: string; params?: Record<string,string>; search?: Record<string,string> }` — exactly the spec table's targets (Tag → `/tags` with `search: { search: item.name }`; Forecast/Retirement → `search: { plan: item.id }`; VirtualAccount → `/accounts/$id/virtual/$virtualId/transactions` with `id = parentId`).
  - `searchGroupMeta: Record<SearchResultType, { label: string; icon: React.FC }>` — labels "Accounts", "Virtual accounts", "Shares", "Assets", "Bill accounts", "Tags", "Groups", "Forecast plans", "Retirement plans". Icons: Account/VirtualAccount `PiggyBank`, BillAccount `TwoCoins`, Tag `Tags`, Group `Stack`, ForecastPlan/RetirementPlan `Trendline` (the sidebar's). For Share and Asset use whatever icon the accounts list (`routes/accounts/`) already shows for those instrument types; if none, `BarChart` and `Hierarchy`.
  - `useQuickSearch(term: string)` — 250 ms debounced term; `enabled` when trimmed length ≥ 2; `placeholderData` must **not** keep previous term's data.
  - Exported route path for the full page: `/search` with search `{ q, accounts?, page?, sortField?, sortDirection? }` (Task 6).
- Behaviour (copy fixed by spec): summary row text `{total} transaction(s) matching '{q}' in {n} account(s)`; empty state `No matches`; "+N more" when `total > items.length` → `/search?q=`. Keyboard: ↑/↓ across all rows, Enter opens highlighted or the full page, Esc closes; `/` and Ctrl+K focus the input unless focus is already in an input/textarea/contenteditable. ARIA: input `role="combobox"` `aria-expanded` `aria-controls`; list `role="listbox"`, rows `role="option"` with `aria-selected`.

- [ ] **Step 1: Write failing tests** (Vitest + RTL, mocking the generated sdk call per `src/test` conventions):
  - `searchResultRoutes.test.ts`: one assertion per `SearchResultType` target.
  - `HeaderSearch.test.tsx`: no request below 2 chars; groups render with headings in API order; summary row text and hidden at total 0; "+2 more" when total 7 / items 5; ArrowDown+Enter navigates to the highlighted item's link; Enter with nothing highlighted navigates to `/search?q=term`; Esc closes; `/` focuses the input but typing `/` inside another input does not; **stale results**: change term "pl"→"plu", resolve "plu" first then "pl", only "plu" results shown.
- [ ] **Step 2: Run** `npm test -- search` — FAIL.
- [ ] **Step 3: Implement** components, hook, CSS (semantic classes, CSS Grid/Flex, `layer(moobank)`), Layout wiring.
- [ ] **Step 4: Run** tests, `npm run build`, `npm run lint` (0 errors) — PASS.
- [ ] **Step 5: Commit** — "Add header search with quick results".

---

### Task 6: `/search` results page with cross-account transaction grid

**Files:**
- Create: `src/MooBank.Web.App/src/routes/search/index.tsx`, `routes/search/-components/SearchMatches.tsx`, `routes/search/-components/SearchTransactionList.tsx`, `routes/search/-hooks/useSearchTransactions.ts`, `routes/search/-utils/searchPageSearch.ts` (+ `.test.ts`), `routes/search/-components/SearchTransactionList.test.tsx`
- Modify: `src/MooBank.Web.App/src/routes/accounts/-hooks/transactionKeys.ts` (`invalidateTransactionLists` also invalidates `[{ _id: "searchTransactions" }]` — use the `_id` the generator emits), `src/css/search.css`

**Interfaces:**
- Consumes: `searchOptions` with `Limit: 100` (Task 2), generated `searchTransactions` sdk + query key (Task 3), `searchResultLink` / `searchGroupMeta` (Task 5), existing `TransactionDetails`, `TransactionTagPanel`, `Amount`, `AccountProvider`, `useAccounts`.
- Produces:
  - `validateSearchPageSearch(search): { q: string; accounts?: string[]; page?: number; sortField?: string; sortDirection?: SortDirection }`
  - `useSearchTransactions(q, accountIds, pageSize, pageNumber, sortField, sortDirection)` → `PagedResult<Transaction>` via generated key + custom `queryFn` reading `x-total-count` (mirror `routes/accounts/-hooks/useTransactions.ts`).
- Page: `Page` title "Search"; `SearchMatches` renders each non-empty group as a `Section` with icon + heading and links; "Transactions" `Section` with an account multi-select (options from `results.transactions.accounts`, label `name (count)`) bound to `accounts` param, and `SearchTransactionList`: columns Date, Account, Description, Amount, Tags; paginated (moo-ds `Pagination`, `PageSize`); row click opens `TransactionDetails`. Each row and the details modal are wrapped in `AccountProvider` for the row's instrument, resolved from `useAccounts()` (logical accounts plus their `virtualInstruments`) — so `TransactionTagPanel` and `TransactionDetails` work unchanged.
- Empty `q` (or < 2 chars): show a prompt, no requests.

- [ ] **Step 1: Write failing tests:**
  - `searchPageSearch.test.ts`: parses `q`, string/array `accounts`, numeric `page`; drops junk.
  - `SearchTransactionList.test.tsx`: renders Account column name from `useAccounts` data; clicking a row opens details; pagination calls with page 2; `invalidateTransactionLists` invalidates the search key (assert via a `QueryClient` spy).
- [ ] **Step 2: Run** `npm test -- search` — FAIL.
- [ ] **Step 3: Implement** route, components, hook, key change, CSS.
- [ ] **Step 4: Run** `npm test`, `npm run build`, `npm run lint` — PASS. Then `dotnet test --solution MooBank.slnx --filter "Category=Unit"` — PASS.
- [ ] **Step 5: Commit** — "Add search results page".
