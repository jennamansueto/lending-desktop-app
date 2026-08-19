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
    /// Executes the legacy pricing/amortization business logic across a matrix of
    /// representative and edge-case inputs and records {ruleId, input, expectedOutput}
    /// golden records. These files are the behavioral contract that the migrated
    /// service layer must reproduce exactly.
    ///
    /// Usage: ParityCorpusGenerator.exe [outputDir]   (default: parity/golden)
    /// </summary>
    internal static class Program
    {
        private static void Main(string[] args)
        {
            // Reason strings embed formatted numbers (e.g. dti.ToString("0.000"));
            // pin the culture so the corpus is byte-identical on every machine.
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;

            string outDir = args.Length > 0 ? args[0] : Path.Combine("parity", "golden");
            Directory.CreateDirectory(outDir);

            WriteCorpus(outDir, "BR-PRC-001_base_rate.json", GenBaseRate());
            WriteCorpus(outDir, "BR-PRC-002_risk_spread.json", GenRiskSpread());
            WriteCorpus(outDir, "BR-PRC-003_ltv_adjustment.json", GenLtvAdjustment());
            WriteCorpus(outDir, "BR-PRC-004_relationship_discount.json", GenRelationshipDiscount());
            WriteCorpus(outDir, "BR-PRC-005_priced_rate.json", GenPricedRate());
            WriteCorpus(outDir, "BR-PRC-006_origination_fee.json", GenOriginationFee());
            WriteCorpus(outDir, "BR-AMT-001_monthly_payment.json", GenMonthlyPayment());
            WriteCorpus(outDir, "BR-AMT-002_amortization_schedule.json", GenSchedules());
            WriteCorpus(outDir, "BR-ELG-001_amount_limits.json", GenEligibilityAmountLimits());
            WriteCorpus(outDir, "BR-ELG-002_term_limits.json", GenEligibilityTermLimits());
            WriteCorpus(outDir, "BR-ELG-003_min_credit_score.json", GenEligibilityMinCreditScore());
            WriteCorpus(outDir, "BR-ELG-004_dti_cap.json", GenEligibilityDtiCap());
            WriteCorpus(outDir, "BR-ELG-005_ltv_cap.json", GenEligibilityLtvCap());
            WriteCorpus(outDir, "BR-ELG-006_years_in_business.json", GenEligibilityYearsInBusiness());

            Console.WriteLine("Parity corpus written to " + Path.GetFullPath(outDir));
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
            // Boundaries: LOC $350 floor near 46666/46667, EQUIP $500 floor near
            // 39999/40000/40001, TERM $500 floor near 49999/50000/50001, TERM
            // $25,000 cap near 2499999/2500000/2500001.
            decimal[] amounts = { 25000m, 39999m, 40000m, 40001m, 46666m, 46667m, 49999m, 50000m, 50001m, 100000m, 466666m, 2499999m, 2500000m, 2500001m, 5000000m };
            foreach (var p in Products)
                foreach (var a in amounts)
                    records.Add(new { ruleId = "BR-PRC-006", input = new { amount = a, productType = p }, expected = LoanCalculator.CalcOriginationFee(a, p) });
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
                            ruleId = "BR-AMT-001",
                            input = new { principal = a, annualRatePct = r, termMonths = t },
                            expected = LoanCalculator.MonthlyPayment(a, r, t)
                        });
            return records;
        }

        // ------------------------------------------------------------------
        // BR-ELG: eligibility decision corpus. Each record's input is a FULL
        // application; expected is the decision the legacy form would render.
        // Decisions are produced by EligibilityRules.Evaluate, a verbatim
        // replica of LoanApplicationForm.btnSubmit_Click (lines 82-147).
        // Checks run in a fixed order (amount, term, score, DTI, LTV, years in
        // business), so each boundary case below keeps every earlier check
        // passing to make sure the probed rule is the one that fires.
        // ------------------------------------------------------------------

        private static object ElgRecord(string ruleId, EligibilityRules.Application a)
        {
            return new
            {
                ruleId,
                input = new
                {
                    productType = a.ProductType,
                    amount = a.Amount,
                    termMonths = a.TermMonths,
                    annualIncome = a.AnnualIncome,
                    monthlyDebt = a.MonthlyDebt,
                    creditScore = a.CreditScore,
                    collateralValue = a.CollateralValue,
                    yearsInBusiness = a.YearsInBusiness
                },
                expected = EligibilityRules.Evaluate(a)
            };
        }

        // Baseline application that passes every check for the given product.
        private static EligibilityRules.Application ElgBaseline(string product)
        {
            return new EligibilityRules.Application
            {
                ProductType = product,
                Amount = 100000m,
                TermMonths = product == "LOC" ? 24 : 60,
                AnnualIncome = 240000m,
                MonthlyDebt = 1000m,
                CreditScore = 720,
                CollateralValue = 200000m,
                YearsInBusiness = 5
            };
        }

        private static List<object> GenEligibilityAmountLimits()
        {
            var records = new List<object>();
            // Boundaries: $25,000 minimum (amount < 25000 declines) and
            // $5,000,000 desk limit (amount > 5000000 declines).
            decimal[] amounts = { 24999.99m, 25000m, 25000.01m, 4999999.99m, 5000000m, 5000000.01m };
            foreach (var product in Products)
                foreach (var amount in amounts)
                {
                    var a = ElgBaseline(product);
                    a.Amount = amount;
                    // Keep DTI and LTV passing at $5M (even for LOC's short max
                    // term) so the amount rule is what decides.
                    a.AnnualIncome = 8400000m;
                    a.CollateralValue = 12500000m;
                    records.Add(ElgRecord("BR-ELG-001", a));
                }
            // Precedence: amount check fires first even when later checks would also fail.
            var multi = ElgBaseline("TERM");
            multi.Amount = 10000m;
            multi.CreditScore = 300;
            multi.CollateralValue = 0m;
            records.Add(ElgRecord("BR-ELG-001", multi));
            return records;
        }

        private static List<object> GenEligibilityTermLimits()
        {
            var records = new List<object>();
            // Max term is product-specific: EQUIP 84, TERM 120, LOC 36; min is 12 for all.
            var maxTerms = new Dictionary<string, int> { { "TERM", 120 }, { "LOC", 36 }, { "EQUIP", 84 } };
            foreach (var product in Products)
            {
                int max = maxTerms[product];
                int[] terms = { 11, 12, 13, max - 1, max, max + 1 };
                foreach (var term in terms)
                {
                    var a = ElgBaseline(product);
                    a.TermMonths = term;
                    // Short terms raise the estimated payment; keep DTI passing.
                    a.AnnualIncome = 480000m;
                    records.Add(ElgRecord("BR-ELG-002", a));
                }
            }
            return records;
        }

        private static List<object> GenEligibilityMinCreditScore()
        {
            var records = new List<object>();
            // Product minimums: TERM 640, LOC 660, EQUIP 620 (creditScore < min declines).
            var minScores = new Dictionary<string, int> { { "TERM", 640 }, { "LOC", 660 }, { "EQUIP", 620 } };
            foreach (var product in Products)
            {
                int min = minScores[product];
                int[] scores = { min - 1, min, min + 1, 850 };
                foreach (var score in scores)
                {
                    var a = ElgBaseline(product);
                    a.CreditScore = score;
                    records.Add(ElgRecord("BR-ELG-003", a));
                }
            }
            return records;
        }

        private static List<object> GenEligibilityDtiCap()
        {
            var records = new List<object>();
            // Caps: LOC 0.40, TERM/EQUIP 0.45; the check is strictly greater-than,
            // so DTI exactly at the cap is approved. Monthly debt is derived so the
            // resulting DTI lands exactly on, just under, and just over the cap.
            foreach (var product in Products)
            {
                decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
                var baseline = ElgBaseline(product);
                decimal estPayment = LoanCalculator.MonthlyPayment(
                    baseline.Amount, LoanCalculator.GetBaseRate(product), baseline.TermMonths);
                decimal monthlyIncome = baseline.AnnualIncome / 12m;
                decimal debtAtCap = maxDti * monthlyIncome - estPayment;
                decimal[] debts = { debtAtCap - 0.01m, debtAtCap, debtAtCap + 0.01m, debtAtCap + 1000m };
                foreach (var debt in debts)
                {
                    var a = ElgBaseline(product);
                    a.MonthlyDebt = debt;
                    records.Add(ElgRecord("BR-ELG-004", a));
                }
            }
            return records;
        }

        private static List<object> GenEligibilityLtvCap()
        {
            var records = new List<object>();
            // Caps: TERM 0.90, EQUIP 0.85, LOC 0.80; strictly greater-than, so LTV
            // exactly at the cap is approved. Collateral <= 0 declines outright.
            var maxLtvs = new Dictionary<string, decimal> { { "TERM", 0.90m }, { "LOC", 0.80m }, { "EQUIP", 0.85m } };
            foreach (var product in Products)
            {
                decimal maxLtv = maxLtvs[product];
                decimal amount = 100000m * maxLtv; // collateral 100000 puts LTV exactly at the cap
                decimal[] collaterals = { 100001m, 100000m, 99999m, 50000m };
                foreach (var collateral in collaterals)
                {
                    var a = ElgBaseline(product);
                    a.Amount = amount;
                    a.CollateralValue = collateral;
                    records.Add(ElgRecord("BR-ELG-005", a));
                }
                // Missing collateral (collateral <= 0).
                var zero = ElgBaseline(product);
                zero.CollateralValue = 0m;
                records.Add(ElgRecord("BR-ELG-005", zero));
                var negative = ElgBaseline(product);
                negative.CollateralValue = -1m;
                records.Add(ElgRecord("BR-ELG-005", negative));
            }
            return records;
        }

        private static List<object> GenEligibilityYearsInBusiness()
        {
            var records = new List<object>();
            // LOC requires >= 2 years in business; TERM/EQUIP have no such rule.
            foreach (var product in Products)
            {
                int[] years = { 0, 1, 2, 3 };
                foreach (var y in years)
                {
                    var a = ElgBaseline(product);
                    a.YearsInBusiness = y;
                    records.Add(ElgRecord("BR-ELG-006", a));
                }
            }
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
                    ruleId = "BR-AMT-002",
                    input = new { principal = c.principal, annualRatePct = c.rate, termMonths = c.term },
                    expected = LoanCalculator.BuildSchedule(c.principal, c.rate, c.term)
                });
            }
            return records;
        }
    }
}
