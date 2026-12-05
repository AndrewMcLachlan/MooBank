# Universal Search — Design

Issue: [#926](https://github.com/AndrewMcLachlan/MooBank/issues/926)

## Intent

A single search box in the app header that finds anything in MooBank. It serves two jobs:

1. **Jump to a thing** — type part of a name ("ING", "Groceries") and go straight to that account, tag, plan, etc.
2. **Find transactions across accounts** — type part of a description ("plumber") and see every matching transaction, from one or many accounts, in one list.

## Goals

- Header search box on every authenticated page (desktop), in moo-app's existing `HeaderProps.search` slot.
- Quick results dropdown while typing, grouped by artefact type and visually distinguished by the type's sidebar icon and a group heading.
- Full results page at `/search?q=` with a paged, cross-account transaction grid and the complete non-transaction matches.
- Results restricted to what the user can already see.

## Non-goals

- Matching transactions on anything other than `Description` (no amounts, notes, reference, location or tags). Decided.
- SQL Server full-text indexing. Substring `LIKE` suits bank descriptions (run-together merchant codes) and is fast enough at household volumes.
- Searching budgets (per-year, unnamed) or institutions (admin settings).
- Search history, saved searches, fuzzy/typo-tolerant matching, ranking beyond simple ordering.
- MCP tool exposure (the server-side design makes it easy later; not in this work).
- Mobile. moo-app 6.0.3 renders `HeaderProps.search` only in the desktop header; no mobile entry point, drawer link or phone layout in this work. Decided.
- Closed instruments. Decided: excluded everywhere (see Constraints).

## Anti-goals

- Leaking anything outside the user's accessible instruments/family — a global search endpoint is a new, broad read surface.
- Showing soft-deleted tags.
- Individual transaction rows in the dropdown without account/date context (noise).

## Constraints

- Backend conventions: ASM/Postie CQRS, minimal API endpoint groups, `IModule` registration, no warnings, `String.` for static members.
- Authorisation contract (`.claude/rules/backend/rest-api.md`): this is a collection endpoint, so scoping is by handler filtering, not route policies. A caller-supplied `accountIds` filter is a non-route foreign key → `ISecurity.AssertInstrumentViewer` per id.
- Accessible instruments = `user.Accounts ∪ user.SharedAccounts` (as used by `InstrumentRepository`, Bills, Forecast), **further restricted to open instruments (`ClosedDate == null`)**. Those claims include closed instruments, so the filter must be explicit; it applies to every instrument-backed group (Account, VirtualAccount, Share, Asset, BillAccount), the transaction summary, the transaction grid and its account filter. A closed virtual account is excluded even if its parent is open. Follow `OpenAccessibleSpecification` where it fits.
- A caller-supplied `accountIds` entry that is accessible but closed is not an error; it simply contributes no results.
- Tags: Family query filter applies; SoftDelete filter must stay on.
- Frontend: generated API client only (`npm run generate` after backend build); paged endpoints read `X-Total-Count` via a custom `queryFn` (pattern: `routes/accounts/-hooks/useTransactions.ts`); no utility CSS; never persist transactions in the query persister.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | New `MooBank.Modules.Search` with a grouped "quick" query and a paged cross-account transaction query. | One round trip per keystroke for the dropdown; authorisation in one server-side place; unit-testable handlers; reusable from MCP. Costs one small query per artefact type per request. |
| B | Filter already-cached list queries client-side for names; server only for transactions. | Instant, less backend. But first open must fetch several full lists (bill accounts, plans aren't normally cached), matching rules split between client and server, not reusable from MCP. |
| C | SQL full-text index. | Dropped: word/prefix semantics miss substrings in bank descriptions; DB project and catalogue maintenance for no visible gain. |

Andrew picked **A**.

## Design

### Backend — `MooBank.Modules.Search`

New module project (`src/MooBank.Modules.Search`, assembly `Asm.MooBank.Modules.Search`), registered like the others. Endpoint group `/search`, tag `Search`, `.RequireAuthorization()` on the group.

**Matching:** case-insensitive substring via `EF.Functions.Like(field, $"%{escaped}%", @"\")`, reusing the escaping from `FilterSpecification` (extract `EscapeLikePattern` to a shared helper rather than duplicating it). Query term is trimmed; minimum length 2 (shorter → `400`).

**1. Quick search** — `GET /api/search?q=` → `SearchResults`

```
SearchResults {
  query: string
  groups: SearchResultGroup[]          // only non-empty groups, in fixed order below
  transactions: TransactionMatchSummary
}
SearchResultGroup { type: SearchResultType, total: int, items: SearchResultItem[] }  // items capped at 5
SearchResultItem  { type, id: string, name: string, parentId?: string, subtitle?: string }
TransactionMatchSummary { total: int, accounts: { instrumentId, name, count }[] }
```

`SearchResultType` (fixed group order): `Account`, `VirtualAccount`, `Share`, `Asset`, `BillAccount`, `Tag`, `Group`, `ForecastPlan`, `RetirementPlan`.

| Type | Source / scope | Matches | Navigates to |
|---|---|---|---|
| Account | logical accounts in accessible instruments | `Name` | `/accounts/$id/transactions` |
| VirtualAccount | virtual instruments whose parent is accessible | `Name` (subtitle = parent name, `parentId` = parent) | `/accounts/$parentId/virtual/$id/transactions` |
| Share | stock holdings in accessible instruments | `Name`, symbol | `/shares/$id` |
| Asset | assets in accessible instruments | `Name` | `/assets/$id` |
| BillAccount | utility accounts in accessible instruments | `Name` | `/bills/accounts/$id` |
| Tag | family tags (Family filter on, SoftDelete on) | `Name` | `/tags?search=<name>` |
| Group | groups owned by user | `Name` | `/groups/$id/manage` |
| ForecastPlan | user's/family's forecast plans (same scope as forecast plan list) | `Name` | `/planning/forecast?plan=$id` |
| RetirementPlan | same scope as retirement plan list | `Name` | `/planning/retirement?plan=$id` |

Navigation targets live in the frontend (a `type → route` map); the API returns ids only.

Each group: ordered by "name starts with term" first, then name; `total` is the full match count, `items` the first 5. Groups are independent queries run sequentially (shared `DbContext`); acceptable given table sizes.

Transaction summary: count of transactions in accessible open instruments whose `Description` matches, grouped by instrument. (Transactions are not soft-deletable; only tags carry the `SoftDelete` filter.)

**2. Transaction search** — `GET /api/search/transactions/{pageSize}/{pageNumber}?q=&accountIds=&sortField=&sortDirection=` → paged `Transaction[]` + `X-Total-Count`, mapped with `MapPagedQuery`.

- Lives in **`MooBank.Modules.Transactions`** (new endpoint group, path `search/transactions`, group-level `.RequireAuthorization()` only), because modules never reference each other and the `Transaction` DTO mapping (`ToModel()`) is internal to that module. The quick search stays in `MooBank.Modules.Search`.
- Lifts `SoftDelete` (`IgnoreQueryFilters(["SoftDelete"])`) exactly as the account list does, so historical transactions still show soft-deleted tags.

- Scope: accessible instruments; if `accountIds` supplied, `AssertInstrumentViewer` each, then restrict to them.
- Default sort: `TransactionTime` descending.
- Reuse `IncludeAllSpecification` and the existing `ToModel()` so the grid gets the same `Transaction` shape (including `accountId`) as the account list.

**Tests:** handler unit tests (scoping excludes other users' instruments, closed instruments and closed virtual accounts excluded, soft-deleted tags excluded, `accountIds` assert, cap/total, ordering, LIKE escaping); an Api.Tests integration test for a 403 on a foreign `accountIds` value.

### Frontend

**`components/search/HeaderSearch.tsx`** — passed into `MooAppLayout` via `header.search` in `Layout.tsx`.

- moo-ds search input; 250 ms debounce; queries at ≥ 2 chars using the generated options for quick search.
- Dropdown (popover under the input): one section per group with sidebar icon + heading (e.g. `PiggyBank` "Accounts", `Tags` "Tags"), up to 5 items, "+N more" link to the full page when `total > items.length`.
- Last row: "37 transactions matching 'plumber' in 3 accounts" → full page. Hidden when `total` is 0.
- Keyboard: ↑/↓ moves through all rows, Enter opens the highlighted row, Enter with nothing highlighted opens the full page, Esc closes. `/` or Ctrl+K focuses the box (ignored while typing in another input).
- Empty state: "No matches".

**`routes/search/index.tsx`** — `/search?q=&accounts=&page=&sort=` (search params via `validateSearch`).

- Top: compact sections for each non-empty group, all items (from the quick endpoint, but the full page shows all — see builder decisions).
- Main: "Transactions" section — paged grid reusing the existing transaction list columns and details panel, plus an **Account** column; an account multi-select filter populated from `transactions.accounts`.
- Paged hook follows `useTransactions.ts` (generated query key + custom `queryFn` reading `X-Total-Count`).
- Editing tags/notes from the details panel must invalidate this grid as well as the per-account lists.

**Plan pages:** add an optional `plan` search param to `/planning/forecast` and `/planning/retirement` that pre-selects the plan (they currently pick the first plan in local state).

**CSS:** `src/css/search.css`, imported into `App.css` in `layer(moobank)`.

## Calls made (not decided by Andrew — check these)

- Artefact list and navigation targets above, including tags → filtered tags page and groups → manage page.
- Dropdown shows a transaction summary row, not individual transactions.
- 2-char minimum, 250 ms debounce, 5 per group.
- `/` and Ctrl+K shortcuts.
- Adding the `plan` search param to the planning pages.

## Left to the builder

- Exact DTO naming/namespacing and OpenAPI schema ids (watch for model/endpoint name collisions).
- Whether the full page gets the complete per-group item lists by an `all=true` flag on the quick endpoint or a per-type limit parameter.
- Popover implementation within moo-ds (no Bootstrap JS); accessibility roles (`combobox`/`listbox`).
- How the transaction details panel's existing invalidation (`useInvalidateSearch`, `transactionKeys.ts`) is extended to cover the search grid.
- Reusing `TransactionList` / `TransactionDetails` / `TransactionTagPanel` on a cross-account page: they read `useAccount()` context (`account.controller` for `canDelete`, `account.id` for tag mutations). Provide per-row account context (e.g. resolve the row's instrument from `useAccounts()` and wrap in the account provider) or parameterise the components; plan for it.
