# Derived matrices

## Screen × table

| Screen / routine | Table | Statement kind | Classification | Source |
|---|---|---|---|---|
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | LOAN | SELECT | production | `database/plsql/pkg_lending.sql` (3 statements, first at line 53) |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | PAYMENT_SCHEDULE | SELECT | production | `database/plsql/pkg_lending.sql:55` |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | PAYMENT | SELECT | production | `database/plsql/pkg_lending.sql:71` |
| `BUILD_SCHEDULE` | LOAN | SELECT | seed-tooling | `database/seed/generate_schedules.sql` (2 statements, first at line 16) |
| `BUILD_SCHEDULE` | PAYMENT_SCHEDULE | INSERT | seed-tooling | `database/seed/generate_schedules.sql:38` |
| `database/seed/seed_data.sql` | BORROWER | INSERT | seed-tooling | `database/seed/seed_data.sql` (8 statements, first at line 3) |
| `database/seed/seed_data.sql` | LOAN_APPLICATION | INSERT | seed-tooling | `database/seed/seed_data.sql` (7 statements, first at line 12) |
| `database/seed/seed_data.sql` | LOAN | INSERT | seed-tooling | `database/seed/seed_data.sql` (5 statements, first at line 20) |
| `database/seed/seed_data.sql` | PAYMENT | INSERT | seed-tooling | `database/seed/seed_data.sql` (5 statements, first at line 27) |
| `BorrowerLookupForm.btnSearch_Click — SELECT LOAN,BORROWER` | LOAN | SELECT | production | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44` |
| `BorrowerLookupForm.btnSearch_Click — SELECT LOAN,BORROWER` | BORROWER | SELECT | production | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44` |
| `LoanApplicationForm.SaveApplication — INSERT LOAN_APPLICATION` | LOAN_APPLICATION | INSERT | production | `src/LendingDesk/Forms/LoanApplicationForm.cs:169` |
| `StatementsForm.btnLoad_Click — SELECT PAYMENT_SCHEDULE` | PAYMENT_SCHEDULE | SELECT | production | `src/LendingDesk/Forms/StatementsForm.cs:47` |

## Table × writer

This is the matrix that decides whether the slice's write set is bounded. Seed and setup
scripts are listed in their own column: they write tables the application never writes, so
counting them as writers would conceal exactly the gap that matters.

| Table | Application writers | Application readers | Seed/setup writers |
|---|---|---|---|
| BORROWER | **none** | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44` | `database/seed/seed_data.sql` (8 statements) |
| LOAN | **none** | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44`<br>`database/plsql/pkg_lending.sql:53`<br>`database/plsql/pkg_lending.sql:62`<br>`database/plsql/pkg_lending.sql:63` | `database/seed/seed_data.sql` (5 statements) |
| LOAN_APPLICATION | `src/LendingDesk/Forms/LoanApplicationForm.cs:169` | **none** | `database/seed/seed_data.sql` (7 statements) |
| PAYMENT | **none** | `database/plsql/pkg_lending.sql:71` | `database/seed/seed_data.sql` (5 statements) |
| PAYMENT_SCHEDULE | **none** | `src/LendingDesk/Forms/StatementsForm.cs:47`<br>`database/plsql/pkg_lending.sql:55` | `database/seed/generate_schedules.sql` (1 statement) |

