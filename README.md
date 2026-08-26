# Contoso Commercial Lending Desk (Legacy)

A legacy **.NET Framework 4.7.2 WinForms** fat-client used by Contoso Bank's commercial lending desk since ~2009. Backed by an **Oracle** database with business logic split between C# code-behind and **PL/SQL** stored packages.

> This repository represents the **pre-migration** system of record for the modernization program (target: 4-layer web architecture — Postgres data layer, .NET 8 service layer, Temporal orchestration layer, React UI).

## Solution structure

```
src/LendingDesk               WinForms client (business logic in code-behind + Core/)
  Forms/MainForm.cs           Launcher
  Forms/LoanApplicationForm.cs  Intake + eligibility rules (code-behind)
  Forms/PricingForm.cs        Pricing & amortization (uses Core/LoanCalculator + DB late fee)
  Forms/BorrowerLookupForm.cs Borrower search + pre-qualification hint (duplicated rules!)
  Forms/StatementsForm.cs     Schedule viewer/CSV export + payoff quote (PL/SQL)
  Core/LoanCalculator.cs      Pricing & amortization calculations
  Data/OracleDb.cs            Raw ADO.NET data access + stored-proc calls
database/
  schema.sql                  Oracle schema (system of record)
  plsql/pkg_lending.sql       PKG_LENDING: late fee + payoff logic (in-database business rules)
  seed/                       Demo data + schedule generator
  setup-db.sh                 One-shot DB init against the docker container
tools/ParityCorpusGenerator   Captures golden input→output records from the legacy logic
docs/golden/                  Golden UI artifacts (screenshots + screen inventory)
```

## Running the database (Linux/macOS, Docker)

```bash
docker compose up -d          # gvenzl/oracle-free:23-slim on localhost:1521/FREEPDB1
./database/setup-db.sh        # schema + PL/SQL + seed data (user: lending / lending_pw_2014)
```

## Building

The solution compiles on any OS with the .NET 8 SDK (net472 via reference assemblies):

```bash
dotnet build Contoso.Lending.Desktop.sln
```

Running the WinForms client requires Windows (or mono on Linux for demo screenshots):

```bash
mono src/LendingDesk/bin/Debug/net472/LendingDesk.exe
```

## Parity corpus

```bash
mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

Generates `parity/golden/*.json` — the behavioral contract (rule ID → input → expected output) used to verify the migrated service layer.

## Business rule inventory (high level)

| Area | Rules | Where |
|---|---|---|
| Eligibility | amount limits, term limits, min credit score by product, DTI caps, LTV caps, years-in-business | `LoanApplicationForm.cs` code-behind (+ duplicated prequal hints in `BorrowerLookupForm.cs`) |
| Pricing | base rate, risk spread, LTV adjustment, relationship discount, rate floor/ceiling, origination fees | `Core/LoanCalculator.cs` |
| Amortization | annuity payment, per-period rounding, final-payment drift absorption | `Core/LoanCalculator.cs` |
| Servicing | late fee (grace/percent/min/cap), payoff quote (accrued interest + fees) | `database/plsql/pkg_lending.sql` |

## Discovery pipeline

Deterministic inventory and journey reconstruction over this solution, used to plan the migration to PostgreSQL + .NET 8 + Temporal + React. It reads the code, not a description of it: Roslyn for C#, a PL/SQL extractor for the package body, and Oracle itself for the rules that only exist in the database.

```bash
docker compose up -d && ./database/setup-db.sh   # required for runtime (E6) evidence
./tools/ServicingParityProbe/probe.sh            # executes PKG_LENDING over a boundary matrix
dotnet run --project tools/DiscoveryPipeline -- .
```

Artifacts land in `discovery/`. `discovery/adjudication.json` records human decisions on candidate edges and is preserved across reruns; `discovery/run-diff.md` shows what each rerun changed.

| Artifact | Answers |
|---|---|
| `slice-boundary.md` | what can migrate first, and what must not move yet |
| `unresolved-register.md` | every question the code cannot answer, with an owner |
| `journey-graph.md` | typed, evidence-classed flow graph and end-to-end paths |
| `traceability.md` | rule → journey → golden record → blocking question |
| `matrices.md` | screen × table, table × writer (application vs seed/setup) |
| `rule-catalogue.md`, `duplicated-rules.md` | located rules and divergent copies of the same rule |
| `runtime-evidence.md` | observed behaviour of the PL/SQL rules |
| `sweep-log.md` | every sweep, its matcher, and its hit count including zeros |

Design notes and the adaptation from the generic methodology: `docs/discovery-methodology-adaptation.md`.
