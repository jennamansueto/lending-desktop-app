using System;
using System.Collections.Generic;
using System.Globalization;
using Contoso.LendingDesk.Core;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Golden records for the eligibility rules BR-ELG-001..009.
    ///
    /// The rules live in UI code-behind (LoanApplicationForm.btnSubmit_Click), so the
    /// decision logic is reproduced here statement-for-statement from that handler:
    /// same order, same operators, same rounding, same string formats. The handler is
    /// not modified. Any divergence between Evaluate() below and the handler is a bug
    /// in this generator, not a rule change.
    ///
    /// Culture: the handler formats with the ambient UI culture; the desk runs en-US,
    /// so every record here is produced under CultureInfo("en-US") (recorded on each
    /// record in the "culture" field). That is what makes ToString("C2") render as
    /// "$1,234.56".
    /// </summary>
    internal static class Eligibility
    {
        internal const string Culture = "en-US";

        private sealed class Outcome
        {
            public string decision;
            public string declineReason;
            public string firedRuleId;
            public decimal? dti;
            public decimal? ltv;
            public decimal? estimatedPayment;
            public string resultText;
        }

        private sealed class Case
        {
            public string product;
            public decimal amount;
            public int termMonths;
            public decimal annualIncome;
            public decimal monthlyDebt;
            public int creditScore;
            public decimal collateral;
            public int yearsInBusiness;

            public Case With(
                string product = null,
                decimal? amount = null,
                int? termMonths = null,
                decimal? annualIncome = null,
                decimal? monthlyDebt = null,
                int? creditScore = null,
                decimal? collateral = null,
                int? yearsInBusiness = null)
            {
                return new Case
                {
                    product = product ?? this.product,
                    amount = amount ?? this.amount,
                    termMonths = termMonths ?? this.termMonths,
                    annualIncome = annualIncome ?? this.annualIncome,
                    monthlyDebt = monthlyDebt ?? this.monthlyDebt,
                    creditScore = creditScore ?? this.creditScore,
                    collateral = collateral ?? this.collateral,
                    yearsInBusiness = yearsInBusiness ?? this.yearsInBusiness
                };
            }
        }

        // Baselines that clear every rule by a wide margin, so a single varied field
        // isolates the rule under test.
        private static Case Base(string product)
        {
            return new Case
            {
                product = product,
                amount = 100000m,
                termMonths = product == "LOC" ? 36 : 60,
                annualIncome = 1200000m,
                monthlyDebt = 0m,
                creditScore = 800,
                collateral = 1000000m,
                yearsInBusiness = 10
            };
        }

        private static readonly string[] Products = { "TERM", "LOC", "EQUIP" };

        // ------------------------------------------------------------------
        // Verbatim transcription of LoanApplicationForm.btnSubmit_Click.
        // ------------------------------------------------------------------
        private static Outcome Evaluate(Case c)
        {
            string product = c.product;
            decimal amount = c.amount;
            int termMonths = c.termMonths;
            decimal annualIncome = c.annualIncome;
            decimal monthlyDebt = c.monthlyDebt;
            int creditScore = c.creditScore;
            decimal collateral = c.collateral;
            int yearsInBusiness = c.yearsInBusiness;

            // ---- Amount limits ----
            if (amount < 25000m)
            {
                return Reject("BR-ELG-001", "Loan amount below $25,000 minimum.");
            }
            if (amount > 5000000m)
            {
                return Reject("BR-ELG-002", "Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.");
            }

            // ---- Term limits ----
            int maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36);
            if (termMonths < 12 || termMonths > maxTerm)
            {
                return Reject("BR-ELG-003", "Term must be between 12 and " + maxTerm + " months for product " + product + ".");
            }

            // ---- Minimum credit score by product ----
            int minScore = 640;
            if (product == "LOC") minScore = 660;
            if (product == "EQUIP") minScore = 620;
            if (creditScore < minScore)
            {
                return Reject("BR-ELG-004", "Credit score " + creditScore + " below product minimum of " + minScore + ".");
            }

            // ---- Debt-to-income ----
            decimal estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), termMonths);
            decimal dti = (monthlyDebt + estPayment) / (annualIncome / 12m);
            decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
            if (dti > maxDti)
            {
                return Reject("BR-ELG-005", "DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + ".",
                    dti, null, estPayment);
            }

            // ---- Loan-to-value ----
            if (collateral <= 0m)
            {
                return Reject("BR-ELG-006", "Collateral value required.", dti, null, estPayment);
            }
            decimal ltv = amount / collateral;
            decimal maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
            if (ltv > maxLtv)
            {
                return Reject("BR-ELG-007", "LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + ".",
                    dti, ltv, estPayment);
            }

            // ---- Operating history (LOC only) ----
            if (product == "LOC" && yearsInBusiness < 2)
            {
                return Reject("BR-ELG-008", "Lines of credit require at least 2 years in business.", dti, ltv, estPayment);
            }

            string approvedText = "APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") +
                                  "   LTV: " + ltv.ToString("0.000") +
                                  "\nEst. payment at base rate: " + estPayment.ToString("C2");
            return new Outcome
            {
                decision = "APPROVED",
                declineReason = null,
                firedRuleId = "BR-ELG-009",
                dti = dti,
                ltv = ltv,
                estimatedPayment = estPayment,
                resultText = approvedText
            };
        }

        private static Outcome Reject(string ruleId, string reason,
            decimal? dti = null, decimal? ltv = null, decimal? estPayment = null)
        {
            return new Outcome
            {
                decision = "DECLINED",
                declineReason = reason,
                firedRuleId = ruleId,
                dti = dti,
                ltv = ltv,
                estimatedPayment = estPayment,
                resultText = "DECLINED\n" + reason
            };
        }

        // ------------------------------------------------------------------
        // Case matrices
        // ------------------------------------------------------------------
        internal static Dictionary<string, List<object>> Generate()
        {
            var previous = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo(Culture);
            try
            {
                var byRule = new Dictionary<string, List<object>>
                {
                    { "BR-ELG-001", Records("BR-ELG-001", AmountMinimumCases()) },
                    { "BR-ELG-002", Records("BR-ELG-002", AmountMaximumCases()) },
                    { "BR-ELG-003", Records("BR-ELG-003", TermCases()) },
                    { "BR-ELG-004", Records("BR-ELG-004", CreditScoreCases()) },
                    { "BR-ELG-005", Records("BR-ELG-005", DtiCases()) },
                    { "BR-ELG-006", Records("BR-ELG-006", CollateralCases()) },
                    { "BR-ELG-007", Records("BR-ELG-007", LtvCases()) },
                    { "BR-ELG-008", Records("BR-ELG-008", YearsInBusinessCases()) },
                    { "BR-ELG-009", Records("BR-ELG-009", ApprovalCases()) }
                };
                return byRule;
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        private static List<object> Records(string ruleId, List<Case> cases)
        {
            var records = new List<object>();
            foreach (var c in cases)
            {
                var o = Evaluate(c);
                records.Add(new
                {
                    ruleId = ruleId,
                    culture = Culture,
                    input = new
                    {
                        productType = c.product,
                        amount = c.amount,
                        termMonths = c.termMonths,
                        annualIncome = c.annualIncome,
                        monthlyDebt = c.monthlyDebt,
                        creditScore = c.creditScore,
                        collateralValue = c.collateral,
                        yearsInBusiness = c.yearsInBusiness
                    },
                    expected = new
                    {
                        decision = o.decision,
                        declineReason = o.declineReason,
                        firedRuleId = o.firedRuleId,
                        dti = o.dti,
                        ltv = o.ltv,
                        estimatedPayment = o.estimatedPayment,
                        resultText = o.resultText
                    }
                });
            }
            return records;
        }

        private static List<Case> AmountMinimumCases()
        {
            var cases = new List<Case>();
            decimal[] amounts = { 0m, 1m, 24999.99m, 25000m, 25000.01m, 30000m };
            foreach (var p in Products)
                foreach (var a in amounts)
                    cases.Add(Base(p).With(amount: a));

            // Multiple rules would fail (bad term, bad score, no collateral):
            // BR-ELG-001 must still be the one that fires.
            foreach (var p in Products)
                cases.Add(Base(p).With(amount: 10000m, termMonths: 999, creditScore: 300, collateral: 0m, yearsInBusiness: 0));
            return cases;
        }

        private static List<Case> AmountMaximumCases()
        {
            var cases = new List<Case>();
            // Headroom so only the amount rule can fire at the boundary.
            Case Wide(string p) => Base(p).With(
                termMonths: p == "LOC" ? 36 : 60,
                annualIncome: 12000000m,
                collateral: 10000000m);

            decimal[] amounts = { 4999999.99m, 5000000m, 5000000.01m, 9000000m };
            foreach (var p in Products)
                foreach (var a in amounts)
                    cases.Add(Wide(p).With(amount: a));

            foreach (var p in Products)
                cases.Add(Wide(p).With(amount: 6000000m, termMonths: 999, creditScore: 300, collateral: 0m, yearsInBusiness: 0));
            return cases;
        }

        private static List<Case> TermCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
            {
                int maxTerm = p == "EQUIP" ? 84 : (p == "TERM" ? 120 : 36);
                var terms = new List<int> { 0, 1, 11, 12, 13, maxTerm - 1, maxTerm, maxTerm + 1, maxTerm + 100 };
                foreach (var t in terms)
                    cases.Add(Base(p).With(termMonths: t));

                // Term and credit score both fail -> term ordering pinned.
                cases.Add(Base(p).With(termMonths: maxTerm + 1, creditScore: 300, collateral: 0m, yearsInBusiness: 0));
            }
            return cases;
        }

        private static List<Case> CreditScoreCases()
        {
            var cases = new List<Case>();
            int[] scores = { 300, 619, 620, 621, 639, 640, 641, 659, 660, 661, 700, 850 };
            foreach (var p in Products)
                foreach (var s in scores)
                    cases.Add(Base(p).With(creditScore: s));

            // Score, DTI, collateral and LTV would all fail -> score fires first.
            foreach (var p in Products)
                cases.Add(Base(p).With(creditScore: 300, annualIncome: 12000m, monthlyDebt: 5000m, collateral: 0m, yearsInBusiness: 0));
            return cases;
        }

        private static List<Case> DtiCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
            {
                var b = Base(p).With(annualIncome: 120000m); // $10,000 / month
                decimal payment = LoanCalculator.MonthlyPayment(b.amount, LoanCalculator.GetBaseRate(p), b.termMonths);
                decimal maxDti = p == "LOC" ? 0.40m : 0.45m;
                decimal debtAtCap = maxDti * (b.annualIncome / 12m) - payment;

                foreach (var d in new[] { 0m, debtAtCap - 100m, debtAtCap - 0.01m, debtAtCap, debtAtCap + 0.01m, debtAtCap + 100m })
                    cases.Add(b.With(monthlyDebt: d));

                // Income variation around the same cap.
                cases.Add(b.With(monthlyDebt: 2000m, annualIncome: 24000m));
                cases.Add(b.With(monthlyDebt: 0m, annualIncome: 12m));

                // DTI and collateral/LTV both fail -> DTI fires first.
                cases.Add(b.With(monthlyDebt: debtAtCap + 1000m, collateral: 0m, yearsInBusiness: 0));
            }
            return cases;
        }

        private static List<Case> CollateralCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
            {
                foreach (var col in new[] { -1000m, -0.01m, 0m, 0.01m, 1m, 1000000m })
                    cases.Add(Base(p).With(collateral: col));

                // Zero collateral together with a LOC history failure: collateral first.
                cases.Add(Base(p).With(collateral: 0m, yearsInBusiness: 0));
            }
            return cases;
        }

        private static List<Case> LtvCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
            {
                decimal maxLtv = p == "TERM" ? 0.90m : (p == "EQUIP" ? 0.85m : 0.80m);
                // Amount chosen so that ltv lands exactly on the cap at collateral 100,000.
                decimal amount = maxLtv * 100000m;
                foreach (var col in new[] { 50000m, 99999.99m, 100000m, 100000.01m, 200000m })
                    cases.Add(Base(p).With(amount: amount, collateral: col));

                // Non-terminating quotient: ltv prints as the cap but compares above it.
                cases.Add(Base(p).With(amount: 100000m, collateral: 100000m / maxLtv));

                // LTV and (for LOC) years in business both fail -> LTV fires first.
                cases.Add(Base(p).With(amount: amount, collateral: 50000m, yearsInBusiness: 0));
            }
            return cases;
        }

        private static List<Case> YearsInBusinessCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
                foreach (var y in new[] { 0, 1, 2, 3, 25 })
                    cases.Add(Base(p).With(yearsInBusiness: y));
            return cases;
        }

        private static List<Case> ApprovalCases()
        {
            var cases = new List<Case>();
            foreach (var p in Products)
            {
                int maxTerm = p == "EQUIP" ? 84 : (p == "TERM" ? 120 : 36);
                int minScore = p == "LOC" ? 660 : (p == "EQUIP" ? 620 : 640);
                decimal maxLtv = p == "TERM" ? 0.90m : (p == "EQUIP" ? 0.85m : 0.80m);

                cases.Add(Base(p));
                cases.Add(Base(p).With(amount: 25000m, termMonths: 12));
                cases.Add(Base(p).With(amount: 5000000m, termMonths: maxTerm, annualIncome: 12000000m, collateral: 10000000m));
                cases.Add(Base(p).With(creditScore: minScore));
                cases.Add(Base(p).With(termMonths: maxTerm));
                cases.Add(Base(p).With(amount: maxLtv * 100000m, collateral: 100000m)); // LTV exactly at cap

                // DTI exactly at the cap.
                var atCap = Base(p).With(annualIncome: 120000m);
                decimal payment = LoanCalculator.MonthlyPayment(atCap.amount, LoanCalculator.GetBaseRate(p), atCap.termMonths);
                decimal maxDti = p == "LOC" ? 0.40m : 0.45m;
                cases.Add(atCap.With(monthlyDebt: maxDti * (atCap.annualIncome / 12m) - payment));

                // Thousands separators and a repeating DTI quotient in the label text.
                cases.Add(Base(p).With(amount: 1234567.89m, annualIncome: 3000000m, collateral: 2000000m));
                cases.Add(Base(p).With(amount: 100000m, annualIncome: 700000m, monthlyDebt: 3333.33m));
            }
            return cases;
        }
    }
}
