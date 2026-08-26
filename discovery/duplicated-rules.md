# Duplicated-rule findings

Produced by comparing generated decision tables and normalised arithmetic signatures, so
each verdict comes with the artifact it was based on rather than an assertion of similarity.

| ID | Verdict | Left | Right | Summary |
|---|---|---|---|---|
| `EQ-a54d6c56` | **divergent** | `BR-PRIC-03888b15` | `BR-PRIC-1ddf4124` | LoanCalculator.GetRiskSpread and LoanCalculator.GetLtvAdjustment share thresholds {0.00, 0.85} but are not the same decision table. |
| `EQ-e59a875a` | **divergent** | `BR-PRIC-1ddf4124` | `BR-ELIG-7b8d2e2c` | LoanCalculator.GetLtvAdjustment and LoanApplicationForm.btnSubmit_Click share thresholds {0.85, 0.90} but are not the same decision table. |
| `EQ-c90fca39` | **candidate-clone** | `database/seed/generate_schedules.sql` | `database/plsql/pkg_lending.sql` | Normalised arithmetic signatures match at 77 % across database/seed/generate_schedules.sql and database/plsql/pkg_lending.sql. |

### EQ-a54d6c56

- LoanCalculator.GetRiskSpread thresholds {0.00, 0.35, 0.85, 1.60, 2.75, 640, 680, 720, 760} vs LoanCalculator.GetLtvAdjustment thresholds {-0.15, 0.00, 0.40, 0.60, 0.75, 0.85, 0.90}
- result columns differ: [0.00m, 0.35m, 0.85m, 1.60m, 2.75m] vs [-0.15m, 0.00m, 0.40m, 0.90m]

### EQ-e59a875a

- LoanCalculator.GetLtvAdjustment thresholds {-0.15, 0.00, 0.40, 0.60, 0.75, 0.85, 0.90} vs LoanApplicationForm.btnSubmit_Click thresholds {0.80, 0.85, 0.90}
- result columns differ: [-0.15m, 0.00m, 0.40m, 0.90m] vs [0.90m, 0.85m, 0.80m]

### EQ-c90fca39

- database/seed/generate_schedules.sql: -----///**+/+-*-+-/^R
- database/plsql/pkg_lending.sql: ----/---*--+--/+*/*-/++/R

