using System;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Verbatim mirror of the value binding in
    /// <c>LoanApplicationForm.SaveApplication</c>
    /// (src/LendingDesk/Forms/LoanApplicationForm.cs:166-181): the values the
    /// approval path persists into <c>LOAN_APPLICATION</c>.
    ///
    /// The insert itself is NOT executed: it consumes
    /// <c>SEQ_LOAN_APPLICATION.NEXTVAL</c> and database <c>SYSDATE</c>, so running
    /// it would mutate the seeded schema and make the corpus non-deterministic.
    /// The values bound to the statement are what the migration must reproduce, and
    /// each one below is produced by executing the same expression the form
    /// executes — in particular <c>Math.Round(dti, 4)</c> / <c>Math.Round(ltv, 4)</c>
    /// with the .NET default <c>MidpointRounding.ToEven</c>, the only banker's
    /// rounding site in the application (every other site is AwayFromZero).
    /// </summary>
    internal static class PersistenceRules
    {
        public const string RefSave = "src/LendingDesk/Forms/LoanApplicationForm.cs:166-181";

        /// <summary>APP_ID and CREATED_AT are supplied by the database, not the client.</summary>
        public const string AppIdSource = "SEQ_LOAN_APPLICATION.NEXTVAL";
        public const string CreatedAtSource = "database SYSDATE";

        public static PersistedApplication Build(int borrowerId, string product, decimal amount,
            int termMonths, int creditScore, decimal dti, decimal ltv)
        {
            return new PersistedApplication
            {
                BorrowerId = borrowerId,      // int.Parse(txtBorrowerId.Text), parsed here
                ProductType = product,
                Amount = amount,
                TermMonths = termMonths,
                CreditScore = creditScore,
                Dti = Math.Round(dti, 4),     // LoanApplicationForm.cs:179 — default ToEven
                Ltv = Math.Round(ltv, 4),     // LoanApplicationForm.cs:180 — default ToEven
                Status = "SUBMITTED"          // literal in the INSERT, LoanApplicationForm.cs:171
            };
        }
    }

    internal sealed class PersistedApplication
    {
        public int BorrowerId;
        public string ProductType;
        public decimal Amount;
        public int TermMonths;
        public int CreditScore;
        public decimal Dti;
        public decimal Ltv;
        public string Status;

        public object ToRecordExpected()
        {
            return new
            {
                borrowerId = BorrowerId,
                productType = ProductType,
                amount = Amount,
                termMonths = TermMonths,
                creditScore = CreditScore,
                dti = Dti,
                ltv = Ltv,
                status = Status,
                appIdSource = PersistenceRules.AppIdSource,
                createdAtSource = PersistenceRules.CreatedAtSource
            };
        }
    }
}
