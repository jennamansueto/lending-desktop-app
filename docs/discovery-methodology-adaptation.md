# Methodology adaptation for `lending-desktop-app`

Read of the attached RSA/Mabis discovery strategy against the actual repo (Phase 0 probes run,
1,217 LOC across 9 C# files + 4 SQL files, 2 projects). The evidence discipline transfers
unchanged; roughly half the deterministic mappers do not, and three new ones are needed.

Nothing has been run yet beyond the Phase 0 probes below.

---

## Phase 0 probe results (all answered from the repo, no SME needed)

| Probe | Result | Consequence |
|---|---|---|
| SQL construction style | **Best case.** 4 literal verbatim-string statements, named binds (`:bid`, `:term`, `:id`), `BindByName = true`. Zero concatenation, zero query builder. | The highest-impact risk in the strategy does not apply. Drop the ODP.NET-tracing / DB-capture fallback entirely. |
| Data-access topology | Single static facade `Data/OracleDb.cs` — `Query`, `Execute`, and two named stored-function wrappers. No ad-hoc `IDbCommand` in forms. | One matcher covers 100% of data access. |
| Dynamic dispatch density | **Zero.** No reflection, no DI, no late binding. Handlers are named methods or inline lambdas. | Unresolved-edge register from dispatch will be empty; reachability/dead-code is reliable rather than over-approximate. |
| Buildability | **Yes** — `dotnet build` succeeds on .NET 8 SDK (net472 via reference assemblies), 0 warnings. | Roslyn is available. Cecil/ILSpy/IL work is unnecessary. |
| Schema + job metadata | Schema, constraints, sequences, indexes and the PL/SQL package are all **in the repo** as DDL. No `DBA_SCHEDULER_JOBS`, no triggers. | S6 is a file parse, not a DB pull. |
| Runnability | **Partially yes, cheaply.** `docker compose up -d` + `database/setup-db.sh` gives a seeded Oracle. UI runs under mono on Linux (that is how `docs/golden/*.png` were captured). | **This is the biggest change to the plan: B5 moves from "upside only" to in-scope and cheap.** E6 runtime confirmation is attainable for every DB-side rule. |
| Test/observability assets | `parity/golden/` (8 golden files) + `tools/ParityCorpusGenerator` + `docs/golden/screen-inventory.json` already exist. | Reuse as cross-check oracles, and measure their coverage gap (below). |

---

## Mappers I would drop

Not "assume empty" — run once, record a **negative result with provenance**, because "there are no
jobs" and "there are no queues" are load-bearing assumptions for the target Temporal
orchestration layer and should be evidenced, not asserted.

- **S7 job/timer inventory** — no scheduler jobs, no Task Scheduler XML, no service timers.
  Caveat: `database/seed/generate_schedules.sql` is a PL/SQL anonymous block that generates
  amortization schedules. It looks like batch process logic and is actually seed tooling — it
  needs classifying explicitly under DoD item 6 so nobody migrates it as a job.
- **S8 queue topology** — no messaging of any kind. E3 will be empty.
- **S9 external integration sites** — no HTTP/WCF/SOAP clients, no endpoints in `App.config`.
  E5 will be empty. The only out-of-process boundary is Oracle.
- **S10 shared-library fan-in** — 2 projects; the reference graph is a single edge.

## Mappers I would rewrite

- **S1 screen inventory.** There are **no `.Designer.cs` files**. UI is built imperatively:
  controls are field initializers, geometry is set in the constructor, registration is
  `Controls.Add` / `Controls.AddRange(new Control[] {...})`. A designer-file parser returns zero
  results. Replace with a Roslyn pass over constructor bodies. `docs/golden/screen-inventory.json`
  should be the *cross-check* for that mapper, not the source (it is partly hand-authored prose).
- **S2 event-handler enumeration.** Two things break a naive signature scan:
  - the entire screen-navigation graph lives in **lambdas** —
    `btnNewApp.Click += (s, e) => new LoanApplicationForm().ShowDialog(this)`. Miss lambdas and
    you lose every journey edge out of `MainForm`.
  - not all triggers are buttons: `grid.SelectionChanged += grid_SelectionChanged` fires a
    business rule (the pre-qualification hint) on row selection.
- **S4/S5 data access + SQL parsing.** Must treat the **PL/SQL package body as a first-class
  data-access site**, not just C# SQL strings. `PKG_LENDING.GET_PAYOFF_AMOUNT` reads `LOAN`,
  `PAYMENT_SCHEDULE` and `PAYMENT`; those three reads are invisible to a C#-only sweep, and they
  are a third of the read set. Also needs a cross-language call resolver: string literal +
  `CommandType.StoredProcedure` → PL/SQL function body. Done deterministically this keeps those
  edges at **E1 across the C#/PL-SQL boundary** instead of degrading them to E2.
- **S12 business-rule candidates.** Retune matchers to this codebase's actual shapes:
  guard-clause rejects (`if (amount < 25000m) { Reject(...); return; }`), product-keyed nested
  ternaries (`product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36)`), descending score-band
  ladders, named constants (`RateFloor`, `RateCeiling`), and — critically — **rounding and
  precision as rule attributes, not implementation detail**: `MidpointRounding.AwayFromZero`
  everywhere, and a deliberate `(decimal)Math.Pow((double)(1m + i), termMonths)` inside a decimal
  computation, kept for penny compatibility with historical statements (comment cites LEND-4471).
  If the mapper does not capture rounding, the Postgres/.NET 8 rewrite breaks parity silently.
- **Edge ranking (B3.5).** Fan-out penalty is meaningless at 5 tables. Replace the ranking
  heuristic with **orphan detection**: writers with no reader, readers with no writer, status
  literals with no producer. At this scale the signal is absence, not weight.

## Mappers to add

1. **Modal-navigation edges.** `new XForm().ShowDialog(this)` is structurally an E1 call but
   semantically the journey edge. There is no menu or MDI structure to recover it from, so it
   needs its own typed edge (E1-nav) or the journey graph has no spine.
2. **Cross-copy rule equivalence by evaluation.** The strategy permits agents to *cluster*
   near-duplicate rules if a comparison artifact exists. Here the rules are pure functions, so the
   comparison artifact can be deterministic: evaluate both sites over a shared input grid and diff
   the value tables. Two known clone families, and the check matters because **one of them is
   already out of sync**:
   - `BorrowerLookupForm` prequal bands (660 / 640 / 620) vs `LoanApplicationForm` product
     minimum scores (TERM 640, LOC 660, EQUIP 620). The code comment says "same thresholds as the
     application screen — keep in sync manually (LEND-3987)". They are not the same rule; a
     borrower at 645 is shown "TERM, EQUIP" and is genuinely TERM-eligible, but the mapping is
     coincidental, not shared.
   - `LoanCalculator.BuildSchedule` (C#) vs `generate_schedules.sql` (PL/SQL) implement the same
     annuity + drift-absorption logic twice, in two languages, with two rounding stacks.
3. **Config-key reachability.** `App.config` has two appSettings keys and neither is read:
   `StatementExportPath` (the CSV export writes to `Path.GetTempPath()` instead) and
   `Environment=PROD` (`MainForm` hardcodes the "Connected: PROD" status text). Also a plaintext
   DB password in source control — a migration/compliance item, not a discovery finding, but it
   should leave discovery on a register rather than be noticed later.

---

## What Phase B will actually produce here (and the finding that matters)

Applying the E2 join to this repo, before any tooling is built, the write set is already visibly
tiny — and that is the interesting part:

- The desktop client writes **exactly one table**, `LOAN_APPLICATION`, with **one status literal**,
  `'SUBMITTED'`.
- **Nothing in the repo ever reads `LOAN_APPLICATION`.** No writer exists anywhere for `LOAN`,
  `PAYMENT`, or `PAYMENT_SCHEDULE` (outside the seed scripts).
- Yet the seed data contains `LOAN_APPLICATION.STATUS` values `'FUNDED'` and `'DECLINED'`, and 5
  funded `LOAN` rows with `APP_ID` back-references.
- And the code path for a decline **persists nothing at all** — `Reject()` only paints a label, so
  declined applications leave no audit trail, while the seed data implies they should.

So the app→funding transition, the entire servicing lifecycle, and the decline audit trail have no
in-repo producer. That is a **dangling boundary node**, i.e. exactly the case the strategy says
must become an unresolved-register entry rather than an inferred edge. It is the top question for
discovery, and it decides the slice boundary: whatever funds an application is either out of scope
or a stub, and we cannot tell which from this repo.

**Parity coverage gap:** the golden corpus covers pricing and amortization only (`BR-PRC-*`,
`BR-AMT-*` — 8 files, all pure `LoanCalculator` functions). There is **zero** golden coverage for
the eligibility rules (9 decision points in `LoanApplicationForm`) or the servicing rules
(`CALC_LATE_FEE`, `GET_PAYOFF_AMOUNT` — the two rules that live in the database and are therefore
the hardest to move). Extending the corpus to those requires the Oracle container, which we can
stand up.

---

## Honest note on effort shape

At 1,217 LOC, building the S1–S12 tooling costs more than reading the code, so the sweeps should be
lightweight scripted Roslyn/grep passes rather than a mapper framework. What genuinely transfers
and is worth the effort is the **artifact discipline**: provenance on every claim, typed edges,
E8 never entering the graph, the unresolved register, and diffable reruns. Which means the useful
framing for this repo may be a pilot that validates the artifact schema and the SME loop before
pointing it at a system where the tooling investment pays for itself — see question 1.
