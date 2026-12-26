# Investment performance report - design

Date: 2026-12-26
Status: approved by Andrew, 2026-12-26

## Intent

Andrew wants to compare how his cash savings, shares and superannuation have actually
performed, on the same footing, relative to the money he put into each. Today only shares
have a view (`GetCpiAdjustedCapitalGain`, a dollar figure), savings returns aren't tracked
as a rate at all, and the super Annual Returns report is a rough per-FY approximation.

The figure must be honest: money going in (savings deposits, super contributions, share
purchases) is never counted as gain, reinvested dividends are counted as return (not as
new money), and everything is after inflation.

## Goals

- One combined report showing, per asset class (Cash, Shares, Super), across all of them
  together, and per instrument:
  - **Real time-weighted return (TWR), % p.a.** - how the asset itself performed, unaffected
    by when money was added. This is the headline figure.
  - **Real money-weighted return (MWR / XIRR), % p.a.** - what Andrew's actual dollars earned,
    timing included.
  - Current value, net put in (in today's dollars), real gain (value - net put in).
  - Income received in the period (interest; dividends with the reinvested share).
- A Real / Nominal toggle.
- Period selector: 1Y, 3Y, 5Y, since first record, a specific financial year.
- "Growth of $1 in today's dollars" line chart per asset class (monthly, chained TWR).
- "Real return by financial year" grouped bar chart per asset class.
- A notes column flagging data gaps that affect a row (e.g. price history starts after
  the period start, interest tag not configured).
- Record dividends on stock holdings (cash-paid and reinvested) so share returns include
  them.

## Non-goals

- Liquidity weighting. Andrew will account for it himself.
- Property / other `Asset` instruments, and `Investment` / `Broker` account types.
- Franking credits (Claude's call). Australian share returns are therefore understated by
  the value of any franking; the report says so.
- Exchange-rate history, and returns for foreign-currency instruments.
- A "vest" transaction kind for RSUs.
- Tax on returns outside super.
- Changing the existing `GetCpiAdjustedCapitalGain` or super Annual Returns reports.
  (Annual Returns could later be re-pointed at the new engine; not part of this work.)
- Forecasting. This is historical only.

## Anti-goals

- A return figure that rises because money was deposited or contributed.
- Reinvested dividends showing up as "money put in" (understates share returns).
- Dividends missing entirely (the current state).
- Silently guessing when data is missing. If a figure can't be computed honestly for a
  period, show it as unavailable with a note, consistent with the "plan author owns
  accuracy / make divergence visible" principle used elsewhere.

## Constraints

- CQRS / Minimal API / module conventions as per `CLAUDE.md`; new query lives in
  `MooBank.Modules.Reports` alongside the other `UserReportQuery` reports.
- Scope of instruments: everything accessible to the current user (owned + family-shared),
  **including closed accounts and fully sold holdings**. `UserReportScope.AccessibleTo` uses
  `OpenAccessibleSpecification`, which drops closed instruments and would bias historical
  figures towards survivors, so a history-inclusive specification is needed.
- CPI data is quarterly (`CpiChange`, % change per quarter) and lags by a quarter or more.
- `StockPriceHistory` only holds one row per symbol per day *from when the daily price job
  started*; there is no history before that.
- The Eodhd client currently stores `AdjustedClose`. Adjusted close is back-adjusted for
  dividends, which would double-count dividends once they are recorded explicitly. Historical
  valuation must use the raw `close`, matched with the quantity held on that date.
- No warnings; frontend uses TypeScript strictly, moo-ds components, TanStack Router file
  routes; types regenerated from the OpenAPI spec.

## Approaches considered

1. **Real money-weighted (XIRR) only.** CPI-adjust each external flow to today's dollars and
   solve for the annual rate. Works with flows + current value only, no history needed.
   Answers "what did my dollars earn" but a well-timed large deposit sways it, so it's a poor
   asset-vs-asset comparison.
2. **Real time-weighted return.** Monthly Modified Dietz returns chained, then deflated by
   CPI. Measures the asset independently of contribution timing; matches what super funds and
   brokers publish. Needs month-end valuations.
3. **Per-FY Modified Dietz, real.** Generalise the super Annual Returns report to all types.
   Simplest, but yearly figures only, no since-inception number.

**Chosen: 2 as the headline, with 1 alongside per instrument and per class.** Both share the
same flow classification, so MWR is cheap once TWR exists. Andrew approved this and the
mockup (`.superpowers/brainstorm/1404-1798262198/content/investment-performance.html`).

## Design

### Classification: valuation, external flows, return

For each instrument, over each month, the engine needs a month-end **valuation** and the
dated **external flows** (money crossing the boundary between Andrew's pocket and the
investment). Anything that changes the valuation and is *not* an external flow is return.

| Class | Instruments | Valuation | External flows (+ in / - out) | Return (everything else) |
|---|---|---|---|---|
| Cash | `LogicalAccount` with `AccountType.Savings` | month-end balance (`IReportReader.GetMonthlyBalancesForAccounts`) | every transaction **except** those tagged with the account's `TagPurpose.Interest` tag | interest |
| Super | `LogicalAccount` with `AccountType.Superannuation` | month-end balance | credits tagged `EmployerContribution` / `PersonalContribution` (+); anything tagged `ContributionsTax` or `Insurance` (-, or + for a refund; new purposes, see below) | investment earnings net of investment and admin fees |
| Shares | `StockHolding` | quantity held at month-end × unadjusted close on or before month-end | buys at `Quantity × Price + Fees` (+); sells at `Quantity × Price - Fees` (-); cash dividends (-) | price movement, dividends (cash and reinvested) |

Notes:

- A **reinvested dividend** increases quantity but is *not* a flow, so its value lands as
  return. A **cash dividend** is an outflow: value left the holding and went to Andrew.
  One received while no shares are held is dated, as a flow and as income, to the day the last
  shares left before it: the last sale, or the closing date if shares remained then.
- **Super contributions tax and insurance premiums** are treated as reductions of money put
  in, not as investment losses. Otherwise 15% concessional tax drags the return by roughly
  0.5-1% p.a., which isn't investment performance. This matches how funds report returns.
  Requires two new `TagPurpose` values (`ContributionsTax = 5`, `Insurance = 6`) configured
  per account in the existing Report Tag Settings UI. If unset, those debits fall into return
  and the row gets a note.
- **Opening balances and balance adjustments** (`TransactionSubType.OpeningBalance` /
  `BalanceAdjustment`) are always external flows, never return, in every class. An unexplained
  correction must not inflate performance. (Claude's call.)
- **Imported super contributions** are flows without needing a tag. The AustralianSuper file
  identifies them, and the importer stores their details on the transaction. (Added after Andrew
  tried the report.)
- **Super rollovers and withdrawals** are flows when the transaction is a
  `TransactionSubType.Transfer`, or carries a contribution tag (a tagged debit is money out).
  Any other untagged amount over 25% of the previous month-end balance counts as return, with a
  note. (Added during implementation.)

### Instruments shown by value only

Some instruments can't yield an honest return. They appear in the instrument table with their
value, "-" for every other figure, and a note giving the reason:

| Case | Rule | Decided by |
|---|---|---|
| Hand-kept super | no contribution tag purposes configured and no imported contributions, or only opening-balance / balance-adjustment transactions | Andrew |
| Foreign currency | instrument currency differs from the user's currency | Andrew |
| Unlisted shares | no price history obtainable for the symbol | Andrew |
| Savings with no interest tag | `TagPurpose.Interest` not configured | Claude |

Value-only instruments are left out of **all** class and "All" figures, including value, net
put in and real gain, so that gain always equals value minus net put in. Each tile shows a
"Not measured: $X" line for what was left out. Foreign-currency values are shown in the
table in their own currency and converted at today's rate for that line.

### Data model change: dividends on stock holdings

Add a kind to `StockTransaction`:

```
StockTransactionKind: Trade = 0 (default, existing rows), DividendReinvestment = 1, Dividend = 2
```

- `Trade`: today's behaviour (Credit = buy, Debit = sell).
- `DividendReinvestment`: Credit, `Quantity` and `Price` as allotted; `Fees` normally 0.
  Affects quantity like a buy; excluded from flows and from "net put in".
- `Dividend` (cash): `Quantity = 0`, amount stored as the dividend total (builder decides
  whether that's `Price` with quantity 0 or a new nullable `Amount` column; prefer an explicit
  `Amount`). Does not affect quantity.

The computed `Quantity` / `CurrentValue` / `GainLoss` columns on `StockHolding` must keep
working: DRP rows add quantity, cash-dividend rows don't. `GainLoss` and
`GetCpiAdjustedCapitalGain` treat DRP rows as cost today; leave them as is (non-goal), but
make sure cash-dividend rows don't break them (quantity 0 means a zero contribution; check).

UI: the add form gets a kind selector. Existing rows stay `Trade`. There is no way to edit a
stock transaction today, so the transaction list gets a control to switch a purchase between
`Trade` and `DividendReinvestment`. Andrew back-enters historical dividends himself.

Existing defect to fix on the way: sales are saved with a negative quantity, but
`dbo.StockQuantity` subtracts debits, so a sale adds to the holding.

### Data change: historical stock prices

- Add `GetPricesAsync(symbol, from, to)` to `IStockPriceClient` (same Eodhd EOD endpoint,
  date range) returning the **unadjusted** `close`.
- Change the daily job to store `close`, not `adjusted_close`, in `StockPriceHistory` (the
  current price on `StockHolding` can stay as is; on the latest day they're equal).
- A one-off backfill command (admin endpoint or job trigger) that fetches month-end closes
  from each holding's first transaction date to the earliest existing history row, inserting
  only missing dates. Month-end closes are enough for this report.
- Share splits: unadjusted close plus quantity from transactions is correct provided splits
  are recorded as transactions. Not handling splits is acceptable; flag it in notes if a price
  jump > 40% month-on-month is found (builder's call whether to bother).

### Calculation engine

A pure, unit-tested service (no EF), e.g. `PerformanceCalculator`, fed by the query handler.

**Inputs per instrument:** month-end valuations `V[m]`, dated flows `F` (amount, date), CPI
index.

**Monthly nominal return (Modified Dietz):**

```
r_m = (V_end - V_start - ΣF) / (V_start + Σ w_i · F_i)
w_i = (days in month - day of flow) / days in month
```

If the denominator ≤ 0 (e.g. nothing held all month), the month is skipped for TWR, with no
deflation, so growth stays level; the money-weighted figure still covers it.

In a month where the money put in exceeds the opening value, inflows get a weight of 1. Otherwise a
large purchase late in the month leaves almost no weighted capital, and a small price move is
magnified many times over. (Added during implementation.)

In the same way, in a month where the money taken out exceeds the closing value, outflows get a
weight of 0, so selling out early in a month doesn't shrink the capital the return is measured on.
Outflows also get a weight of 0 when the opening value is positive and the denominator would
otherwise be below 25% of it, which covers money taken out early and put back late in a month.
A month that opens at 0 is deflated only from its first inflow, and one that closes at 0 only to its
last outflow, so inflation isn't charged for days when nothing was held.

**Class / portfolio TWR:** aggregate valuations and flows across the class's instruments,
then apply the same formula (asset-weighted). Not an average of instrument returns. On a day
when some instruments took money in overall and others paid it out, the day's flows are replaced by
their total, so money moved between instruments isn't mistaken for new capital. Buying and selling
within one instrument isn't netted, and nor is a transfer that leaves and arrives on different days.

**Chaining:** `TWR_nominal = Π(1 + r_m) - 1` over the period.

**Inflation:** build a monthly CPI index from quarterly `CpiChange`, spreading each quarter's
change geometrically over its three months. For months after the latest CPI quarter, carry
the latest quarter's rate forward and show "CPI to <quarter>" in the header (as the mockup
does). Real monthly return `(1 + r_m) / (1 + π_m) - 1`; real TWR chains those.

**Annualising:** `(1 + TWR)^(365 / days) - 1` only when the period is ≥ 1 year; otherwise show
the cumulative figure, labelled as such. When nothing was held at the start, the days count from the
first money in.

**Money-weighted (real):** restate every flow, the opening valuation (as an inflow at period
start) and the closing valuation (as an outflow at period end) into end-of-period dollars using
the CPI index, then solve XIRR (Newton with bisection fallback, daily compounding convention
`(1+r)^(days/365)`). Unavailable if it fails to converge; show "-".

**Net put in (today's dollars):** opening valuation + Σ flows, each CPI-restated to the end
of the period. **Real gain** = closing valuation - net put in. For "since first record" the
opening valuation is 0.

**Income:** interest = Σ interest-tagged credits; dividends = Σ cash dividends + Σ DRP value
(`Quantity × Price`), with the reinvested share shown as a percentage.

**Nominal toggle:** same figures with π = 0 and no CPI restatement.

### Periods

- **Every figure ends at its last data date**, not at today. Super earnings are booked once a
  year on 30 June, so running on to the last complete month would add zero-return months.
  - Instrument: month-end of its last transaction (accounts) or last price (shares), and no
    later than the last complete month. A closed account ends when it closed if money remained
    then, otherwise with its last transaction, so time spent empty doesn't dilute the return.
    A fully sold holding ends in the month its last shares left, and one closed with shares
    remaining ends when it closed.
  - Open super ends at the last 30 June on or before its last transaction that isn't a flow.
    Contributions and fees keep arriving after 30 June, so using the last transaction would
    bring the zero-return months back. With no 30 June yet, only its value is shown. Closed super
    follows the rule for closed accounts. (Refined while planning.)
  - Class: the earliest end date among its open, measured instruments. An open account with a
    zero balance counts as closed here, so a dormant account can't hold its class back.
  - All: the earliest end date among the classes that still have an open, measured instrument, or
    the latest class end if none do. A class that was sold or closed years ago doesn't hold the
    total back, and its history still counts. (Refined during implementation.)
- 1Y / 3Y / 5Y count back from that end date, so 1Y is always a full year. Windows can differ
  between classes, so each tile and table row shows its end date. The financial-year chart is
  the like-for-like comparison.
- Since first record: from the first valuation of the instrument, class or total concerned.
- FY: 1 Jul - 30 Jun, using `FinancialYear` helper. A year a class has only part of the data
  for is omitted from the chart for that class.
- Growth-of-$1: each line stops at its class's end date. Super is a yearly staircase, because
  that is how its earnings are recorded.
- An instrument whose first valuation is after the period start contributes from its first
  month (its opening value is 0 and the money arriving counts as flows). Its per-instrument
  figures are computed over its own sub-period and noted ("since Mar 2022").

### API

`GET /api/reports/investment-performance?period=5Y&basis=real` (or `start`/`end` in the
`UserReportQuery` style; builder's call, but the frontend needs the five period options).
Returns, in one payload:

- header: CPI-to quarter
- per class + total: start, end, notMeasuredValue, value, netPutIn, realGain, twrPa, mwrPa, income, isAnnualised
- monthly growth-of-$1 series per class
- per-FY real TWR per class (all FYs in the data, independent of the selected period)
- per instrument: name, class, currency, start, end, isMeasured, value, netPutIn, realGain, twrPa, mwrPa, income, notes[]

Authorised with the same policy as the other user reports. OpenAPI-documented; types
regenerated.

### Frontend

New page matching the approved mockup: controls row, four tiles, two charts side by side,
instrument table grouped by class. Route: my call is a new top-level `/performance` linked
from the main nav (there's no existing cross-instrument reports area; `planning` is
forward-looking). Charts follow the house charting approach already used in the reports
pages. Vitest coverage for the page's formatting/grouping logic.

### Testing

- Calculator unit tests with hand-computed cases: no flows; mid-month deposit; DRP vs cash
  dividend producing identical TWR; super with contributions tax; account opened mid-period;
  zero-denominator month; XIRR known answers; CPI interpolation and carry-forward; sub-year
  period not annualised.
- Period ends: super ending 30 June while cash runs to November; "All" ending at the earliest
  class; closed instruments included without holding back their class.
- Value-only rules: each case above, and class totals excluding them.
- Handler tests for classification (interest-tag exclusion, missing interest tag note,
  contribution / tax / insurance tags).
- Stock quantity computed column correct with DRP and cash dividend rows.

## Left to the builder

- Exact shape of the cash-dividend column (prefer an explicit `Amount`).
- Backfill trigger mechanism (admin endpoint vs job flag).
- API query parameter shape.
- Chart implementation details, within the existing frontend conventions.
- Where the calculator lives (`MooBank.Modules.Reports/Services` is the default).

## Decisions after review

A builder review checked the design against live data. Andrew chose to leave hand-kept super,
GBP accounts and RSUs out of the return figures, and to end each instrument at its last data
date. Claude chose to include closed instruments, treat balance adjustments as flows, and keep
value-only instruments out of class totals.
