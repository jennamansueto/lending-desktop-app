using System;
using System.Collections.Generic;
using System.Globalization;
using Contoso.LendingDesk.Data;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Golden records for the servicing rules, which live in PL/SQL
    /// (database/plsql/pkg_lending.sql):
    ///   BR-SVC-001  PKG_LENDING.CALC_LATE_FEE
    ///   BR-SVC-002  PKG_LENDING.GET_PAYOFF_AMOUNT
    ///
    /// The values are captured by ACTUALLY CALLING the stored functions through
    /// Contoso.LendingDesk.Data.OracleDb against the Oracle container, so Oracle's
    /// own NUMBER arithmetic and ROUND() semantics are what get recorded. The PL/SQL
    /// is never reimplemented in C#.
    ///
    /// Requires: docker compose up -d && ./database/setup-db.sh
    /// (user lending/lending_pw_2014 on localhost:1521/FREEPDB1).
    /// </summary>
    internal static class Servicing
    {
        /// <summary>Database state every servicing record was generated against.</summary>
        internal const string DbState = "seeded database from database/setup-db.sh (schema.sql + plsql/pkg_lending.sql + seed/seed_data.sql + seed/generate_schedules.sql), unmodified";

        internal static List<object> GenerateLateFee()
        {
            var records = new List<object>();

            decimal[] amounts =
            {
                0m,          // 5% of nothing -> still floored at the $25 minimum
                100m,        // 5% = 5.00 -> minimum
                249.90m,     // 5% = 12.495 -> ROUND -> 12.50 -> minimum
                499.99m,     // 5% = 24.9995 -> ROUND -> 25.00 -> exactly the minimum
                500m,        // 5% = 25.00 -> exactly the minimum
                500.10m,     // 5% = 25.005 -> half-cent, ROUND half away from zero
                510m,        // 5% = 25.50 -> just above the minimum
                1000.10m,    // 5% = 50.005 -> half-cent
                1000.30m,    // 5% = 50.015 -> half-cent
                2999.90m,    // 5% = 149.995 -> half-cent landing on the cap
                2999.99m,    // 5% = 149.9995 -> ROUND -> 150.00 -> exactly the cap
                3000m,       // 5% = 150.00 -> exactly the cap
                3000.01m,    // 5% = 150.0005 -> above the cap
                3563.79m,    // seeded payment amount for loan 2
                6851.30m,    // seeded payment amount for loan 1
                10000m
            };
            int[] daysLate = { 0, 1, 9, 10, 11, 12, 30, 90 };

            foreach (var days in daysLate)
                foreach (var amt in amounts)
                    records.Add(new
                    {
                        ruleId = "BR-SVC-001",
                        dbState = DbState,
                        input = new { paymentAmount = amt, daysLate = days },
                        expected = new { lateFee = OracleDb.CalcLateFee(amt, days) }
                    });

            return records;
        }

        internal static List<object> GeneratePayoff()
        {
            // As-of dates per seeded loan: before the funded date, on the funded date,
            // between funding and the first due date, on the first due date, mid
            // schedule, on the final due date, and after the final due date.
            var cases = new[]
            {
                new { loanId = 1, dates = new[] { "2021-04-01", "2021-04-30", "2021-05-15", "2021-05-31", "2024-06-15", "2028-04-30", "2029-01-01" } },
                new { loanId = 2, dates = new[] { "2022-01-15", "2022-02-01", "2022-02-15", "2022-03-01", "2024-08-20", "2027-02-01", "2028-03-05" } },
                new { loanId = 3, dates = new[] { "2020-08-01", "2020-08-20", "2020-09-01", "2020-09-20", "2025-07-04", "2030-08-20", "2031-02-28" } },
                new { loanId = 4, dates = new[] { "2023-03-01", "2023-03-10", "2023-04-01", "2023-04-10", "2024-10-31", "2026-03-10", "2027-06-15" } },
                new { loanId = 5, dates = new[] { "2021-11-15", "2021-12-01", "2021-12-20", "2022-01-01", "2024-02-29", "2027-12-01", "2028-12-31" } }
            };

            var records = new List<object>();
            foreach (var c in cases)
                foreach (var iso in c.dates)
                {
                    var asOf = DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    records.Add(new
                    {
                        ruleId = "BR-SVC-002",
                        dbState = DbState,
                        input = new { loanId = c.loanId, asOf = iso },
                        expected = new { payoffAmount = OracleDb.GetPayoffAmount(c.loanId, asOf) }
                    });
                }

            return records;
        }
    }
}
