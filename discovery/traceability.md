# Traceability spine

One row per located rule: where it lives, what journey reaches it, what proves it still
behaves the same after it moves, and what has to be true for it to be migrated. A blank in
the last two columns is the finding.

| Rule | Area | Source | Reached by | Golden record | Blocking question |
|---|---|---|---|---|---|
| `BR-AMOR-4af7f3af` | Amortization | `src/LendingDesk/Core/LoanCalculator.cs:91` | LoanApplicationForm: btnSubmit.Click, PricingForm: btnPrice.Click | `parity/golden/BR-AMT-001_monthly_payment.json` | — |
| `BR-AMOR-db0ae2de` | Amortization | `src/LendingDesk/Core/LoanCalculator.cs:110` | PricingForm: btnPrice.Click | `parity/golden/BR-AMT-002_amortization_schedule.json` | — |
| `BR-ELIG-0d645064` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:106` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-81ffc38c` |
| `BR-ELIG-6616e077` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:179` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-168a7c39` |
| `BR-ELIG-739de34e` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:137` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-8041e768` |
| `BR-ELIG-7b8d2e2c` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:129` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-0428c346` |
| `BR-ELIG-874fc535` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:116` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-682fa39c` |
| `BR-ELIG-899e36a7` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:95` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-0565b55c` |
| `BR-ELIG-9b942ade` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:96` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-543f4150` |
| `BR-ELIG-a8471c46` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:115` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-631956eb` |
| `BR-ELIG-bb2cee0f` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:130` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-2b290786` |
| `BR-ELIG-c8c9c9e5` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:83` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-b049cb6d` |
| `BR-ELIG-c9385809` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:88` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-eca850a9` |
| `BR-ELIG-fae637af` | Eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs:123` | LoanApplicationForm: btnSubmit.Click | **none** | `UNR-ef8584ba` |
| `BR-OTHE-e387da61` | Other | `src/LendingDesk/Forms/StatementsForm.cs:55` | StatementsForm: btnExport.Click | **none** | — |
| `BR-PREQ-f3cd2362` | Prequalification | `src/LendingDesk/Forms/BorrowerLookupForm.cs:54` | BorrowerLookupForm: grid.SelectionChanged | **none** | — |
| `BR-PRIC-03888b15` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:28` | PricingForm: btnPrice.Click | `parity/golden/BR-PRC-002_risk_spread.json` | — |
| `BR-PRIC-1787d7e7` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:60` | PricingForm: btnPrice.Click | **none** | — |
| `BR-PRIC-1ddf4124` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:37` | PricingForm: btnPrice.Click | `parity/golden/BR-PRC-003_ltv_adjustment.json` | — |
| `BR-PRIC-46c911d8` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:45` | PricingForm: btnPrice.Click | `parity/golden/BR-PRC-004_relationship_discount.json` | — |
| `BR-PRIC-9f885fdd` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:69` | PricingForm: btnPrice.Click | `parity/golden/BR-PRC-006_origination_fee.json` | — |
| `BR-PRIC-9fe851a0` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:13` | LoanApplicationForm: btnSubmit.Click, PricingForm: btnPrice.Click | **none** | — |
| `BR-PRIC-9fe8b023` | Pricing | `src/LendingDesk/Core/LoanCalculator.cs:14` | LoanApplicationForm: btnSubmit.Click, PricingForm: btnPrice.Click | **none** | — |
| `BR-SVC-06b389d9` | Servicing | `database/plsql/pkg_lending.sql:32` | PricingForm: btnLate.Click | `parity/golden/BR-SVC-001_late_fee.json` | — |
| `BR-SVC-31908c11` | Servicing | `database/plsql/pkg_lending.sql:66` | StatementsForm: btnPayoff.Click | `parity/golden/BR-SVC-002_payoff.json` | — |
| `BR-SVC-38f7f107` | Servicing | `database/plsql/pkg_lending.sql:76` | StatementsForm: btnPayoff.Click | `parity/golden/BR-SVC-002_payoff.json` | — |
| `BR-SVC-b511bc56` | Servicing | `database/plsql/pkg_lending.sql:30` | PricingForm: btnLate.Click | `parity/golden/BR-SVC-001_late_fee.json` | — |
| `BR-SVC-b8e3beab` | Servicing | `database/plsql/pkg_lending.sql:67` | StatementsForm: btnPayoff.Click | `parity/golden/BR-SVC-002_payoff.json` | — |
| `BR-SVC-e3a4319b` | Servicing | `database/plsql/pkg_lending.sql:61` | StatementsForm: btnPayoff.Click | `parity/golden/BR-SVC-002_payoff.json` | — |
| `BR-SVC-f7c65898` | Servicing | `database/plsql/pkg_lending.sql:26` | PricingForm: btnLate.Click | `parity/golden/BR-SVC-001_late_fee.json` | — |

17 of 30 rules have no golden record. Those are the rules a
reimplementation can silently get wrong.

