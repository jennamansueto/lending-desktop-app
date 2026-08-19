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

Generates `parity/golden/*.json` — the behavioral contract (rule ID → input → expected output) used to verify the migrated service layer. Run it from the repo root, with the database up and a display available (`xvfb-run` is fine): the eligibility rules are captured by driving the real WinForms screens and the servicing rules by calling `PKG_LENDING`.

See `parity/README.md` for the rule-ID → file → case-count inventory and the legacy quirks the corpus pins down.

## Business rule inventory (high level)

| Area | Rules | Where |
|---|---|---|
| Eligibility | amount limits, term limits, min credit score by product, DTI caps, LTV caps, years-in-business | `LoanApplicationForm.cs` code-behind (+ duplicated prequal hints in `BorrowerLookupForm.cs`) |
| Pricing | base rate, risk spread, LTV adjustment, relationship discount, rate floor/ceiling, origination fees | `Core/LoanCalculator.cs` |
| Amortization | annuity payment, per-period rounding, final-payment drift absorption | `Core/LoanCalculator.cs` |
| Servicing | late fee (grace/percent/min/cap), payoff quote (accrued interest + fees) | `database/plsql/pkg_lending.sql` |
