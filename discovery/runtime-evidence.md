# Runtime evidence (E6)

The servicing rules are implemented in PL/SQL. Static extraction can show their shape;
only execution establishes their behaviour. Every figure below was observed by running
the routine against the live schema, and is written to the parity corpus as a golden
record — so the .NET reimplementation has something to fail against.

## PKG_LENDING.CALC_LATE_FEE

- 80 cases executed; corpus `parity/golden/BR-SVC-001_late_fee.json`.
- Grace period observed: no fee at 10 days late, fee first charged at 11 days.
- Observed floor 25 and cap 150 across the payment amounts probed.
- Fee is independent of how late the payment is beyond the grace boundary: 10 distinct (amount, fee) pairs over 40 cases.

## PKG_LENDING.GET_PAYOFF_AMOUNT

- 20 cases executed over 5 seeded loans at four as-of dates each; corpus `parity/golden/BR-SVC-002_payoff.json`.
- The routine reads LOAN, PAYMENT_SCHEDULE and PAYMENT. Its result therefore depends on
  servicing state that nothing in this repository writes, which is why the payoff figure
  cannot be migrated ahead of the system that produces that state.

## Cases

| Routine | Input | Observed result |
|---|---|---|
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=11 | 25 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=30 | 25 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=90 | 25 |
| `CALC_LATE_FEE` | paymentAmount=100, daysLate=365 | 25 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=11 | 25 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=30 | 25 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=90 | 25 |
| `CALC_LATE_FEE` | paymentAmount=400, daysLate=365 | 25 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=11 | 25 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=30 | 25 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=90 | 25 |
| `CALC_LATE_FEE` | paymentAmount=500, daysLate=365 | 25 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=11 | 25.05 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=30 | 25.05 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=90 | 25.05 |
| `CALC_LATE_FEE` | paymentAmount=501, daysLate=365 | 25.05 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=11 | 50 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=30 | 50 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=90 | 50 |
| `CALC_LATE_FEE` | paymentAmount=1000, daysLate=365 | 50 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=11 | 125 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=30 | 125 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=90 | 125 |
| `CALC_LATE_FEE` | paymentAmount=2500, daysLate=365 | 125 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=11 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=30 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=90 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3000, daysLate=365 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=11 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=30 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=90 | 150 |
| `CALC_LATE_FEE` | paymentAmount=3001, daysLate=365 | 150 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=11 | 150 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=30 | 150 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=90 | 150 |
| `CALC_LATE_FEE` | paymentAmount=12500, daysLate=365 | 150 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=0 | 0 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=1 | 0 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=9 | 0 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=10 | 0 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=11 | 150 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=30 | 150 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=90 | 150 |
| `CALC_LATE_FEE` | paymentAmount=50000, daysLate=365 | 150 |
| `GET_PAYOFF_AMOUNT` | loanId=1, asOfDate=2021-04-30 | 450000 |
| `GET_PAYOFF_AMOUNT` | loanId=1, asOfDate=2021-05-30 | 452681.51 |
| `GET_PAYOFF_AMOUNT` | loanId=1, asOfDate=2021-10-27 | 431410.01 |
| `GET_PAYOFF_AMOUNT` | loanId=1, asOfDate=2022-04-30 | 398783.37 |
| `GET_PAYOFF_AMOUNT` | loanId=2, asOfDate=2022-02-01 | 175150 |
| `GET_PAYOFF_AMOUNT` | loanId=2, asOfDate=2022-03-03 | 172854.68 |
| `GET_PAYOFF_AMOUNT` | loanId=2, asOfDate=2022-07-31 | 164217.44 |
| `GET_PAYOFF_AMOUNT` | loanId=2, asOfDate=2023-02-01 | 145593.22 |
| `GET_PAYOFF_AMOUNT` | loanId=3, asOfDate=2020-08-20 | 820000 |
| `GET_PAYOFF_AMOUNT` | loanId=3, asOfDate=2020-09-19 | 824279.73 |
| `GET_PAYOFF_AMOUNT` | loanId=3, asOfDate=2021-02-16 | 798927.56 |
| `GET_PAYOFF_AMOUNT` | loanId=3, asOfDate=2021-08-20 | 759343.19 |
| `GET_PAYOFF_AMOUNT` | loanId=4, asOfDate=2023-03-10 | 250000 |
| `GET_PAYOFF_AMOUNT` | loanId=4, asOfDate=2023-04-09 | 251438.36 |
| `GET_PAYOFF_AMOUNT` | loanId=4, asOfDate=2023-09-06 | 219458.48 |
| `GET_PAYOFF_AMOUNT` | loanId=4, asOfDate=2024-03-09 | 180047.07 |
| `GET_PAYOFF_AMOUNT` | loanId=5, asOfDate=2021-12-01 | 310000 |
| `GET_PAYOFF_AMOUNT` | loanId=5, asOfDate=2021-12-31 | 312114.79 |
| `GET_PAYOFF_AMOUNT` | loanId=5, asOfDate=2022-05-30 | 295017.05 |
| `GET_PAYOFF_AMOUNT` | loanId=5, asOfDate=2022-12-01 | 268401.2 |

