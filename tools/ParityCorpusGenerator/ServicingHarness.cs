using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Executes the in-database business rules (PKG_LENDING) through the same
    /// data-access path the desktop client uses, and pins the database state the
    /// results depend on.
    /// </summary>
    internal static class ServicingHarness
    {
        /// <summary>
        /// Applies parity/fixtures/parity_fixtures.sql. The fixtures add rows the demo
        /// seed data does not contain (boundary credit scores, loans with no schedule,
        /// a 0% loan); they never modify seeded rows and the script is idempotent.
        /// </summary>
        public static void ApplyFixtures(string sqlPath)
        {
            if (!File.Exists(sqlPath))
                throw new FileNotFoundException("Parity fixture script not found: " + sqlPath);

            foreach (var line in File.ReadAllLines(sqlPath))
            {
                var statement = line.Trim();
                if (statement.Length == 0 || statement.StartsWith("--", StringComparison.Ordinal)) continue;
                if (!statement.EndsWith(";", StringComparison.Ordinal))
                    throw new InvalidOperationException("Fixture statements must be single-line and end with ';': " + statement);
                OracleDb.Execute(statement.Substring(0, statement.Length - 1));
            }
        }

        /// <summary>
        /// Removes the LOAN_APPLICATION rows the intake screen inserts when it approves
        /// an application (APP_ID comes from SEQ_LOAN_APPLICATION, which starts at 1000;
        /// seeded rows use 1-7). Keeps repeated corpus runs from accumulating rows.
        /// </summary>
        public static int PurgeGeneratedApplications()
        {
            return OracleDb.Execute("DELETE FROM LOAN_APPLICATION WHERE APP_ID >= 1000");
        }

        public static decimal CalcLateFee(decimal paymentAmount, decimal daysLate)
        {
            using (var conn = OracleDb.Open())
            using (var cmd = new OracleCommand("PKG_LENDING.CALC_LATE_FEE", conn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                var ret = new OracleParameter("RETURN_VALUE", OracleDbType.Decimal, ParameterDirection.ReturnValue);
                cmd.Parameters.Add(ret);
                cmd.Parameters.Add(new OracleParameter("p_payment_amt", OracleDbType.Decimal) { Value = paymentAmount });
                cmd.Parameters.Add(new OracleParameter("p_days_late", OracleDbType.Decimal) { Value = daysLate });
                cmd.ExecuteNonQuery();
                return Convert.ToDecimal(ret.Value.ToString(), CultureInfo.InvariantCulture);
            }
        }

        public static decimal GetPayoffAmount(int loanId, DateTime asOf)
        {
            return OracleDb.GetPayoffAmount(loanId, asOf);
        }

        /// <summary>Loan facts the payoff results depend on, read from the pinned fixture/seed rows.</summary>
        internal sealed class LoanFacts
        {
            public int LoanId;
            public decimal Principal;
            public decimal AnnualRate;
            public int TermMonths;
            public DateTime FundedDate;
            public DateTime? FirstDueDate;
            public DateTime? MidDueDate;
            public DateTime? LastDueDate;
            public int ScheduleRows;
        }

        public static LoanFacts GetLoanFacts(int loanId)
        {
            var loan = OracleDb.Query(
                "SELECT PRINCIPAL, ANNUAL_RATE, TERM_MONTHS, FUNDED_DATE FROM LOAN WHERE LOAN_ID = :id",
                new OracleParameter("id", loanId));
            if (loan.Rows.Count != 1) throw new InvalidOperationException("Loan " + loanId + " not found.");

            var facts = new LoanFacts
            {
                LoanId = loanId,
                Principal = Convert.ToDecimal(loan.Rows[0]["PRINCIPAL"]),
                AnnualRate = Convert.ToDecimal(loan.Rows[0]["ANNUAL_RATE"]),
                TermMonths = Convert.ToInt32(loan.Rows[0]["TERM_MONTHS"]),
                FundedDate = Convert.ToDateTime(loan.Rows[0]["FUNDED_DATE"])
            };

            var schedule = OracleDb.Query(
                @"SELECT COUNT(*) AS ROWS_TOTAL, MIN(DUE_DATE) AS FIRST_DUE, MAX(DUE_DATE) AS LAST_DUE
                    FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id",
                new OracleParameter("id", loanId));
            facts.ScheduleRows = Convert.ToInt32(schedule.Rows[0]["ROWS_TOTAL"]);
            if (facts.ScheduleRows > 0)
            {
                facts.FirstDueDate = Convert.ToDateTime(schedule.Rows[0]["FIRST_DUE"]);
                facts.LastDueDate = Convert.ToDateTime(schedule.Rows[0]["LAST_DUE"]);

                var mid = OracleDb.Query(
                    "SELECT DUE_DATE FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id AND PERIOD_NO = :p",
                    new OracleParameter("id", loanId),
                    new OracleParameter("p", (facts.ScheduleRows + 1) / 2));
                facts.MidDueDate = Convert.ToDateTime(mid.Rows[0]["DUE_DATE"]);
            }
            return facts;
        }

        public static List<DateTime> PayoffAsOfDates(LoanFacts facts)
        {
            // Every as-of date is derived from pinned seed/fixture rows (funded date and
            // scheduled due dates) — never from the clock — so results are reproducible.
            var dates = new List<DateTime>
            {
                facts.FundedDate.AddDays(-1),   // before funding: negative accrual, clamped
                facts.FundedDate,               // on funding: zero accrual
                facts.FundedDate.AddDays(1)
            };

            if (facts.FirstDueDate.HasValue)
            {
                dates.Add(facts.FirstDueDate.Value.AddDays(-1)); // no due date reached yet
                dates.Add(facts.FirstDueDate.Value);             // exactly on the first due date
                dates.Add(facts.FirstDueDate.Value.AddDays(1));
                dates.Add(facts.MidDueDate.Value);
                dates.Add(facts.MidDueDate.Value.AddDays(17));
                dates.Add(facts.LastDueDate.Value.AddDays(-1));
                dates.Add(facts.LastDueDate.Value);               // maturity
                dates.Add(facts.LastDueDate.Value.AddDays(45));   // past maturity
            }
            else
            {
                dates.Add(facts.FundedDate.AddDays(30));
                dates.Add(facts.FundedDate.AddDays(365));
                dates.Add(facts.FundedDate.AddDays(400));
            }
            return dates;
        }
    }
}
