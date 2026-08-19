using System;
using System.Collections.Generic;
using System.Globalization;
using Contoso.LendingDesk.Core;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Case matrices for the intake/eligibility rules and the lookup screen's
    /// pre-qualification hint. Every expected value comes back from
    /// EligibilityHarness/PrequalHarness, i.e. from executing the legacy screens.
    ///
    /// Rule IDs are the canonical IDs of docs/business-rules.md. A record's `ruleIds`
    /// is the matrix's target rule(s) plus the rule that actually decided that case,
    /// read back from the observed result (CanonicalRules.ForIntakeResult).
    /// </summary>
    internal static class EligibilityCorpus
    {
        private static readonly string[] Products = { "TERM", "LOC", "EQUIP" };

        private static string Num(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static int MaxTerm(string product)
        {
            return product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36);
        }

        /// <summary>A comfortably approvable application, used as the baseline to vary one rule at a time.</summary>
        private static EligibilityInput Baseline(string product)
        {
            return new EligibilityInput
            {
                BorrowerId = "1",
                ProductType = product,
                Amount = "100000",
                TermMonths = product == "LOC" ? "36" : "60",
                AnnualIncome = "5000000",
                MonthlyDebt = "0",
                CreditScore = "800",
                CollateralValue = "500000",
                YearsInBusiness = "10"
            };
        }

        private static object Record(EligibilityInput input, params string[] targetRuleIds)
        {
            var outcome = EligibilityHarness.Evaluate(input);
            var ruleIds = new List<string>(targetRuleIds) { CanonicalRules.ForIntakeResult(outcome) };
            return new
            {
                ruleIds = CanonicalRules.Set(ruleIds.ToArray()),
                input = new
                {
                    productType = input.ProductType,
                    amount = input.Amount,
                    termMonths = input.TermMonths,
                    annualIncome = input.AnnualIncome,
                    monthlyDebt = input.MonthlyDebt,
                    creditScore = input.CreditScore,
                    collateralValue = input.CollateralValue,
                    yearsInBusiness = input.YearsInBusiness,
                    borrowerId = input.BorrowerId
                },
                expected = outcome
            };
        }

        /// <summary>BR-ELG-001 / BR-ELG-002: $25,000 floor and $5,000,000 desk ceiling.</summary>
        public static List<object> AmountLimits()
        {
            string[] amounts =
            {
                "0", "-1", "1", "24999.99", "25000", "25000.01",
                "1000000", "4999999.99", "5000000", "5000000.01", "5000001", "9999999"
            };
            var records = new List<object>();
            foreach (var product in Products)
                foreach (var amount in amounts)
                {
                    var input = Baseline(product);
                    input.Amount = amount;
                    input.AnnualIncome = "100000000";
                    input.CollateralValue = "20000000";
                    records.Add(Record(input, "BR-ELG-001", "BR-ELG-002"));
                }
            return records;
        }

        /// <summary>BR-ELG-003: 12-month floor, product-specific ceiling, and the message's embedded limit.</summary>
        public static List<object> TermLimits()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                int max = MaxTerm(product);
                var terms = new List<string> { "0", "1", "11", "12", "13", "24" };
                terms.Add((max - 1).ToString(CultureInfo.InvariantCulture));
                terms.Add(max.ToString(CultureInfo.InvariantCulture));
                terms.Add((max + 1).ToString(CultureInfo.InvariantCulture));
                terms.Add("999");
                foreach (var term in terms)
                {
                    var input = Baseline(product);
                    input.TermMonths = term;
                    input.AnnualIncome = "100000000";
                    records.Add(Record(input, "BR-ELG-003"));
                }
            }
            return records;
        }

        /// <summary>BR-ELG-004: minimum credit score per product (TERM 640, LOC 660, EQUIP 620).</summary>
        public static List<object> MinimumCreditScore()
        {
            string[] scores =
            {
                "0", "300", "619", "620", "621", "639", "640", "641",
                "659", "660", "661", "719", "720", "850"
            };
            var records = new List<object>();
            foreach (var product in Products)
                foreach (var score in scores)
                {
                    var input = Baseline(product);
                    input.CreditScore = score;
                    records.Add(Record(input, "BR-ELG-004"));
                }
            return records;
        }

        /// <summary>
        /// BR-ELG-005 / BR-ELG-006: the DTI computed at the product base rate and the
        /// cap applied to it (0.40 LOC / 0.45 otherwise), including the exact
        /// boundary where DTI equals the cap. Monthly income is pinned at $10,000
        /// so the debt service that lands exactly on the cap is exact in decimal.
        /// </summary>
        public static List<object> DtiCap()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                var probe = Baseline(product);
                decimal amount = 100000m;
                int term = int.Parse(probe.TermMonths, CultureInfo.InvariantCulture);
                decimal estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), term);
                decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
                decimal monthlyIncome = 10000m;
                decimal atCap = maxDti * monthlyIncome - estPayment;

                decimal[] debts =
                {
                    0m, 1000m, atCap - 1m, atCap - 0.02m, atCap - 0.01m, atCap,
                    atCap + 0.01m, atCap + 0.02m, atCap + 1m, 5000m
                };
                foreach (var debt in debts)
                {
                    var input = Baseline(product);
                    input.Amount = Num(amount);
                    input.AnnualIncome = "120000";
                    input.MonthlyDebt = Num(debt);
                    records.Add(Record(input, "BR-ELG-005", "BR-ELG-006"));
                }
            }
            return records;
        }

        /// <summary>BR-ELG-007: collateral value must be present and positive.</summary>
        public static List<object> CollateralRequired()
        {
            string[] collaterals = { "0", "-0.01", "-100000", "0.01", "1" };
            var records = new List<object>();
            foreach (var product in Products)
                foreach (var collateral in collaterals)
                {
                    var input = Baseline(product);
                    input.CollateralValue = collateral;
                    records.Add(Record(input, "BR-ELG-007"));
                }
            return records;
        }

        /// <summary>
        /// BR-ELG-008: LTV cap per product (TERM 0.90, EQUIP 0.85, LOC 0.80).
        /// Amounts are chosen so a $100,000 collateral value sits exactly on the cap.
        /// </summary>
        public static List<object> LtvCap()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                decimal maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
                decimal amount = maxLtv * 100000m;
                string[] collaterals = { "99999.98", "99999.99", "100000", "100000.01", "150000", "1000000", Num(amount), "50000" };
                foreach (var collateral in collaterals)
                {
                    var input = Baseline(product);
                    input.Amount = Num(amount);
                    input.CollateralValue = collateral;
                    records.Add(Record(input, "BR-ELG-008"));
                }
            }
            return records;
        }

        /// <summary>BR-ELG-009: two-years-in-business rule, which only the LOC product applies.</summary>
        public static List<object> YearsInBusiness()
        {
            string[] years = { "-1", "0", "1", "2", "3", "40" };
            var records = new List<object>();
            foreach (var product in Products)
                foreach (var y in years)
                {
                    var input = Baseline(product);
                    input.Amount = "80000";
                    input.CollateralValue = "200000";
                    input.YearsInBusiness = y;
                    records.Add(Record(input, "BR-ELG-009"));
                }
            return records;
        }

        /// <summary>
        /// BR-ELG-011: the approved-application result text, including the 3-decimal
        /// DTI/LTV formatting and the currency-formatted estimated payment.
        /// </summary>
        public static List<object> ApprovalResult()
        {
            var records = new List<object>();
            foreach (var product in Products)
            {
                var cases = new[]
                {
                    new { amount = "100000", collateral = "300000", income = "120000", debt = "1000" },
                    new { amount = "123456.78", collateral = "222222.22", income = "480000", debt = "2500.55" },
                    new { amount = "25000", collateral = "1000000", income = "600000", debt = "0" },
                    new { amount = "2500000", collateral = "3125000", income = "50000000", debt = "12345.67" }
                };
                foreach (var c in cases)
                {
                    var input = Baseline(product);
                    input.Amount = c.amount;
                    input.CollateralValue = c.collateral;
                    input.AnnualIncome = c.income;
                    input.MonthlyDebt = c.debt;
                    // No target rule is passed: the case's rule is whichever one the
                    // screen actually landed on, so a case built to approve but
                    // declined by a rule cites that rule instead of BR-ELG-011.
                    records.Add(Record(input));
                }
            }
            return records;
        }

        /// <summary>
        /// BR-ELG-010: which message wins when an application breaks several rules at
        /// once — the screen evaluates amount, term, score, DTI, collateral, LTV and
        /// years-in-business in that fixed order and stops at the first failure.
        /// </summary>
        public static List<object> RulePrecedence()
        {
            var records = new List<object>();
            var cases = new List<EligibilityInput>();

            var everything = Baseline("LOC");
            everything.Amount = "1000";           // below minimum
            everything.TermMonths = "999";        // above maximum
            everything.CreditScore = "300";       // below minimum
            everything.AnnualIncome = "12000";    // DTI blows the cap
            everything.CollateralValue = "0";     // collateral missing
            everything.YearsInBusiness = "0";     // LOC operating history
            cases.Add(everything);

            var noAmount = everything.Clone();
            noAmount.Amount = "100000";
            cases.Add(noAmount);                  // term wins

            var noTerm = noAmount.Clone();
            noTerm.TermMonths = "36";
            cases.Add(noTerm);                    // score wins

            var noScore = noTerm.Clone();
            noScore.CreditScore = "800";
            cases.Add(noScore);                   // DTI wins

            var noDti = noScore.Clone();
            noDti.AnnualIncome = "5000000";
            cases.Add(noDti);                     // collateral wins

            var noCollateral = noDti.Clone();
            noCollateral.CollateralValue = "50000";
            cases.Add(noCollateral);              // LTV wins

            var onlyYears = noCollateral.Clone();
            onlyYears.CollateralValue = "500000";
            cases.Add(onlyYears);                 // years-in-business wins

            var clean = onlyYears.Clone();
            clean.YearsInBusiness = "5";
            cases.Add(clean);                     // approved

            foreach (var input in cases) records.Add(Record(input, "BR-ELG-010"));
            return records;
        }

        /// <summary>
        /// BR-ELG-012: the numeric-validation path. Any unparseable field aborts the
        /// whole evaluation with a modal dialog instead of a decline, and the borrower
        /// id is only parsed while saving — i.e. after all rules have already passed.
        /// </summary>
        public static List<object> NumericValidation()
        {
            var records = new List<object>();

            var cases = new List<EligibilityInput>();

            var badAmount = Baseline("TERM");
            badAmount.Amount = "not-a-number";
            cases.Add(badAmount);

            var emptyAmount = Baseline("TERM");
            emptyAmount.Amount = "";
            cases.Add(emptyAmount);

            var spacedAmount = Baseline("TERM");
            spacedAmount.Amount = "100 000";
            cases.Add(spacedAmount);

            var fractionalTerm = Baseline("TERM");
            fractionalTerm.TermMonths = "60.5";
            cases.Add(fractionalTerm);

            var emptyScore = Baseline("TERM");
            emptyScore.CreditScore = "";
            cases.Add(emptyScore);

            var badIncome = Baseline("EQUIP");
            badIncome.AnnualIncome = "abc";
            cases.Add(badIncome);

            var badCollateral = Baseline("EQUIP");
            badCollateral.CollateralValue = "$500,000";
            cases.Add(badCollateral);

            var fractionalYears = Baseline("LOC");
            fractionalYears.YearsInBusiness = "2.5";
            cases.Add(fractionalYears);

            // Otherwise approvable, but the borrower id cannot be parsed: the failure
            // surfaces only at save time, after every eligibility rule has passed.
            var badBorrower = Baseline("TERM");
            badBorrower.BorrowerId = "n/a";
            cases.Add(badBorrower);

            // Declined before any parse-sensitive field is reached? No — every field is
            // parsed up front, so an invalid field beats an otherwise fatal decline.
            var badAmountAndScore = Baseline("TERM");
            badAmountAndScore.Amount = "oops";
            badAmountAndScore.CreditScore = "300";
            cases.Add(badAmountAndScore);

            foreach (var input in cases) records.Add(Record(input, "BR-ELG-012"));
            return records;
        }

        /// <summary>
        /// BR-ELG-014: pre-qualification hint on the borrower lookup screen. Executed
        /// against fixture borrowers sitting on every score threshold, through the
        /// screen's own search + row selection.
        /// </summary>
        public static List<object> PrequalHint()
        {
            var records = new List<object>();
            foreach (var observation in PrequalHarness.Search("ZZ PARITY PREQUAL SCORE"))
            {
                records.Add(new
                {
                    ruleIds = CanonicalRules.Set("BR-ELG-014"),
                    input = new
                    {
                        borrowerId = observation.BorrowerId,
                        legalName = observation.LegalName,
                        creditScore = observation.CreditScore,
                        yearsInBusiness = observation.YearsInBusiness
                    },
                    expected = new { PrequalText = observation.PrequalText }
                });
            }
            return records;
        }

        /// <summary>
        /// BR-ELG-014 vs. the intake screen: the divergence between the duplicated hint
        /// rules and the intake
        /// screen. The hint is score-only: it happily pre-qualifies a borrower for LOC
        /// with under two years in business, and ignores amount, term, DTI and LTV,
        /// all of which the intake screen declines on. Captured as-is — both screens
        /// are executed for the same borrower and both answers are recorded.
        /// </summary>
        public static List<object> PrequalDivergence()
        {
            var records = new List<object>();

            var cases = new[]
            {
                // Hint says LOC is available; the intake screen declines on operating history.
                new { borrower = "ZZ PARITY DIVERGENCE YIB 0", id = "9020", product = "LOC",
                      amount = "80000", term = "36", income = "5000000", debt = "0", collateral = "200000", years = "0" },
                new { borrower = "ZZ PARITY DIVERGENCE YIB 1", id = "9021", product = "LOC",
                      amount = "80000", term = "36", income = "5000000", debt = "0", collateral = "200000", years = "1" },
                // Control: same score, two years in business — the screens agree.
                new { borrower = "ZZ PARITY DIVERGENCE YIB 2", id = "9022", product = "LOC",
                      amount = "80000", term = "36", income = "5000000", debt = "0", collateral = "200000", years = "2" },
                // Hint pre-qualifies every product; intake declines on amount / term / DTI / LTV.
                new { borrower = "ZZ PARITY PREQUAL SCORE 850", id = "9011", product = "TERM",
                      amount = "10000", term = "60", income = "5000000", debt = "0", collateral = "500000", years = "5" },
                new { borrower = "ZZ PARITY PREQUAL SCORE 850", id = "9011", product = "TERM",
                      amount = "100000", term = "180", income = "5000000", debt = "0", collateral = "500000", years = "5" },
                new { borrower = "ZZ PARITY PREQUAL SCORE 850", id = "9011", product = "TERM",
                      amount = "100000", term = "60", income = "24000", debt = "0", collateral = "500000", years = "5" },
                new { borrower = "ZZ PARITY PREQUAL SCORE 850", id = "9011", product = "TERM",
                      amount = "100000", term = "60", income = "5000000", debt = "0", collateral = "100000", years = "5" },
                // Controls where the hint itself withholds the product.
                new { borrower = "ZZ PARITY PREQUAL SCORE 640", id = "9006", product = "LOC",
                      amount = "80000", term = "36", income = "5000000", debt = "0", collateral = "200000", years = "5" },
                new { borrower = "ZZ PARITY PREQUAL SCORE 620", id = "9003", product = "TERM",
                      amount = "80000", term = "60", income = "5000000", debt = "0", collateral = "200000", years = "5" }
            };

            foreach (var c in cases)
            {
                var hint = PrequalHarness.ForBorrower(c.borrower);
                var input = new EligibilityInput
                {
                    BorrowerId = c.id,
                    ProductType = c.product,
                    Amount = c.amount,
                    TermMonths = c.term,
                    AnnualIncome = c.income,
                    MonthlyDebt = c.debt,
                    CreditScore = hint.CreditScore.ToString(CultureInfo.InvariantCulture),
                    CollateralValue = c.collateral,
                    YearsInBusiness = c.years
                };
                var intake = EligibilityHarness.Evaluate(input);

                records.Add(new
                {
                    ruleIds = CanonicalRules.Set("BR-ELG-014", CanonicalRules.ForIntakeResult(intake)),
                    input = new
                    {
                        borrowerId = hint.BorrowerId,
                        legalName = hint.LegalName,
                        creditScore = hint.CreditScore,
                        yearsInBusiness = hint.YearsInBusiness,
                        productType = input.ProductType,
                        amount = input.Amount,
                        termMonths = input.TermMonths,
                        annualIncome = input.AnnualIncome,
                        monthlyDebt = input.MonthlyDebt,
                        collateralValue = input.CollateralValue
                    },
                    expected = new
                    {
                        BorrowerLookupFormPrequalText = hint.PrequalText,
                        LoanApplicationFormOutcome = intake.Outcome,
                        LoanApplicationFormResultText = intake.ResultText,
                        ScreensAgree = ScreensAgree(hint.PrequalText, input.ProductType, intake.Outcome)
                    }
                });
            }
            return records;
        }

        /// <summary>
        /// True when the hint's verdict for this product matches the intake screen's.
        /// Both verdicts are observed, not derived; this only compares them.
        /// </summary>
        private static bool ScreensAgree(string prequalText, string product, string intakeOutcome)
        {
            bool hintOffersProduct = prequalText.Contains(product);
            return hintOffersProduct == (intakeOutcome == "APPROVED");
        }
    }
}
