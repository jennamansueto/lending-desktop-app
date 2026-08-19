using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Contoso.LendingDesk.Core;
using Newtonsoft.Json;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Executes the legacy business logic across a matrix of representative and
    /// edge-case inputs and records {ruleId, input, expectedOutput} golden records.
    /// These files are the behavioral contract that the migrated service layer must
    /// reproduce exactly.
    ///
    /// Pricing/amortization rules run the Core.LoanCalculator code the WinForms
    /// client calls; eligibility and pre-qualification run verbatim mirrors of the
    /// form code-behind (see EligibilityRules / PrequalRules); servicing rules call
    /// the PL/SQL stored functions in the seeded Oracle schema. No expected value is
    /// hand-derived.
    ///
    /// Usage: ParityCorpusGenerator.exe [outputDir]   (default: parity/golden)
    /// Requires the seeded database (docker compose up -d; ./database/setup-db.sh)
    /// for the BR-SVC files.
    /// </summary>
    internal static class Program
    {
        private static void Main(string[] args)
        {
            // The legacy client runs on en-US Windows desktops, so the currency and
            // decimal formats baked into the user-visible result strings are en-US.
            // Pinning the culture keeps the corpus byte-identical on any host.
            var culture = new CultureInfo("en-US");
            Thread.CurrentThread.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;

            string outDir = args.Length > 0 ? args[0] : Path.Combine("parity", "golden");
            Directory.CreateDirectory(outDir);

            WriteCorpus(outDir, "BR-PRC-001_base_rate.json", GenBaseRate());
            WriteCorpus(outDir, "BR-PRC-002_risk_spread.json", GenRiskSpread());
            WriteCorpus(outDir, "BR-PRC-003_ltv_adjustment.json", GenLtvAdjustment());
            WriteCorpus(outDir, "BR-PRC-004_relationship_discount.json", GenRelationshipDiscount());
            WriteCorpus(outDir, "BR-PRC-005_priced_rate.json", GenPricedRate());
            WriteCorpus(outDir, "BR-PRC-006_origination_fee.json", GenOriginationFee());
            WriteCorpus(outDir, "BR-PRC-007_unknown_product_type.json", GenUnknownProductType());
            WriteCorpus(outDir, "BR-AMT-001_monthly_payment.json", GenMonthlyPayment());
            WriteCorpus(outDir, "BR-AMT-002_amortization_schedule.json", GenSchedules());
            WriteCorpus(outDir, "BR-AMT-003_non_positive_term.json", GenNonPositiveTerm());

            WriteCorpus(outDir, "BR-ELG-001_amount_minimum.json", EligibilityCorpus.AmountMinimum());
            WriteCorpus(outDir, "BR-ELG-002_amount_desk_maximum.json", EligibilityCorpus.AmountDeskMaximum());
            WriteCorpus(outDir, "BR-ELG-003_term_limits_by_product.json", EligibilityCorpus.TermLimits());
            WriteCorpus(outDir, "BR-ELG-004_minimum_credit_score_by_product.json", EligibilityCorpus.MinimumCreditScore());
            WriteCorpus(outDir, "BR-ELG-005_dti_cap.json", EligibilityCorpus.DtiCap());
            WriteCorpus(outDir, "BR-ELG-006_collateral_value_required.json", EligibilityCorpus.CollateralRequired());
            WriteCorpus(outDir, "BR-ELG-007_ltv_cap_by_product.json", EligibilityCorpus.LtvCap());
            WriteCorpus(outDir, "BR-ELG-008_loc_minimum_years_in_business.json", EligibilityCorpus.YearsInBusiness());
            WriteCorpus(outDir, "BR-ELG-009_eligibility_decision.json", EligibilityCorpus.Decision());
            WriteCorpus(outDir, "BR-ELG-010_approved_application_persistence.json", PersistenceCorpus.ApprovedApplicationPersistence());
            WriteCorpus(outDir, "BR-PQL-001_prequalification_hint.json", EligibilityCorpus.PrequalificationHint());

            // These three run SQL / PL-SQL against the seeded Oracle schema.
            WriteCorpus(outDir, "BR-PQL-002_borrower_search.json", BorrowerSearchCorpus.Search());
            WriteCorpus(outDir, "BR-SVC-001_late_fee.json", ServicingCorpus.LateFee());
            WriteCorpus(outDir, "BR-SVC-002_payoff_quote.json", ServicingCorpus.PayoffQuote());

            Console.WriteLine("Parity corpus written to " + Path.GetFullPath(outDir));
            Console.Out.Flush();

            // The Oracle managed driver leaves a pool-manager thread behind that mono
            // cannot join at shutdown (it throws ExecutionEngineException after Main
            // returns), which would otherwise poison the exit code.
            Environment.Exit(0);
        }

        private static void WriteCorpus(string dir, string file, object records)
        {
            File.WriteAllText(Path.Combine(dir, file),
                JsonConvert.SerializeObject(records, Formatting.Indented));
            Console.WriteLine("  wrote " + file);
        }


        private static readonly string[] Products = { "TERM", "LOC", "EQUIP" };

        private static List<object> GenBaseRate()
        {
            var records = new List<object>();
            foreach (var p in Products)
                records.Add(new { ruleId = "BR-PRC-001", input = new { productType = p }, expected = LoanCalculator.GetBaseRate(p) });
            return records;
        }

        private static List<object> GenRiskSpread()
        {
            var records = new List<object>();
            // Boundary values around every band edge.
            int[] scores = { 300, 550, 639, 640, 641, 679, 680, 681, 719, 720, 721, 759, 760, 761, 850 };
            foreach (var s in scores)
                records.Add(new { ruleId = "BR-PRC-002", input = new { creditScore = s }, expected = LoanCalculator.GetRiskSpread(s) });
            return records;
        }

        private static List<object> GenLtvAdjustment()
        {
            var records = new List<object>();
            decimal[] ltvs = { 0.10m, 0.59m, 0.60m, 0.61m, 0.74m, 0.75m, 0.76m, 0.84m, 0.85m, 0.86m, 0.95m, 1.00m };
            foreach (var l in ltvs)
                records.Add(new { ruleId = "BR-PRC-003", input = new { ltv = l }, expected = LoanCalculator.GetLtvAdjustment(l) });
            return records;
        }

        private static List<object> GenRelationshipDiscount()
        {
            var records = new List<object>();
            decimal[] balances = { 0m, 50000m, 99999.99m, 100000m, 100000.01m, 249999.99m, 250000m, 1000000m };
            foreach (var b in balances)
                records.Add(new { ruleId = "BR-PRC-004", input = new { depositBalance = b }, expected = LoanCalculator.GetRelationshipDiscount(b) });
            return records;
        }

        private static List<object> GenPricedRate()
        {
            var records = new List<object>();
            int[] scores = { 600, 640, 680, 720, 760 };
            decimal[] ltvs = { 0.50m, 0.70m, 0.80m, 0.90m };
            decimal[] deposits = { 0m, 150000m, 300000m };
            foreach (var p in Products)
                foreach (var s in scores)
                    foreach (var l in ltvs)
                        foreach (var d in deposits)
                            records.Add(new
                            {
                                ruleId = "BR-PRC-005",
                                input = new { productType = p, creditScore = s, ltv = l, depositBalance = d },
                                expected = LoanCalculator.PriceRate(p, s, l, d)
                            });
            return records;
        }

        private static List<object> GenOriginationFee()
        {
            var records = new List<object>();
            decimal[] amounts = { 25000m, 46666m, 46667m, 50000m, 100000m, 466666m, 2499999m, 2500000m, 2500001m, 5000000m };
            foreach (var p in Products)
                foreach (var a in amounts)
                    records.Add(new { ruleId = "BR-PRC-006", input = new { amount = a, productType = p }, expected = LoanCalculator.CalcOriginationFee(a, p) });
            return records;
        }

        /// <summary>
        /// BR-PRC-007 — every entry point that rejects an unknown product string.
        /// The exception type and message come from actually calling the legacy
        /// method and catching what it throws.
        /// </summary>
        private static List<object> GenUnknownProductType()
        {
            var records = new List<object>();
            // Exact-case matching, so the lower-case and mixed-case spellings of the
            // three real products are rejected too.
            string[] bad = { "XYZ", "", " ", "term", "Term", "TERM ", "LOC1", "LINE_OF_CREDIT" };

            foreach (var p in bad)
            {
                records.Add(new
                {
                    ruleId = "BR-PRC-007",
                    description = "GetBaseRate rejects product '" + p + "'",
                    input = new { entryPoint = "LoanCalculator.GetBaseRate", productType = p },
                    expectedError = Capture(() => LoanCalculator.GetBaseRate(p)),
                    sourceRef = "src/LendingDesk/Core/LoanCalculator.cs:24"
                });
                records.Add(new
                {
                    ruleId = "BR-PRC-007",
                    description = "CalcOriginationFee rejects product '" + p + "'",
                    input = new { entryPoint = "LoanCalculator.CalcOriginationFee", amount = 100000m, productType = p },
                    expectedError = Capture(() => LoanCalculator.CalcOriginationFee(100000m, p)),
                    sourceRef = "src/LendingDesk/Core/LoanCalculator.cs:82"
                });
            }
            return records;
        }

        /// <summary>BR-AMT-003 — non-positive term rejection, thrown before any branch.</summary>
        private static List<object> GenNonPositiveTerm()
        {
            var records = new List<object>();
            int[] terms = { 0, -1, -12, int.MinValue };
            decimal[] rates = { 0m, 6.50m };   // the guard precedes the zero-rate branch
            foreach (var t in terms)
                foreach (var r in rates)
                    records.Add(new
                    {
                        ruleId = "BR-AMT-003",
                        description = "MonthlyPayment rejects termMonths " + t + " at " + r.ToString("0.00") + "%",
                        input = new { principal = 100000m, annualRatePct = r, termMonths = t },
                        expectedError = Capture(() => LoanCalculator.MonthlyPayment(100000m, r, t)),
                        sourceRef = "src/LendingDesk/Core/LoanCalculator.cs:89"
                    });

            // BuildSchedule delegates to MonthlyPayment, so the same guard fires there.
            foreach (var t in terms)
                records.Add(new
                {
                    ruleId = "BR-AMT-003",
                    description = "BuildSchedule propagates the rejection of termMonths " + t,
                    input = new { principal = 100000m, annualRatePct = 6.50m, termMonths = t },
                    expectedError = Capture(() => LoanCalculator.BuildSchedule(100000m, 6.50m, t)),
                    sourceRef = "src/LendingDesk/Core/LoanCalculator.cs:89"
                });
            return records;
        }

        /// <summary>
        /// Executes the legacy call and records the exception it actually threw. A
        /// call that does not throw is a defect in the case matrix, not a golden
        /// record, so it fails the run loudly.
        /// </summary>
        private static object Capture(Action call)
        {
            try
            {
                call();
            }
            catch (Exception ex)
            {
                return new { type = ex.GetType().FullName, message = ex.Message };
            }
            throw new InvalidOperationException("expected the legacy call to throw, but it returned");
        }

        private static List<object> GenMonthlyPayment()
        {
            var records = new List<object>();
            decimal[] amounts = { 25000m, 100000m, 450000m, 1234567.89m, 5000000m };
            decimal[] rates = { 0m, 4.00m, 6.50m, 7.77m, 12.50m };
            int[] terms = { 12, 36, 60, 84, 120 };
            foreach (var a in amounts)
                foreach (var r in rates)
                    foreach (var t in terms)
                        records.Add(new
                        {
                            ruleId = "BR-AMT-001",
                            input = new { principal = a, annualRatePct = r, termMonths = t },
                            expected = LoanCalculator.MonthlyPayment(a, r, t)
                        });
            return records;
        }

        private static List<object> GenSchedules()
        {
            var records = new List<object>();
            var cases = new[]
            {
                new { principal = 100000m, rate = 6.50m, term = 60 },
                new { principal = 450000m, rate = 7.25m, term = 84 },
                new { principal = 25000m, rate = 12.50m, term = 12 },
                new { principal = 820000m, rate = 6.35m, term = 120 },
                new { principal = 50000m, rate = 0m, term = 36 },

                // principalPortion >= balance before the final period
                // (LoanCalculator.cs:114) — the early-termination branch. It needs the
                // accumulated away-from-zero payment rounding to exceed one payment,
                // which only happens on principals small relative to the term; found
                // by scanning the real BuildSchedule, not by hand derivation.
                new { principal = 0.55m, rate = 0m, term = 12 },     // ends at period 11
                new { principal = 0.65m, rate = 4.00m, term = 12 },  // ends at period 11
                new { principal = 1.15m, rate = 0m, term = 24 },     // ends at period 23
                new { principal = 0.60m, rate = 4.00m, term = 24 },  // ends at period 20
                new { principal = 0.70m, rate = 0m, term = 36 },     // ends at period 35
                new { principal = 0.65m, rate = 6.50m, term = 36 }
            };
            foreach (var c in cases)
            {
                records.Add(new
                {
                    ruleId = "BR-AMT-002",
                    input = new { principal = c.principal, annualRatePct = c.rate, termMonths = c.term },
                    expected = LoanCalculator.BuildSchedule(c.principal, c.rate, c.term)
                });
            }
            return records;
        }
    }
}
