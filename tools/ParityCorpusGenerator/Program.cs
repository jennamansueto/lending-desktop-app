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
    /// edge-case inputs and records {ruleIds, input, expectedOutput} golden records.
    /// These files are the behavioral contract that the migrated service layer must
    /// reproduce exactly.
    ///
    /// Rule IDs are the canonical IDs of docs/business-rules.md. Each record lists
    /// every canonical rule the individual case exercises (see CanonicalRules), and
    /// each file name lists the canonical rules its case matrix is built to pin —
    /// ascending, contiguous runs written `first-last`, runs joined with `+`.
    ///
    /// Sources of truth exercised here:
    ///   * Core/LoanCalculator          — pricing + amortization (BR-PRC / BR-AMT)
    ///   * Forms/LoanApplicationForm    — intake/eligibility rules (BR-ELG)
    ///   * Forms/BorrowerLookupForm     — duplicated pre-qualification hints (BR-ELG)
    ///   * PKG_LENDING in Oracle        — servicing rules (BR-SVC)
    ///
    /// The eligibility rules live in WinForms code-behind and the servicing rules in
    /// the database, so those runs need a display (xvfb is fine) and the LENDING
    /// schema on localhost:1521/FREEPDB1. Nothing is re-derived here: values that the
    /// legacy code cannot be asked for are not recorded.
    ///
    /// Usage: ParityCorpusGenerator.exe [outputDir] [fixtureSql]
    ///        (defaults: parity/golden, parity/fixtures/parity_fixtures.sql)
    /// </summary>
    internal static class Program
    {
        private static void Main(string[] args)
        {
            string outDir = args.Length > 0 ? args[0] : Path.Combine("parity", "golden");
            string fixtureSql = args.Length > 1 ? args[1] : Path.Combine("parity", "fixtures", "parity_fixtures.sql");
            Directory.CreateDirectory(outDir);

            // The intake screen formats its approved-application text with the current
            // culture; pin it so the corpus is identical on every machine.
            var culture = new CultureInfo("en-US");
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;

            Console.WriteLine("Applying parity fixtures from " + fixtureSql);
            ServicingHarness.ApplyFixtures(fixtureSql);

            WriteCorpus(outDir, "BR-PRC-001_base_rate.json", GenBaseRate());
            WriteCorpus(outDir, "BR-PRC-002_risk_spread.json", GenRiskSpread());
            WriteCorpus(outDir, "BR-PRC-003_ltv_adjustment.json", GenLtvAdjustment());
            WriteCorpus(outDir, "BR-PRC-004_relationship_discount.json", GenRelationshipDiscount());
            WriteCorpus(outDir, "BR-PRC-005_priced_rate.json", GenPricedRate());
            WriteCorpus(outDir, "BR-PRC-006_origination_fee.json", GenOriginationFee());
            WriteCorpus(outDir, "BR-AMT-001_monthly_payment.json", GenMonthlyPayment());
            WriteCorpus(outDir, "BR-AMT-002+004_amortization_schedule.json", GenSchedules());

            WriteCorpus(outDir, "BR-ELG-001-002_amount_limits.json", EligibilityCorpus.AmountLimits());
            WriteCorpus(outDir, "BR-ELG-003_term_limits.json", EligibilityCorpus.TermLimits());
            WriteCorpus(outDir, "BR-ELG-004_minimum_credit_score.json", EligibilityCorpus.MinimumCreditScore());
            WriteCorpus(outDir, "BR-ELG-005-006_dti_cap.json", EligibilityCorpus.DtiCap());
            WriteCorpus(outDir, "BR-ELG-007_collateral_required.json", EligibilityCorpus.CollateralRequired());
            WriteCorpus(outDir, "BR-ELG-008_ltv_cap.json", EligibilityCorpus.LtvCap());
            WriteCorpus(outDir, "BR-ELG-009_years_in_business.json", EligibilityCorpus.YearsInBusiness());
            WriteCorpus(outDir, "BR-ELG-010_rule_precedence.json", EligibilityCorpus.RulePrecedence());
            WriteCorpus(outDir, "BR-ELG-011_approval_result.json", EligibilityCorpus.ApprovalResult());
            WriteCorpus(outDir, "BR-ELG-012_numeric_validation.json", EligibilityCorpus.NumericValidation());
            WriteCorpus(outDir, "BR-ELG-014_prequal_hint.json", EligibilityCorpus.PrequalHint());
            WriteCorpus(outDir, "BR-ELG-014_prequal_hint_divergence.json", EligibilityCorpus.PrequalDivergence());

            WriteCorpus(outDir, "BR-SVC-001-002_late_fee.json", ServicingCorpus.LateFee());
            WriteCorpus(outDir, "BR-SVC-003-007_payoff_quote_scheduled.json", ServicingCorpus.PayoffScheduledLoans());
            WriteCorpus(outDir, "BR-SVC-003-007_payoff_quote_no_schedule.json", ServicingCorpus.PayoffUnscheduledLoans());

            // The intake screen persists every application it approves; drop those rows
            // so a re-run starts from the same database state it did this time.
            int purged = ServicingHarness.PurgeGeneratedApplications();
            Console.WriteLine("  purged " + purged + " application row(s) inserted by approved cases");

            Console.WriteLine("Parity corpus written to " + Path.GetFullPath(outDir));

            // WinForms/ODP.NET background threads would otherwise outlive Main.
            Console.Out.Flush();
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
                records.Add(new { ruleIds = CanonicalRules.Set("BR-PRC-001"), input = new { productType = p }, expected = LoanCalculator.GetBaseRate(p) });
            return records;
        }

        private static List<object> GenRiskSpread()
        {
            var records = new List<object>();
            // Boundary values around every band edge.
            int[] scores = { 300, 550, 639, 640, 641, 679, 680, 681, 719, 720, 721, 759, 760, 761, 850 };
            foreach (var s in scores)
                records.Add(new { ruleIds = CanonicalRules.Set("BR-PRC-002"), input = new { creditScore = s }, expected = LoanCalculator.GetRiskSpread(s) });
            return records;
        }

        private static List<object> GenLtvAdjustment()
        {
            var records = new List<object>();
            decimal[] ltvs = { 0.10m, 0.59m, 0.60m, 0.61m, 0.74m, 0.75m, 0.76m, 0.84m, 0.85m, 0.86m, 0.95m, 1.00m };
            foreach (var l in ltvs)
                records.Add(new { ruleIds = CanonicalRules.Set("BR-PRC-003"), input = new { ltv = l }, expected = LoanCalculator.GetLtvAdjustment(l) });
            return records;
        }

        private static List<object> GenRelationshipDiscount()
        {
            var records = new List<object>();
            decimal[] balances = { 0m, 50000m, 99999.99m, 100000m, 100000.01m, 249999.99m, 250000m, 1000000m };
            foreach (var b in balances)
                records.Add(new { ruleIds = CanonicalRules.Set("BR-PRC-004"), input = new { depositBalance = b }, expected = LoanCalculator.GetRelationshipDiscount(b) });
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
                                ruleIds = CanonicalRules.Set("BR-PRC-005"),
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
                    records.Add(new { ruleIds = CanonicalRules.Set("BR-PRC-006"), input = new { amount = a, productType = p }, expected = LoanCalculator.CalcOriginationFee(a, p) });
            return records;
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
                            ruleIds = CanonicalRules.Set("BR-AMT-001"),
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
                new { principal = 50000m, rate = 0m, term = 36 }
            };
            foreach (var c in cases)
            {
                records.Add(new
                {
                    // Every schedule runs to its final period, so each record also pins
                    // the final-payment drift absorption (BR-AMT-004).
                    ruleIds = CanonicalRules.Set("BR-AMT-002", "BR-AMT-004"),
                    input = new { principal = c.principal, annualRatePct = c.rate, termMonths = c.term },
                    expected = LoanCalculator.BuildSchedule(c.principal, c.rate, c.term)
                });
            }
            return records;
        }
    }
}
