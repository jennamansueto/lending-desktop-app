using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Raw text inputs for one run of the LoanApplicationForm intake screen.
    /// The legacy screen parses strings out of TextBoxes, so the corpus records
    /// the strings a user would type rather than pre-parsed numbers.
    /// </summary>
    internal sealed class EligibilityInput
    {
        public string BorrowerId = "1";
        public string ProductType = "TERM";
        public string Amount;
        public string TermMonths;
        public string AnnualIncome;
        public string MonthlyDebt;
        public string CreditScore;
        public string CollateralValue;
        public string YearsInBusiness;

        public EligibilityInput Clone()
        {
            return (EligibilityInput)MemberwiseClone();
        }
    }

    /// <summary>Everything the intake screen shows the user after Submit.</summary>
    internal sealed class EligibilityOutcome
    {
        /// <summary>APPROVED, DECLINED or VALIDATION_DIALOG (a modal MessageBox appeared).</summary>
        public string Outcome;

        /// <summary>Verbatim text of the result label (null when a modal appeared instead).</summary>
        public string ResultText;

        /// <summary>Result label colour, the screen's other decision indicator.</summary>
        public string ResultForeColor;

        /// <summary>Verbatim caption/text of the modal MessageBox, when one appeared.</summary>
        public string DialogTitle;
        public string DialogText;
    }

    /// <summary>
    /// Drives the real LoanApplicationForm code-behind (Forms/LoanApplicationForm.cs)
    /// so that every eligibility golden value — including the verbatim decline and
    /// validation message strings — is produced by executing the legacy rules
    /// rather than by re-deriving them here.
    ///
    /// The screen keeps its rules in a private Click handler and reports through
    /// private controls, so the harness reaches them by reflection. Nothing in
    /// src/LendingDesk is modified.
    /// </summary>
    internal static class EligibilityHarness
    {
        private static readonly Type FormType = typeof(Forms.LoanApplicationForm);

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static EligibilityOutcome Evaluate(EligibilityInput input)
        {
            var form = (Form)Activator.CreateInstance(FormType);
            try
            {
                SetText(form, "txtBorrowerId", input.BorrowerId);
                SetText(form, "txtAmount", input.Amount);
                SetText(form, "txtTermMonths", input.TermMonths);
                SetText(form, "txtAnnualIncome", input.AnnualIncome);
                SetText(form, "txtMonthlyDebt", input.MonthlyDebt);
                SetText(form, "txtCreditScore", input.CreditScore);
                SetText(form, "txtCollateralValue", input.CollateralValue);
                SetText(form, "txtYearsInBusiness", input.YearsInBusiness);
                SelectProduct(form, input.ProductType);

                var dialog = ModalDialogCatcher.Arm();
                try
                {
                    FormType.GetMethod("btnSubmit_Click", Private).Invoke(form, new object[] { null, EventArgs.Empty });
                }
                finally
                {
                    dialog.Disarm();
                }

                if (dialog.Captured)
                {
                    return new EligibilityOutcome
                    {
                        Outcome = "VALIDATION_DIALOG",
                        DialogTitle = dialog.Title,
                        DialogText = dialog.Text
                    };
                }

                var label = (Label)FormType.GetField("lblResult", Private).GetValue(form);
                string text = label.Text;
                string outcome;
                if (text.StartsWith("DECLINED", StringComparison.Ordinal)) outcome = "DECLINED";
                else if (text.StartsWith("APPROVED", StringComparison.Ordinal)) outcome = "APPROVED";
                else throw new InvalidOperationException("Intake screen produced an unrecognised result: " + text);

                return new EligibilityOutcome
                {
                    Outcome = outcome,
                    ResultText = text,
                    ResultForeColor = label.ForeColor.Name
                };
            }
            finally
            {
                form.Dispose();
            }
        }

        private static void SetText(Form form, string fieldName, string value)
        {
            var box = (TextBox)FormType.GetField(fieldName, Private).GetValue(form);
            box.Text = value ?? string.Empty;
        }

        private static void SelectProduct(Form form, string productType)
        {
            var combo = (ComboBox)FormType.GetField("cboProduct", Private).GetValue(form);
            int index = combo.Items.IndexOf(productType);
            if (index < 0) throw new ArgumentException("Product not offered by the screen: " + productType);
            combo.SelectedIndex = index;
        }
    }

    /// <summary>
    /// Captures (and dismisses) the modal MessageBox the intake screen raises for
    /// unparseable input, so the exact validation string can be recorded without
    /// the generator deadlocking on a dialog nobody is there to click.
    /// </summary>
    internal sealed class ModalDialogCatcher
    {
        private EventHandler _idle;
        public bool Captured;
        public string Title;
        public string Text;

        public static ModalDialogCatcher Arm()
        {
            var catcher = new ModalDialogCatcher();
            catcher._idle = catcher.OnIdle;
            Application.Idle += catcher._idle;
            return catcher;
        }

        public void Disarm()
        {
            Application.Idle -= _idle;
        }

        private void OnIdle(object sender, EventArgs e)
        {
            var open = new List<Form>();
            foreach (Form f in Application.OpenForms) open.Add(f);

            foreach (var f in open)
            {
                if (!f.Modal) continue;
                Captured = true;
                Title = f.Text;
                Text = ExtractMessage(f);
                f.Close();
            }
        }

        /// <summary>
        /// Pulls the message body out of the framework's MessageBox implementation.
        /// The body is painted rather than parented as a Label, so fall back to the
        /// dialog's string state. Throws rather than record a guessed value.
        /// </summary>
        private static string ExtractMessage(Form dialog)
        {
            foreach (Control child in dialog.Controls)
            {
                var label = child as Label;
                if (label != null && !string.IsNullOrEmpty(label.Text)) return label.Text;
            }

            string best = null;
            foreach (var field in dialog.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy))
            {
                if (field.FieldType != typeof(string)) continue;
                var value = (string)field.GetValue(dialog);
                if (string.IsNullOrEmpty(value) || value == dialog.Text) continue;
                if (field.Name.IndexOf("text", StringComparison.OrdinalIgnoreCase) >= 0) return value;
                best = best ?? value;
            }

            if (best == null)
                throw new InvalidOperationException("Could not read the text of modal dialog '" + dialog.Text + "'.");
            return best;
        }
    }
}
