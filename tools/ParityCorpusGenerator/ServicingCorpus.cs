using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// BR-SVC-001 / BR-SVC-002 golden records. Both rules live in the database
    /// (database/plsql/pkg_lending.sql), so every expected value here is returned
    /// by actually calling the stored function against the seeded LENDING schema
    /// through the same <see cref="OracleDb"/> helpers the WinForms client uses
    /// (OracleDb.cs:55-84). Nothing is re-derived in C#: Oracle's ROUND
    /// (half-away-from-zero) and its DATE arithmetic must stay authoritative.
    ///
    /// Requires the docker Oracle instance seeded by ./database/setup-db.sh.
    /// </summary>
    internal static class ServicingCorpus
    {
        public const string RefLateFee = "database/plsql/pkg_lending.sql:20-39";
        public const string RefPayoff = "database/plsql/pkg_lending.sql:43-77";

        // ---------------- BR-SVC-001 late fee ----------------
        public static List<object> LateFee()
        {
            var cases = new List<LateFeeCase>();

            // Grace period boundary (PKG_LENDING.CALC_LATE_FEE, pkg_lending.sql:26-28).
            foreach (var days in new[] { -5, 0, 1, 5, 9, 10, 11, 12, 30, 365 })
                cases.Add(new LateFeeCase(3000m, days, "grace boundary: " + days + " days late on a $3,000 payment"));

            // Percentage / minimum / cap bands (pkg_lending.sql:30-36), all past grace.
            var amounts = new[]
            {
                new { amt = 0m, label = "zero payment -> 5% is 0, floored to the $25 minimum" },
                new { amt = -1000m, label = "negative payment -> 5% is negative, still floored to $25 (quirk preserved)" },
                new { amt = 100m, label = "5% = 5.00, below the $25 minimum" },
                new { amt = 499.99m, label = "5% = 25.00 after ROUND, just below the $500 minimum boundary" },
                new { amt = 500m, label = "5% = 25.00 exactly at the minimum boundary" },
                new { amt = 500.01m, label = "5% = 25.00 after ROUND, just above the $500 boundary" },
                new { amt = 550.10m, label = "5% = 27.505 -> Oracle ROUND half-away-from-zero" },
                new { amt = 1000m, label = "5% = 50.00, inside the band" },
                new { amt = 1000.10m, label = "5% = 50.005 -> Oracle ROUND half-away-from-zero" },
                new { amt = 2999.99m, label = "5% = 150.00 after ROUND, just below the $3,000 cap boundary" },
                new { amt = 3000m, label = "5% = 150.00 exactly at the cap boundary" },
                new { amt = 3000.01m, label = "5% = 150.00 after ROUND, just above the $3,000 boundary" },
                new { amt = 3010m, label = "5% = 150.50, first amount clipped by the $150 cap" },
                new { amt = 4000m, label = "5% = 200.00, above the $150 cap" },
                new { amt = 100000m, label = "5% = 5,000.00, far above the cap" }
            };
            foreach (var a in amounts)
                cases.Add(new LateFeeCase(a.amt, 15, a.label));

            var records = new List<object>();
            foreach (var c in cases)
            {
                // Executes PKG_LENDING.CALC_LATE_FEE in Oracle.
                decimal fee = OracleDb.CalcLateFee(c.PaymentAmount, c.DaysLate);
                records.Add(new
                {
                    ruleId = "BR-SVC-001",
                    description = c.Description,
                    input = new { paymentAmount = c.PaymentAmount, daysLate = c.DaysLate },
                    expected = new
                    {
                        lateFee = fee,
                        // PricingForm.cs:111 renders the same value; the payment amount is
                        // read from the loan-amount textbox (quirk LEND-5102).
                        labelText = "Late fee: " + fee.ToString("C2")
                    },
                    sourceRef = RefLateFee
                });
            }
            return records;
        }

        // ---------------- BR-SVC-002 payoff quote ----------------
        public static List<object> PayoffQuote()
        {
            var cases = new[]
            {
                new PayoffCase(4, "2023-01-01",
                    "as-of before the funded date: no due dates reached, funded-date fallback, accrued interest floored at zero"),
                new PayoffCase(4, "2023-03-10",
                    "as-of equal to the funded date: fallback path, zero elapsed days"),
                new PayoffCase(4, "2023-03-20",
                    "as-of after funding but before the first due date: funded-date fallback path"),
                new PayoffCase(1, "2021-05-31",
                    "as-of equal to the first due date: accrued interest is zero"),
                new PayoffCase(1, "2022-04-30",
                    "as-of equal to a mid-schedule due date (period 12)"),
                new PayoffCase(1, "2023-06-15",
                    "mid-schedule as-of date, 15 days after the 2023-05-31 due date"),
                new PayoffCase(1, "2028-04-30",
                    "as-of equal to the final due date: balance zero, interest zero"),
                new PayoffCase(1, "2028-06-30",
                    "as-of after the final due date: paid-off schedule, no accrual on a zero balance"),
                new PayoffCase(2, "2022-05-20",
                    "loan with $150.00 of unpaid late fees added to the quote"),
                new PayoffCase(2, "2022-02-15",
                    "loan with unpaid late fees, as-of before the first due date (fallback path)"),
                new PayoffCase(3, "2025-01-15",
                    "long 120-month loan, mid-schedule as-of date"),
                new PayoffCase(5, "2024-02-29",
                    "leap-day as-of date on a 72-month loan (actual/365 accrual)")
            };

            var records = new List<object>();
            foreach (var c in cases)
            {
                DateTime asOf = DateTime.ParseExact(c.AsOf, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                // Executes PKG_LENDING.GET_PAYOFF_AMOUNT in Oracle.
                decimal payoff = OracleDb.GetPayoffAmount(c.LoanId, asOf);
                records.Add(new
                {
                    ruleId = "BR-SVC-002",
                    description = c.Description,
                    input = new { loanId = c.LoanId, asOfDate = c.AsOf },
                    expected = new { payoffAmount = payoff },
                    // Seeded state the function reads, so the value is reproducible.
                    dbContext = LoadPayoffContext(c.LoanId, asOf),
                    sourceRef = RefPayoff
                });
            }
            return records;
        }

        /// <summary>
        /// The seeded inputs PKG_LENDING.GET_PAYOFF_AMOUNT reads for this loan and
        /// as-of date, captured with the same queries the function performs
        /// (pkg_lending.sql:53-74). Recorded for reproducibility only.
        /// </summary>
        private static object LoadPayoffContext(int loanId, DateTime asOf)
        {
            DataTable loan = OracleDb.Query(
                @"SELECT L.PRINCIPAL, L.ANNUAL_RATE, L.TERM_MONTHS, L.FUNDED_DATE,
                         (SELECT MIN(PS.BALANCE_AFTER) FROM PAYMENT_SCHEDULE PS
                           WHERE PS.LOAN_ID = L.LOAN_ID AND PS.DUE_DATE <= :asof) AS BAL,
                         (SELECT MAX(PS.DUE_DATE) FROM PAYMENT_SCHEDULE PS
                           WHERE PS.LOAN_ID = L.LOAN_ID AND PS.DUE_DATE <= :asof) AS LAST_DUE,
                         (SELECT NVL(SUM(P.LATE_FEE), 0) FROM PAYMENT P
                           WHERE P.LOAN_ID = L.LOAN_ID) AS FEES
                    FROM LOAN L
                   WHERE L.LOAN_ID = :loanid",
                new OracleParameter("asof", OracleDbType.Date) { Value = asOf },
                new OracleParameter("loanid", OracleDbType.Int32) { Value = loanId });

            DataRow row = loan.Rows[0];
            bool fallback = row["BAL"] == DBNull.Value;
            return new
            {
                principal = Convert.ToDecimal(row["PRINCIPAL"]),
                annualRate = Convert.ToDecimal(row["ANNUAL_RATE"]),
                termMonths = Convert.ToInt32(row["TERM_MONTHS"]),
                fundedDate = Convert.ToDateTime(row["FUNDED_DATE"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                usedFundedDateFallback = fallback,
                balanceBasis = fallback ? Convert.ToDecimal(row["PRINCIPAL"]) : Convert.ToDecimal(row["BAL"]),
                accrualFromDate = fallback
                    ? Convert.ToDateTime(row["FUNDED_DATE"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : Convert.ToDateTime(row["LAST_DUE"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                unpaidLateFees = Convert.ToDecimal(row["FEES"])
            };
        }

        private sealed class LateFeeCase
        {
            public readonly decimal PaymentAmount;
            public readonly int DaysLate;
            public readonly string Description;

            public LateFeeCase(decimal paymentAmount, int daysLate, string description)
            {
                PaymentAmount = paymentAmount;
                DaysLate = daysLate;
                Description = description;
            }
        }

        private sealed class PayoffCase
        {
            public readonly int LoanId;
            public readonly string AsOf;
            public readonly string Description;

            public PayoffCase(int loanId, string asOf, string description)
            {
                LoanId = loanId;
                AsOf = asOf;
                Description = description;
            }
        }
    }
}
