using System;
using System.Collections.Generic;
using System.Globalization;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Case matrices for the servicing rules that live in the database
    /// (PKG_LENDING). Every expected value is the value the stored function
    /// returned when executed against the LENDING schema.
    /// </summary>
    internal static class ServicingCorpus
    {
        private static string Iso(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// BR-SVC-001: late fee = 5% of the payment after a 10-day grace period,
        /// floored at $25 and capped at $150. Covers the grace-period day boundary
        /// (including a fractional day), both clamps at and either side of their exact
        /// trigger amounts, Oracle's half-up rounding, and the legacy behaviour for
        /// zero/negative payment amounts (the $25 floor still applies).
        /// </summary>
        public static List<object> LateFee()
        {
            decimal[] payments =
            {
                0m, -100m, 1m, 100m, 499.99m, 500m, 500.10m,
                1000.05m, 1000.10m, 2999.99m, 3000m, 3000.01m, 3000.20m, 5000m, 1000000m
            };
            decimal[] daysLate = { 0m, 1m, 9m, 10m, 10.5m, 11m, 12m, 30m, 365m, -5m };

            var records = new List<object>();
            foreach (var days in daysLate)
                foreach (var payment in payments)
                {
                    records.Add(new
                    {
                        ruleId = "BR-SVC-001",
                        input = new { paymentAmount = payment, daysLate = days },
                        expected = ServicingHarness.CalcLateFee(payment, days)
                    });
                }
            return records;
        }

        /// <summary>
        /// BR-SVC-002: payoff quote for loans that have a payment schedule —
        /// remaining principal at the last due date reached, plus actual/365 simple
        /// interest to the as-of date, plus every unpaid late fee on the loan.
        /// As-of dates are derived from the pinned funded/due dates of the seeded
        /// loans and cover the funding date, the first due date, mid-life, maturity
        /// and past maturity, each with its day-either-side boundary.
        /// </summary>
        public static List<object> PayoffScheduledLoans()
        {
            int[] loanIds = { 1, 2, 3, 4, 5 };
            var records = new List<object>();
            foreach (var loanId in loanIds)
            {
                var facts = ServicingHarness.GetLoanFacts(loanId);
                if (facts.ScheduleRows == 0)
                    throw new InvalidOperationException("Loan " + loanId + " has no payment schedule; run database/setup-db.sh.");

                foreach (var asOf in ServicingHarness.PayoffAsOfDates(facts))
                {
                    records.Add(new
                    {
                        ruleId = "BR-SVC-002",
                        input = new
                        {
                            loanId,
                            asOf = Iso(asOf),
                            loanState = LoanState(facts)
                        },
                        expected = ServicingHarness.GetPayoffAmount(loanId, asOf)
                    });
                }
            }
            return records;
        }

        /// <summary>
        /// BR-SVC-003: payoff quote fallback for loans with no PAYMENT_SCHEDULE rows —
        /// the balance falls back to the original principal and the accrual runs from
        /// the funded date, which also makes the negative-accrual clamp reachable
        /// (as-of before funding). Includes a 0% loan (zero accrual) and a loan whose
        /// unpaid late fees are added to the quote.
        /// </summary>
        public static List<object> PayoffUnscheduledLoans()
        {
            int[] loanIds = { 9001, 9002 };
            var records = new List<object>();
            foreach (var loanId in loanIds)
            {
                var facts = ServicingHarness.GetLoanFacts(loanId);
                if (facts.ScheduleRows != 0)
                    throw new InvalidOperationException("Fixture loan " + loanId + " must have no payment schedule.");

                foreach (var asOf in ServicingHarness.PayoffAsOfDates(facts))
                {
                    records.Add(new
                    {
                        ruleId = "BR-SVC-003",
                        input = new
                        {
                            loanId,
                            asOf = Iso(asOf),
                            loanState = LoanState(facts)
                        },
                        expected = ServicingHarness.GetPayoffAmount(loanId, asOf)
                    });
                }
            }
            return records;
        }

        /// <summary>The pinned database state each payoff result depends on.</summary>
        private static object LoanState(ServicingHarness.LoanFacts facts)
        {
            return new
            {
                principal = facts.Principal,
                annualRate = facts.AnnualRate,
                termMonths = facts.TermMonths,
                fundedDate = Iso(facts.FundedDate),
                scheduleRows = facts.ScheduleRows,
                firstDueDate = facts.FirstDueDate.HasValue ? Iso(facts.FirstDueDate.Value) : null,
                lastDueDate = facts.LastDueDate.HasValue ? Iso(facts.LastDueDate.Value) : null
            };
        }
    }
}
