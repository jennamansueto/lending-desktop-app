using System;
using System.Collections.Generic;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// The canonical business rule IDs of docs/business-rules.md — the single ID space
    /// the corpus cites. Two helpers only:
    ///
    ///   * <see cref="Set"/> builds the de-duplicated, ascending `ruleIds` list carried
    ///     by every golden record.
    ///   * <see cref="ForIntakeResult"/> maps an intake-screen outcome that was actually
    ///     observed back to the canonical rule that produced it, so a case's rule list
    ///     reflects the rule that decided it rather than an assumption about it.
    ///
    /// Nothing here derives an expected value; the strings matched below are the
    /// verbatim messages the legacy screen emitted during this run.
    /// </summary>
    internal static class CanonicalRules
    {
        public static string[] Set(params string[] ruleIds)
        {
            var unique = new List<string>();
            foreach (var id in ruleIds)
            {
                if (string.IsNullOrEmpty(id)) throw new ArgumentException("Empty canonical rule id.");
                if (!unique.Contains(id)) unique.Add(id);
            }
            unique.Sort(StringComparer.Ordinal);
            return unique.ToArray();
        }

        /// <summary>
        /// The canonical rule that produced an observed intake-screen result: the rule
        /// whose decline message is on the label, or the approval/validation rule.
        /// Throws on an unrecognised result rather than guessing an ID.
        /// </summary>
        public static string ForIntakeResult(EligibilityOutcome outcome)
        {
            if (outcome.Outcome == "VALIDATION_DIALOG") return "BR-ELG-012";
            if (outcome.Outcome == "APPROVED") return "BR-ELG-011";

            string reason = outcome.ResultText ?? string.Empty;
            int newline = reason.IndexOf('\n');
            if (newline >= 0) reason = reason.Substring(newline + 1);

            if (reason.StartsWith("Loan amount below", StringComparison.Ordinal)) return "BR-ELG-001";
            if (reason.StartsWith("Loan amount exceeds", StringComparison.Ordinal)) return "BR-ELG-002";
            if (reason.StartsWith("Term must be between", StringComparison.Ordinal)) return "BR-ELG-003";
            if (reason.StartsWith("Credit score", StringComparison.Ordinal)) return "BR-ELG-004";
            if (reason.StartsWith("DTI ", StringComparison.Ordinal)) return "BR-ELG-006";
            if (reason.StartsWith("Collateral value required", StringComparison.Ordinal)) return "BR-ELG-007";
            if (reason.StartsWith("LTV ", StringComparison.Ordinal)) return "BR-ELG-008";
            if (reason.StartsWith("Lines of credit require", StringComparison.Ordinal)) return "BR-ELG-009";

            throw new InvalidOperationException(
                "Intake result does not match any catalogued rule message: " + outcome.ResultText);
        }
    }
}
