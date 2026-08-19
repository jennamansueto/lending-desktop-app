using System;
using System.Collections.Generic;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// BR-ELG-010 — the values an approved application persists into
    /// <c>LOAN_APPLICATION</c>. Each case is first run through
    /// <see cref="EligibilityRules"/> (so only genuinely approved applications are
    /// recorded, because declines are never written) and the resulting DTI/LTV are
    /// then bound through <see cref="PersistenceRules"/>, which executes the same
    /// <c>Math.Round(x, 4)</c> calls the form executes.
    ///
    /// The interesting cases are the ones whose 5th decimal is exactly 5: the
    /// persistence site uses the .NET default <c>MidpointRounding.ToEven</c>, so it
    /// disagrees with the AwayFromZero rounding used everywhere else in the
    /// application whenever the 4th decimal is even. Each record carries a
    /// <c>roundingContrast</c> block showing both results, so the divergence is
    /// machine-checkable and cannot be "corrected" during migration unnoticed.
    /// </summary>
    internal static class PersistenceCorpus
    {
        private const int BorrowerId = 1;

        public static List<object> ApprovedApplicationPersistence()
        {
            var records = new List<object>();

            // Realistic approvals, one per product.
            foreach (var product in new[] { "TERM", "LOC", "EQUIP" })
            {
                records.Add(Record("approval persisted: " + product + " typical application",
                    new EligibilityInput
                    {
                        Product = product,
                        Amount = 100000m,
                        TermMonths = product == "LOC" ? 24 : 60,
                        AnnualIncome = 600000m,
                        MonthlyDebt = 5000m,
                        CreditScore = 700,
                        CollateralValue = 200000m,
                        YearsInBusiness = 5
                    }));
            }

            // Boundary approval: minimum amount, minimum term, minimum score, LTV at cap.
            records.Add(Record("approval persisted: TERM at four boundaries at once",
                new EligibilityInput
                {
                    Product = "TERM",
                    Amount = 25000m,
                    TermMonths = 12,
                    AnnualIncome = 1200000m,
                    MonthlyDebt = 0m,
                    CreditScore = 640,
                    CollateralValue = 25000m / 0.90m,
                    YearsInBusiness = 0
                }));

            // ---- LTV whose 5th decimal is exactly 5 ----
            // amount / collateral is exact in decimal, so the midpoint is exact and the
            // ToEven vs AwayFromZero divergence is deterministic.
            foreach (var ltv in new[] { 0.80005m, 0.80015m, 0.87505m, 0.87515m })
            {
                records.Add(Record("LTV exactly at the 4-dp midpoint (" + ltv.ToString("0.00000") + ")",
                    new EligibilityInput
                    {
                        Product = "TERM",
                        Amount = ltv * 100000m,
                        TermMonths = 60,
                        AnnualIncome = 20000000m,
                        MonthlyDebt = 0m,
                        CreditScore = 800,
                        CollateralValue = 100000m,
                        YearsInBusiness = 20
                    }));
            }

            // ---- DTI whose 5th decimal is exactly 5 ----
            // dti = (monthlyDebt + estPayment) / (annualIncome / 12). With a monthly
            // income of 100,000 the numerator needed for an exact midpoint DTI is
            // dti * 100,000; monthlyDebt back-solves from the executed estimated
            // payment (LoanCalculator.MonthlyPayment at the product base rate), so the
            // DTI lands exactly on the midpoint without hand-deriving anything.
            foreach (var dti in new[] { 0.30005m, 0.30015m, 0.44445m, 0.44455m })
            {
                var input = new EligibilityInput
                {
                    Product = "TERM",
                    Amount = 100000m,
                    TermMonths = 60,
                    AnnualIncome = 1200000m,
                    MonthlyDebt = 0m,
                    CreditScore = 800,
                    CollateralValue = 200000m,
                    YearsInBusiness = 20
                };
                decimal estPayment = EligibilityRules.Evaluate(input).EstPayment.Value;
                input.MonthlyDebt = dti * (input.AnnualIncome / 12m) - estPayment;
                records.Add(Record("DTI exactly at the 4-dp midpoint (" + dti.ToString("0.00000") + ")", input));
            }

            return records;
        }

        private static object Record(string description, EligibilityInput input)
        {
            EligibilityResult result = EligibilityRules.Evaluate(input);
            if (result.Decision != "APPROVED")
            {
                // Declined applications are never persisted, so a case that stopped
                // being approvable is a bug in the case matrix, not a golden record.
                throw new InvalidOperationException(
                    "BR-ELG-010 case is not approved: " + description + " -> " + result.ResultText);
            }

            decimal dti = result.Dti.Value;
            decimal ltv = result.Ltv.Value;
            PersistedApplication persisted = PersistenceRules.Build(BorrowerId, input.Product,
                input.Amount, input.TermMonths, input.CreditScore, dti, ltv);

            decimal dtiAway = Math.Round(dti, 4, MidpointRounding.AwayFromZero);
            decimal ltvAway = Math.Round(ltv, 4, MidpointRounding.AwayFromZero);

            return new
            {
                ruleId = "BR-ELG-010",
                description,
                input = new
                {
                    borrowerId = BorrowerId,
                    product = input.Product,
                    amount = input.Amount,
                    termMonths = input.TermMonths,
                    annualIncome = input.AnnualIncome,
                    monthlyDebt = input.MonthlyDebt,
                    creditScore = input.CreditScore,
                    collateralValue = input.CollateralValue,
                    yearsInBusiness = input.YearsInBusiness
                },
                expected = persisted.ToRecordExpected(),
                roundingContrast = new
                {
                    unroundedDti = dti,
                    unroundedLtv = ltv,
                    dtiAwayFromZero = dtiAway,
                    ltvAwayFromZero = ltvAway,
                    dtiRoundingDiffers = dtiAway != persisted.Dti,
                    ltvRoundingDiffers = ltvAway != persisted.Ltv
                },
                sourceRef = PersistenceRules.RefSave
            };
        }
    }
}
