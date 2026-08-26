# Rule catalogue

Rule IDs are content-addressed, not line-addressed: they survive the code moving, so an
adjudicated rule stays adjudicated across reruns.

## Amortization

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-AMOR-db0ae2de` | Build schedule rounding contract: Math.Round(..., 2, MidpointRounding.AwayFromZero). | `LoanCalculator.BuildSchedule` | `src/LendingDesk/Core/LoanCalculator.cs:110` | Math.Round(..., 2, MidpointRounding.AwayFromZero) | `parity/golden/BR-AMT-002_amortization_schedule.json` |
| `BR-AMOR-4af7f3af` | Monthly payment rounding contract: Math.Round(..., 2, MidpointRounding.AwayFromZero); binary floating point (Math.Pow on double) inside a decimal computation — result is not exactly representable and the drift is load-bearing for parity. | `LoanCalculator.MonthlyPayment` | `src/LendingDesk/Core/LoanCalculator.cs:91` | Math.Round(..., 2, MidpointRounding.AwayFromZero); binary floating point (Math.Pow on double) inside a decimal computation — result is not exactly representable and the drift is load-bearing for parity | `parity/golden/BR-AMT-001_monthly_payment.json` |

## Eligibility

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-ELIG-c8c9c9e5` | Decline when amount < 25000m. Message: "Loan amount below $25,000 minimum." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:83` | — | **none** |
| `BR-ELIG-c9385809` | Decline when amount > 5000000m. Message: "Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:88` | — | **none** |
| `BR-ELIG-9b942ade` | Decline when termMonths < 12 \|\| termMonths > maxTerm. Message: "Term must be between 12 and " + maxTerm + " months for product " + product + "." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:96` | — | **none** |
| `BR-ELIG-0d645064` | Decline when creditScore < minScore. Message: "Credit score " + creditScore + " below product minimum of " + minScore + "." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:106` | — | **none** |
| `BR-ELIG-874fc535` | Decline when dti > maxDti. Message: "DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + "." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:116` | — | **none** |
| `BR-ELIG-fae637af` | Decline when collateral <= 0m. Message: "Collateral value required." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:123` | — | **none** |
| `BR-ELIG-bb2cee0f` | Decline when ltv > maxLtv. Message: "LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + "." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:130` | — | **none** |
| `BR-ELIG-739de34e` | Decline when product == "LOC" && yearsInBusiness < 2. Message: "Lines of credit require at least 2 years in business." | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:137` | — | **none** |
| `BR-ELIG-899e36a7` | Max term by product: EQUIP → 84; TERM → 120; otherwise → 36 | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:95` | — | **none** |
| `BR-ELIG-a8471c46` | Max dti by product: LOC → 0.40m; otherwise → 0.45m | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:115` | — | **none** |
| `BR-ELIG-7b8d2e2c` | Max ltv by product: TERM → 0.90m; EQUIP → 0.85m; otherwise → 0.80m | `LoanApplicationForm.btnSubmit_Click` | `src/LendingDesk/Forms/LoanApplicationForm.cs:129` | — | **none** |
| `BR-ELIG-6616e077` | Save application rounding contract: Math.Round(..., 4, MidpointRounding.ToEven (implicit)). | `LoanApplicationForm.SaveApplication` | `src/LendingDesk/Forms/LoanApplicationForm.cs:179` | Math.Round(..., 4, MidpointRounding.ToEven (implicit)) | **none** |

## Other

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-OTHE-e387da61` | Decline when grid.DataSource == null. Message: "Load a schedule first." | `StatementsForm.btnExport_Click` | `src/LendingDesk/Forms/StatementsForm.cs:55` | — | **none** |

## Prequalification

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-PREQ-f3cd2362` | Grid_ selection changed by score: score >= 660 → "TERM, LOC, EQUIP"; score >= 640 → "TERM, EQUIP"; score >= 620 → "EQUIP only" | `BorrowerLookupForm.grid_SelectionChanged` | `src/LendingDesk/Forms/BorrowerLookupForm.cs:54` | — | **none** |

## Pricing

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-PRIC-9fe851a0` | Rate floor is 4.00m. | `LoanCalculator` | `src/LendingDesk/Core/LoanCalculator.cs:13` | — | **none** |
| `BR-PRIC-9fe8b023` | Rate ceiling is 12.50m. | `LoanCalculator` | `src/LendingDesk/Core/LoanCalculator.cs:14` | — | **none** |
| `BR-PRIC-9f885fdd` | Calc origination fee rounding contract: Math.Round(..., 2, MidpointRounding.AwayFromZero). | `LoanCalculator.CalcOriginationFee` | `src/LendingDesk/Core/LoanCalculator.cs:69` | Math.Round(..., 2, MidpointRounding.AwayFromZero) | `parity/golden/BR-PRC-006_origination_fee.json` |
| `BR-PRIC-1ddf4124` | Get ltv adjustment by ltv: ltv <= 0.60m → -0.15m; ltv <= 0.75m → 0.00m; ltv <= 0.85m → 0.40m; otherwise → 0.90m | `LoanCalculator.GetLtvAdjustment` | `src/LendingDesk/Core/LoanCalculator.cs:37` | — | `parity/golden/BR-PRC-003_ltv_adjustment.json` |
| `BR-PRIC-46c911d8` | Get relationship discount by depositBalance: depositBalance >= 250000m → 0.25m; depositBalance >= 100000m → 0.10m; otherwise → 0.00m | `LoanCalculator.GetRelationshipDiscount` | `src/LendingDesk/Core/LoanCalculator.cs:45` | — | `parity/golden/BR-PRC-004_relationship_discount.json` |
| `BR-PRIC-03888b15` | Get risk spread by creditScore: creditScore >= 760 → 0.00m; creditScore >= 720 → 0.35m; creditScore >= 680 → 0.85m; creditScore >= 640 → 1.60m; otherwise → 2.75m | `LoanCalculator.GetRiskSpread` | `src/LendingDesk/Core/LoanCalculator.cs:28` | — | `parity/golden/BR-PRC-002_risk_spread.json` |
| `BR-PRIC-1787d7e7` | Price rate rounding contract: Math.Round(..., 2, MidpointRounding.AwayFromZero). | `LoanCalculator.PriceRate` | `src/LendingDesk/Core/LoanCalculator.cs:60` | Math.Round(..., 2, MidpointRounding.AwayFromZero) | **none** |

## Servicing

| Rule ID | Statement | Owner | Source | Rounding contract | Parity corpus |
|---|---|---|---|---|---|
| `BR-SVC-f7c65898` | In PKG_LENDING.CALC_LATE_FEE: when p_days_late <= 10, RETURN 0. | `PKG_LENDING.CALC_LATE_FEE` | `database/plsql/pkg_lending.sql:26` | — | `parity/golden/BR-SVC-001_late_fee.json` |
| `BR-SVC-06b389d9` | In PKG_LENDING.CALC_LATE_FEE: when v_fee < 25, v_fee := 25. | `PKG_LENDING.CALC_LATE_FEE` | `database/plsql/pkg_lending.sql:32` | — | `parity/golden/BR-SVC-001_late_fee.json` |
| `BR-SVC-b511bc56` | In PKG_LENDING.CALC_LATE_FEE: ROUND(p_payment_amt * 0.05, 2). | `PKG_LENDING.CALC_LATE_FEE` | `database/plsql/pkg_lending.sql:30` | Oracle ROUND(x, 2) — half-away-from-zero; differs from IEEE/banker's rounding and from .NET default MidpointRounding.ToEven | `parity/golden/BR-SVC-001_late_fee.json` |
| `BR-SVC-e3a4319b` | In PKG_LENDING.GET_PAYOFF_AMOUNT: when v_balance IS NULL, SELECT L.PRINCIPAL INTO v_balance FROM LOAN L WHERE L.LOAN_ID = p_loan_id. | `PKG_LENDING.GET_PAYOFF_AMOUNT` | `database/plsql/pkg_lending.sql:61` | — | `parity/golden/BR-SVC-002_payoff.json` |
| `BR-SVC-b8e3beab` | In PKG_LENDING.GET_PAYOFF_AMOUNT: when v_accrued < 0, v_accrued := 0. | `PKG_LENDING.GET_PAYOFF_AMOUNT` | `database/plsql/pkg_lending.sql:67` | — | `parity/golden/BR-SVC-002_payoff.json` |
| `BR-SVC-31908c11` | In PKG_LENDING.GET_PAYOFF_AMOUNT: ROUND(v_balance * (v_rate / 100). | `PKG_LENDING.GET_PAYOFF_AMOUNT` | `database/plsql/pkg_lending.sql:66` | Oracle ROUND(x, 2) — half-away-from-zero; differs from IEEE/banker's rounding and from .NET default MidpointRounding.ToEven | `parity/golden/BR-SVC-002_payoff.json` |
| `BR-SVC-38f7f107` | In PKG_LENDING.GET_PAYOFF_AMOUNT: ROUND(v_balance + v_accrued + v_late_fees, 2). | `PKG_LENDING.GET_PAYOFF_AMOUNT` | `database/plsql/pkg_lending.sql:76` | Oracle ROUND(x, 2) — half-away-from-zero; differs from IEEE/banker's rounding and from .NET default MidpointRounding.ToEven | `parity/golden/BR-SVC-002_payoff.json` |

**Parity coverage: 13 of 30 rules have a golden corpus.** 
Rules without one have no behavioural contract protecting them through the migration.

