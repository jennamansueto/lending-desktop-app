using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>One borrower row as the lookup screen showed it, plus its hint.</summary>
    internal sealed class PrequalObservation
    {
        public int BorrowerId;
        public string LegalName;
        public int CreditScore;
        public int YearsInBusiness;

        /// <summary>Verbatim text of the lookup screen's eligibility label.</summary>
        public string PrequalText;
    }

    /// <summary>
    /// Drives the real BorrowerLookupForm code-behind (Forms/BorrowerLookupForm.cs):
    /// runs its search query against the live database, selects each returned row and
    /// records the pre-qualification hint the screen produces. The hint rules are a
    /// hand-copied duplicate of the intake screen's credit-score rules (see the
    /// "keep in sync manually" comment in that file), so they are captured here by
    /// execution, independently of the intake screen.
    /// </summary>
    internal static class PrequalHarness
    {
        private static readonly Type FormType = typeof(Forms.BorrowerLookupForm);
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>Runs the screen's search and returns the hint for every matched borrower, in screen order.</summary>
        public static List<PrequalObservation> Search(string searchText)
        {
            var form = (Form)Activator.CreateInstance(FormType);
            try
            {
                var search = (TextBox)FormType.GetField("txtSearch", Private).GetValue(form);
                var grid = (DataGridView)FormType.GetField("grid", Private).GetValue(form);
                var label = (Label)FormType.GetField("lblEligibility", Private).GetValue(form);
                var onSearch = FormType.GetMethod("btnSearch_Click", Private);
                var onSelect = FormType.GetMethod("grid_SelectionChanged", Private);

                search.Text = searchText;
                onSearch.Invoke(form, new object[] { null, EventArgs.Empty });

                var results = new List<PrequalObservation>();
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    grid.ClearSelection();
                    row.Selected = true;
                    onSelect.Invoke(form, new object[] { null, EventArgs.Empty });

                    results.Add(new PrequalObservation
                    {
                        BorrowerId = Convert.ToInt32(row.Cells["BORROWER_ID"].Value),
                        LegalName = Convert.ToString(row.Cells["LEGAL_NAME"].Value),
                        CreditScore = Convert.ToInt32(row.Cells["CREDIT_SCORE"].Value),
                        YearsInBusiness = Convert.ToInt32(row.Cells["YEARS_IN_BUSINESS"].Value),
                        PrequalText = label.Text
                    });
                }

                if (results.Count == 0)
                    throw new InvalidOperationException("Lookup screen returned no borrowers for '" + searchText +
                                                        "'. Apply parity/fixtures/parity_fixtures.sql first.");
                return results;
            }
            finally
            {
                form.Dispose();
            }
        }

        /// <summary>Hint for exactly one borrower, matched on its (unique) legal name.</summary>
        public static PrequalObservation ForBorrower(string legalName)
        {
            var matches = Search(legalName);
            if (matches.Count != 1)
                throw new InvalidOperationException("Expected exactly one borrower named '" + legalName + "', got " + matches.Count + ".");
            return matches[0];
        }
    }
}
