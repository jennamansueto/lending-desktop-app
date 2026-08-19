using Contoso.LendingDesk.Core;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Headless replica of the legacy eligibility decision logic so the parity
    /// corpus generator can execute it outside the WinForms UI.
    ///
    /// REPLICATED VERBATIM from src/LendingDesk/Forms/LoanApplicationForm.cs,
    /// btnSubmit_Click, lines 82-147 (commit 97aaff0). Every threshold,
    /// comparison operator, evaluation order, rounding, and reason string below
    /// must match that method exactly — including its quirks. Do NOT "fix"
    /// anything here; if the form changes, re-transcribe and regenerate.
    /// </summary>
    internal static class EligibilityRules
    {
        internal sealed class Application
        {
            public string ProductType;
            public decimal Amount;
            public int TermMonths;
            public decimal AnnualIncome;
            public decimal MonthlyDebt;
            public int CreditScore;
            public decimal CollateralValue;
            public int YearsInBusiness;
        }

        internal sealed class Decision
        {
            public string decision;       // "APPROVED" | "DECLINED"
            public string reason;         // decline reason verbatim from the form; null when approved
            public decimal? dti;          // populated only when the DTI step was reached
            public decimal? ltv;          // populated only when the LTV step was reached
            public decimal? estPaymentAtBaseRate;
        }

        internal static Decision Evaluate(Application a)
        {
            string product = a.ProductType;
            decimal amount = a.Amount;
            int termMonths = a.TermMonths;
            decimal annualIncome = a.AnnualIncome;
            decimal monthlyDebt = a.MonthlyDebt;
            int creditScore = a.CreditScore;
            decimal collateral = a.CollateralValue;
            int yearsInBusiness = a.YearsInBusiness;

            // ---- Amount limits ----  (LoanApplicationForm.cs:82-92)
            if (amount < 25000m)
            {
                return Declined("Loan amount below $25,000 minimum.");
            }
            if (amount > 5000000m)
            {
                return Declined("Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.");
            }

            // ---- Term limits ----  (LoanApplicationForm.cs:94-100)
            int maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36);
            if (termMonths < 12 || termMonths > maxTerm)
            {
                return Declined("Term must be between 12 and " + maxTerm + " months for product " + product + ".");
            }

            // ---- Minimum credit score by product ----  (LoanApplicationForm.cs:102-110)
            int minScore = 640;
            if (product == "LOC") minScore = 660;
            if (product == "EQUIP") minScore = 620;
            if (creditScore < minScore)
            {
                return Declined("Credit score " + creditScore + " below product minimum of " + minScore + ".");
            }

            // ---- Debt-to-income ----  (LoanApplicationForm.cs:112-120)
            decimal estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), termMonths);
            decimal dti = (monthlyDebt + estPayment) / (annualIncome / 12m);
            decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
            if (dti > maxDti)
            {
                return Declined("DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + ".");
            }

            // ---- Loan-to-value ----  (LoanApplicationForm.cs:122-134)
            if (collateral <= 0m)
            {
                return Declined("Collateral value required.");
            }
            decimal ltv = amount / collateral;
            decimal maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
            if (ltv > maxLtv)
            {
                return Declined("LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + ".");
            }

            // ---- Operating history (LOC only) ----  (LoanApplicationForm.cs:136-141)
            if (product == "LOC" && yearsInBusiness < 2)
            {
                return Declined("Lines of credit require at least 2 years in business.");
            }

            // (LoanApplicationForm.cs:143-147 — approval path)
            return new Decision
            {
                decision = "APPROVED",
                reason = null,
                dti = dti,
                ltv = ltv,
                estPaymentAtBaseRate = estPayment
            };
        }

        private static Decision Declined(string reason)
        {
            return new Decision { decision = "DECLINED", reason = reason };
        }
    }
}
