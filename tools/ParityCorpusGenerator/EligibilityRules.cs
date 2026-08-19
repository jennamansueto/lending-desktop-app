using System;
using Contoso.LendingDesk.Core;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Verbatim mirror of the eligibility decision path in
    /// <c>LoanApplicationForm.btnSubmit_Click</c>.
    ///
    /// The legacy rules are interleaved with WinForms controls and a DB insert
    /// (<c>SaveApplication</c>), so the form cannot be driven headlessly without
    /// changing behaviour. Instead every comparison, message string and format
    /// specifier below is copied character-for-character from the form, in the
    /// same order, and the DTI estimate calls the very same
    /// <see cref="LoanCalculator"/> members the form calls. Each block cites the
    /// <c>file:line</c> range it mirrors; the same citation is emitted as the
    /// <c>sourceRef</c> field of every golden record.
    ///
    /// Deliberately NOT mirrored (they are side effects, not decision logic, and
    /// belong to other rule families):
    ///   * the <c>INSERT INTO LOAN_APPLICATION</c> in SaveApplication
    ///     (LoanApplicationForm.cs:166-181); the values it binds are mirrored
    ///     separately by <see cref="PersistenceRules"/> for BR-ELG-010
    ///   * label colours / MessageBox chrome (BR-UI-*), except that the colour
    ///     assigned on each branch is recorded for reference.
    /// </summary>
    internal static class EligibilityRules
    {
        // Source line ranges in src/LendingDesk/Forms/LoanApplicationForm.cs.
        public const string RefAmountMin = "src/LendingDesk/Forms/LoanApplicationForm.cs:83-87";
        public const string RefAmountMax = "src/LendingDesk/Forms/LoanApplicationForm.cs:88-92";
        public const string RefTerm = "src/LendingDesk/Forms/LoanApplicationForm.cs:95-100";
        public const string RefScore = "src/LendingDesk/Forms/LoanApplicationForm.cs:103-110";
        public const string RefDti = "src/LendingDesk/Forms/LoanApplicationForm.cs:113-120";
        public const string RefCollateral = "src/LendingDesk/Forms/LoanApplicationForm.cs:123-127";
        public const string RefLtv = "src/LendingDesk/Forms/LoanApplicationForm.cs:128-134";
        public const string RefYears = "src/LendingDesk/Forms/LoanApplicationForm.cs:137-141";
        public const string RefDecision = "src/LendingDesk/Forms/LoanApplicationForm.cs:82-165";

        public static EligibilityResult Evaluate(EligibilityInput input)
        {
            string product = input.Product;
            decimal amount = input.Amount;
            int termMonths = input.TermMonths;
            decimal annualIncome = input.AnnualIncome;
            decimal monthlyDebt = input.MonthlyDebt;
            int creditScore = input.CreditScore;
            decimal collateral = input.CollateralValue;
            int yearsInBusiness = input.YearsInBusiness;

            // ---- Amount limits ---- (LoanApplicationForm.cs:83-92)
            if (amount < 25000m)
                return EligibilityResult.Declined("BR-ELG-001", RefAmountMin,
                    "Loan amount below $25,000 minimum.");
            if (amount > 5000000m)
                return EligibilityResult.Declined("BR-ELG-002", RefAmountMax,
                    "Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.");

            // ---- Term limits ---- (LoanApplicationForm.cs:95-100)
            int maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36);
            if (termMonths < 12 || termMonths > maxTerm)
                return EligibilityResult.Declined("BR-ELG-003", RefTerm,
                    "Term must be between 12 and " + maxTerm + " months for product " + product + ".");

            // ---- Minimum credit score by product ---- (LoanApplicationForm.cs:103-110)
            int minScore = 640;
            if (product == "LOC") minScore = 660;
            if (product == "EQUIP") minScore = 620;
            if (creditScore < minScore)
                return EligibilityResult.Declined("BR-ELG-004", RefScore,
                    "Credit score " + creditScore + " below product minimum of " + minScore + ".");

            // ---- Debt-to-income ---- (LoanApplicationForm.cs:113-120)
            decimal estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), termMonths);
            decimal dti = (monthlyDebt + estPayment) / (annualIncome / 12m);
            decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
            if (dti > maxDti)
                return EligibilityResult.Declined("BR-ELG-005", RefDti,
                    "DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + ".",
                    dti, null, estPayment);

            // ---- Loan-to-value ---- (LoanApplicationForm.cs:123-134)
            if (collateral <= 0m)
                return EligibilityResult.Declined("BR-ELG-006", RefCollateral,
                    "Collateral value required.", dti, null, estPayment);
            decimal ltv = amount / collateral;
            decimal maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
            if (ltv > maxLtv)
                return EligibilityResult.Declined("BR-ELG-007", RefLtv,
                    "LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + ".",
                    dti, ltv, estPayment);

            // ---- Operating history (LOC only) ---- (LoanApplicationForm.cs:137-141)
            if (product == "LOC" && yearsInBusiness < 2)
                return EligibilityResult.Declined("BR-ELG-008", RefYears,
                    "Lines of credit require at least 2 years in business.", dti, ltv, estPayment);

            // ---- Approval ---- (LoanApplicationForm.cs:143-147; the SaveApplication
            // INSERT that runs first is a side effect, see class remarks)
            return EligibilityResult.Approved(dti, ltv, estPayment);
        }
    }

    internal sealed class EligibilityInput
    {
        public string Product;
        public decimal Amount;
        public int TermMonths;
        public decimal AnnualIncome;
        public decimal MonthlyDebt;
        public int CreditScore;
        public decimal CollateralValue;
        public int YearsInBusiness;

        public EligibilityInput Clone()
        {
            return (EligibilityInput)MemberwiseClone();
        }

        public object ToRecordInput()
        {
            return new
            {
                product = Product,
                amount = Amount,
                termMonths = TermMonths,
                annualIncome = AnnualIncome,
                monthlyDebt = MonthlyDebt,
                creditScore = CreditScore,
                collateralValue = CollateralValue,
                yearsInBusiness = YearsInBusiness
            };
        }
    }

    internal sealed class EligibilityResult
    {
        public string Decision;
        public string ResultText;
        public string ResultColor;
        public string FiredRuleId;
        public string SourceRef;
        public string DeclineReason;
        public decimal? Dti;
        public decimal? Ltv;
        public decimal? EstPayment;

        public static EligibilityResult Declined(string ruleId, string sourceRef, string reason,
            decimal? dti = null, decimal? ltv = null, decimal? estPayment = null)
        {
            return new EligibilityResult
            {
                Decision = "DECLINED",
                // Reject(), LoanApplicationForm.cs:161-165
                ResultText = "DECLINED\n" + reason,
                ResultColor = "Firebrick",
                FiredRuleId = ruleId,
                SourceRef = sourceRef,
                DeclineReason = reason,
                Dti = dti,
                Ltv = ltv,
                EstPayment = estPayment
            };
        }

        public static EligibilityResult Approved(decimal dti, decimal ltv, decimal estPayment)
        {
            return new EligibilityResult
            {
                Decision = "APPROVED",
                // LoanApplicationForm.cs:144-147
                ResultText = "APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") +
                             "   LTV: " + ltv.ToString("0.000") +
                             "\nEst. payment at base rate: " + estPayment.ToString("C2"),
                ResultColor = "DarkGreen",
                FiredRuleId = "BR-ELG-009",
                SourceRef = EligibilityRules.RefDecision,
                DeclineReason = null,
                Dti = dti,
                Ltv = ltv,
                EstPayment = estPayment
            };
        }

        public object ToRecordExpected()
        {
            return new
            {
                decision = Decision,
                resultText = ResultText,
                declineReason = DeclineReason,
                firedRuleId = FiredRuleId,
                dti = Dti,
                dtiDisplay = Dti.HasValue ? Dti.Value.ToString("0.000") : null,
                ltv = Ltv,
                ltvDisplay = Ltv.HasValue ? Ltv.Value.ToString("0.000") : null,
                estPayment = EstPayment,
                estPaymentDisplay = EstPayment.HasValue ? EstPayment.Value.ToString("C2") : null,
                resultLabelColor = ResultColor
            };
        }
    }
}
