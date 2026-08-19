using System;
using System.Collections.Generic;
using Contoso.LendingDesk.Core;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Case matrices for BR-ELG-001..BR-ELG-009 and BR-PQL-001. Every expected
    /// value is produced by executing <see cref="EligibilityRules"/> (the verbatim
    /// mirror of <c>LoanApplicationForm.btnSubmit_Click</c>) or
    /// <see cref="PrequalRules"/> (the verbatim mirror of
    /// <c>BorrowerLookupForm.grid_SelectionChanged</c>) — never hand-derived.
    /// </summary>
    internal static class EligibilityCorpus
    {
        private static readonly string[] Products = { "TERM", "LOC", "EQUIP" };

        /// <summary>
        /// Application that satisfies every rule with margin, so that overriding a
        /// single field isolates the rule under test. LOC terms cap at 36 months.
        /// </summary>
        private static EligibilityInput Wide(string product)
        {
            return new EligibilityInput
            {
                Product = product,
                Amount = 100000m,
                TermMonths = product == "LOC" ? 24 : 60,
                AnnualIncome = 20000000m,
                MonthlyDebt = 0m,
                CreditScore = 800,
                CollateralValue = 10000000m,
                YearsInBusiness = 20
            };
        }

        /// <summary>Realistic approvable application per product.</summary>
        private static EligibilityInput Typical(string product)
        {
            return new EligibilityInput
            {
                Product = product,
                Amount = 100000m,
                TermMonths = product == "LOC" ? 24 : 60,
                AnnualIncome = 600000m,
                MonthlyDebt = 5000m,
                CreditScore = 700,
                CollateralValue = 200000m,
                YearsInBusiness = 5
            };
        }

        private static object Record(string ruleId, string sourceRef, string description, EligibilityInput input)
        {
            EligibilityResult result = EligibilityRules.Evaluate(input);
            return new
            {
                ruleId,
                description,
                input = input.ToRecordInput(),
                expected = result.ToRecordExpected(),
                sourceRef
            };
        }

        // ---------------- BR-ELG-001 amount minimum ($25,000) ----------------
        public static List<object> AmountMinimum()
        {
            var records = new List<object>();
            decimal[] amounts = { 0m, 1000m, 24999.99m, 25000m, 25000.01m, 100000m };
            foreach (var product in Products)
                foreach (var amount in amounts)
                {
                    var input = Wide(product);
                    input.Amount = amount;
                    records.Add(Record("BR-ELG-001", EligibilityRules.RefAmountMin,
                        product + " amount " + amount.ToString("0.00"), input));
                }
            return records;
        }

        // ---------------- BR-ELG-002 desk maximum ($5,000,000) ----------------
        public static List<object> AmountDeskMaximum()
        {
            var records = new List<object>();
            decimal[] amounts = { 4999999.99m, 5000000m, 5000000.01m, 6000000m };
            foreach (var product in Products)
                foreach (var amount in amounts)
                {
                    var input = Wide(product);
                    input.Amount = amount;
                    // Keep LTV inside every product cap at the desk maximum.
                    input.CollateralValue = 20000000m;
                    records.Add(Record("BR-ELG-002", EligibilityRules.RefAmountMax,
                        product + " amount " + amount.ToString("0.00"), input));
                }
            return records;
        }

        // ---------------- BR-ELG-003 term limits by product ----------------
        public static List<object> TermLimits()
        {
            var records = new List<object>();
            int[] terms = { 0, 1, 11, 12, 13, 35, 36, 37, 83, 84, 85, 119, 120, 121, 240 };
            foreach (var product in Products)
                foreach (var term in terms)
                {
                    var input = Wide(product);
                    input.TermMonths = term;
                    records.Add(Record("BR-ELG-003", EligibilityRules.RefTerm,
                        product + " term " + term, input));
                }
            return records;
        }

        // ---------------- BR-ELG-004 minimum credit score by product ----------------
        public static List<object> MinimumCreditScore()
        {
            var records = new List<object>();
            int[] scores = { 300, 600, 619, 620, 621, 639, 640, 641, 659, 660, 661, 700, 850 };
            foreach (var product in Products)
                foreach (var score in scores)
                {
                    var input = Wide(product);
                    input.CreditScore = score;
                    records.Add(Record("BR-ELG-004", EligibilityRules.RefScore,
                        product + " score " + score, input));
                }
            return records;
        }

        // ---------------- BR-ELG-005 DTI cap ----------------
        public static List<object> DtiCap()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                var template = Wide(product);
                template.AnnualIncome = 600000m;          // $50,000 / month
                template.CollateralValue = 200000m;       // LTV 0.500, inside every cap
                decimal cap = product == "LOC" ? 0.40m : 0.45m;
                decimal monthlyIncome = template.AnnualIncome / 12m;

                // Est. payment at the product base rate, computed by the same
                // LoanCalculator.MonthlyPayment call the form makes
                // (LoanApplicationForm.cs:113).
                decimal estPayment = LoanCalculator.MonthlyPayment(
                    template.Amount, LoanCalculator.GetBaseRate(product), template.TermMonths);

                // Monthly debt service that lands the DTI a cent either side of the
                // cap; the recorded expectation is whatever the mirrored rule then
                // produces, so the boundary is observed rather than asserted.
                decimal debtAtCap = cap * monthlyIncome - estPayment;
                decimal justUnder = Math.Floor(debtAtCap * 100m) / 100m - 0.01m;
                decimal atCap = Math.Floor(debtAtCap * 100m) / 100m;
                decimal justOver = Math.Ceiling(debtAtCap * 100m) / 100m + 0.01m;

                var debts = new[]
                {
                    new { debt = 0m, label = "no other debt service" },
                    new { debt = justUnder, label = "DTI a cent under the " + cap.ToString("0.00") + " cap" },
                    new { debt = atCap, label = "DTI at the " + cap.ToString("0.00") + " cap (cent granularity)" },
                    new { debt = justOver, label = "DTI a cent over the " + cap.ToString("0.00") + " cap" },
                    new { debt = 100000m, label = "DTI far over the cap" }
                };

                foreach (var d in debts)
                {
                    var input = template.Clone();
                    input.MonthlyDebt = d.debt;
                    records.Add(Record("BR-ELG-005", EligibilityRules.RefDti,
                        product + ": " + d.label, input));
                }
            }
            return records;
        }

        // ---------------- BR-ELG-006 collateral value required (> 0) ----------------
        public static List<object> CollateralRequired()
        {
            var records = new List<object>();
            decimal[] collaterals = { -1000000m, -50000m, -0.01m, 0m, 0.01m, 125000m, 10000000m };
            foreach (var product in Products)
                foreach (var collateral in collaterals)
                {
                    var input = Wide(product);
                    input.CollateralValue = collateral;
                    records.Add(Record("BR-ELG-006", EligibilityRules.RefCollateral,
                        product + " collateral " + collateral.ToString("0.00"), input));
                }
            return records;
        }

        // ---------------- BR-ELG-007 LTV cap by product ----------------
        public static List<object> LtvCap()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                var template = Wide(product);
                decimal cap = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
                decimal collateralAtCap = template.Amount / cap;
                decimal atCapToTheCent = Math.Floor(collateralAtCap * 100m) / 100m;

                // A cent of collateral either side of the cap. When amount/cap lands
                // exactly on a cent (LOC: 100000/0.80 = 125000.00) the rounded value
                // is inside the cap, so step one more cent to get outside it.
                decimal justInside = Math.Ceiling(collateralAtCap * 100m) / 100m;
                if (template.Amount / justInside > cap) justInside += 0.01m;
                decimal justOutside = atCapToTheCent;
                if (template.Amount / justOutside <= cap) justOutside -= 0.01m;

                var collaterals = new[]
                {
                    new { value = 10000000m, label = "LTV far inside the " + cap.ToString("0.00") + " cap" },
                    new { value = justInside, label = "LTV just inside the " + cap.ToString("0.00") + " cap" },
                    new { value = justOutside, label = "LTV just outside the " + cap.ToString("0.00") + " cap" },
                    new { value = template.Amount, label = "LTV 1.000" },
                    new { value = 50000m, label = "LTV 2.000" }
                };

                foreach (var c in collaterals)
                {
                    var input = template.Clone();
                    input.CollateralValue = c.value;
                    records.Add(Record("BR-ELG-007", EligibilityRules.RefLtv,
                        product + ": " + c.label, input));
                }
            }
            return records;
        }

        // ---------------- BR-ELG-008 LOC minimum 2 years in business ----------------
        public static List<object> YearsInBusiness()
        {
            var records = new List<object>();
            int[] years = { 0, 1, 2, 3, 20 };
            foreach (var product in Products)
                foreach (var y in years)
                {
                    var input = Wide(product);
                    input.YearsInBusiness = y;
                    records.Add(Record("BR-ELG-008", EligibilityRules.RefYears,
                        product + " years in business " + y +
                        (product == "LOC" ? string.Empty : " (rule applies to LOC only)"), input));
                }
            return records;
        }

        // ---------------- BR-ELG-009 overall decision, strings and rule order ----------------
        public static List<object> Decision()
        {
            var records = new List<object>();
            string reference = EligibilityRules.RefDecision;

            // Approval per product, with realistic figures.
            foreach (var product in Products)
                records.Add(Record("BR-ELG-009", reference,
                    "approval: " + product + " typical application", Typical(product)));

            // Precedence cascade: an application that violates every rule, then the
            // same application with the previously-fired rule repaired one at a time.
            // Each step must decline on the NEXT rule in source order.
            var cascade = new EligibilityInput
            {
                Product = "LOC",
                Amount = 1000m,          // BR-ELG-001
                TermMonths = 5,          // BR-ELG-003
                AnnualIncome = 12000m,   // BR-ELG-005 ($1,000 / month)
                MonthlyDebt = 5000m,     // BR-ELG-005
                CreditScore = 500,       // BR-ELG-004
                CollateralValue = -100m, // BR-ELG-006
                YearsInBusiness = 0      // BR-ELG-008
            };
            records.Add(Record("BR-ELG-009", reference,
                "precedence 1/9: every rule violated -> amount minimum wins", cascade.Clone()));

            cascade.Amount = 6000000m;   // now violates BR-ELG-002 instead
            records.Add(Record("BR-ELG-009", reference,
                "precedence 2/9: amount over desk limit outranks term/score/DTI/LTV/years", cascade.Clone()));

            cascade.Amount = 25000m;
            records.Add(Record("BR-ELG-009", reference,
                "precedence 3/9: amount repaired -> term limit fires", cascade.Clone()));

            cascade.TermMonths = 24;
            records.Add(Record("BR-ELG-009", reference,
                "precedence 4/9: term repaired -> credit score fires", cascade.Clone()));

            cascade.CreditScore = 700;
            records.Add(Record("BR-ELG-009", reference,
                "precedence 5/9: score repaired -> DTI fires", cascade.Clone()));

            cascade.AnnualIncome = 20000000m;
            cascade.MonthlyDebt = 0m;
            records.Add(Record("BR-ELG-009", reference,
                "precedence 6/9: DTI repaired -> collateral required fires", cascade.Clone()));

            cascade.CollateralValue = 26000m; // LTV 0.962 > 0.80 LOC cap
            records.Add(Record("BR-ELG-009", reference,
                "precedence 7/9: collateral present but LTV over cap", cascade.Clone()));

            cascade.CollateralValue = 100000m; // LTV 0.250
            records.Add(Record("BR-ELG-009", reference,
                "precedence 8/9: LTV repaired -> LOC years in business fires", cascade.Clone()));

            cascade.YearsInBusiness = 2;
            records.Add(Record("BR-ELG-009", reference,
                "precedence 9/9: all rules satisfied -> approved", cascade.Clone()));

            // Pairwise multi-failure combinations, one per adjacent rule pair.
            var termAndScore = Wide("EQUIP");
            termAndScore.TermMonths = 96;
            termAndScore.CreditScore = 400;
            records.Add(Record("BR-ELG-009", reference,
                "multi-failure: EQUIP term > 84 and score < 620 -> term wins", termAndScore));

            var scoreAndDti = Wide("TERM");
            scoreAndDti.CreditScore = 600;
            scoreAndDti.AnnualIncome = 12000m;
            records.Add(Record("BR-ELG-009", reference,
                "multi-failure: score and DTI both fail -> score wins", scoreAndDti));

            var dtiAndCollateral = Wide("TERM");
            dtiAndCollateral.AnnualIncome = 12000m;
            dtiAndCollateral.CollateralValue = 0m;
            records.Add(Record("BR-ELG-009", reference,
                "multi-failure: DTI and collateral both fail -> DTI wins", dtiAndCollateral));

            var collateralAndLtv = Wide("EQUIP");
            collateralAndLtv.CollateralValue = -5m;
            records.Add(Record("BR-ELG-009", reference,
                "multi-failure: negative collateral short-circuits the LTV rule", collateralAndLtv));

            var ltvAndYears = Wide("LOC");
            ltvAndYears.CollateralValue = 110000m; // LTV 0.909 > 0.80
            ltvAndYears.YearsInBusiness = 0;
            records.Add(Record("BR-ELG-009", reference,
                "multi-failure: LOC LTV and years in business both fail -> LTV wins", ltvAndYears));

            // Approval at the boundaries that survive every rule.
            var boundaryApproval = Wide("TERM");
            boundaryApproval.Amount = 25000m;
            boundaryApproval.TermMonths = 12;
            boundaryApproval.CreditScore = 640;
            boundaryApproval.CollateralValue = 27778m; // LTV 0.900 exactly at the cap
            records.Add(Record("BR-ELG-009", reference,
                "approval at boundaries: TERM min amount, min term, min score, LTV at cap", boundaryApproval));

            return records;
        }

        // ---------------- BR-PQL-001 pre-qualification hint bands ----------------
        public static List<object> PrequalificationHint()
        {
            var records = new List<object>();
            int[] scores = { 300, 500, 600, 619, 620, 621, 639, 640, 641, 659, 660, 661, 700, 742, 850 };
            foreach (var score in scores)
            {
                PrequalResult result = PrequalRules.Evaluate(score);
                records.Add(new
                {
                    ruleId = "BR-PQL-001",
                    description = "credit score " + score,
                    input = new { creditScore = score },
                    expected = new
                    {
                        prequalifiedProducts = result.Prequal,
                        labelText = result.LabelText
                    },
                    sourceRef = PrequalRules.RefPrequal
                });
            }
            return records;
        }
    }
}
