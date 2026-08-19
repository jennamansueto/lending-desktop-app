namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Verbatim mirror of the pre-qualification hint in
    /// <c>BorrowerLookupForm.grid_SelectionChanged</c>
    /// (src/LendingDesk/Forms/BorrowerLookupForm.cs:60-70). The thresholds are a
    /// hand-copy of the application screen's minimum credit scores that has since
    /// drifted (LEND-3987): the lookup screen bands on 660/640/620 regardless of
    /// product, so a 645-score borrower is hinted "TERM, EQUIP" while the
    /// application screen would decline a TERM at 639. The drift is preserved.
    ///
    /// The hint is read off a bound DataGridView cell in the legacy form; only the
    /// credit score influences the outcome, so the corpus drives the score directly.
    /// </summary>
    internal static class PrequalRules
    {
        public const string RefPrequal = "src/LendingDesk/Forms/BorrowerLookupForm.cs:60-70";

        public static PrequalResult Evaluate(int score)
        {
            // BorrowerLookupForm.cs:65-68
            string prequal;
            if (score >= 660) prequal = "TERM, LOC, EQUIP";
            else if (score >= 640) prequal = "TERM, EQUIP";
            else if (score >= 620) prequal = "EQUIP only";
            else prequal = "None — refer to special assets";

            return new PrequalResult
            {
                Prequal = prequal,
                // BorrowerLookupForm.cs:70
                LabelText = "Pre-qualified products: " + prequal
            };
        }
    }

    internal sealed class PrequalResult
    {
        public string Prequal;
        public string LabelText;
    }
}
