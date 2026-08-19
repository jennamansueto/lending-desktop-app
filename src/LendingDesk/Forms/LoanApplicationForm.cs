using System;
using System.Drawing;
using System.Windows.Forms;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.Forms
{
    public class LoanApplicationForm : Form
    {
        private readonly TextBox txtBorrowerId = new TextBox();
        private readonly ComboBox cboProduct = new ComboBox();
        private readonly TextBox txtAmount = new TextBox();
        private readonly TextBox txtTermMonths = new TextBox();
        private readonly TextBox txtAnnualIncome = new TextBox();
        private readonly TextBox txtMonthlyDebt = new TextBox();
        private readonly TextBox txtCreditScore = new TextBox();
        private readonly TextBox txtCollateralValue = new TextBox();
        private readonly TextBox txtYearsInBusiness = new TextBox();
        private readonly Label lblResult = new Label();
        private readonly Button btnSubmit = new Button();

        public LoanApplicationForm()
        {
            Text = "New Loan Application";
            Size = new Size(520, 520);
            StartPosition = FormStartPosition.CenterParent;

            int y = 20;
            AddRow("Borrower ID:", txtBorrowerId, ref y);
            cboProduct.DropDownStyle = ComboBoxStyle.DropDownList;
            cboProduct.Items.AddRange(new object[] { "TERM", "LOC", "EQUIP" });
            cboProduct.SelectedIndex = 0;
            AddRow("Product:", cboProduct, ref y);
            AddRow("Loan Amount ($):", txtAmount, ref y);
            AddRow("Term (months):", txtTermMonths, ref y);
            AddRow("Annual Income ($):", txtAnnualIncome, ref y);
            AddRow("Monthly Debt Svc ($):", txtMonthlyDebt, ref y);
            AddRow("Credit Score:", txtCreditScore, ref y);
            AddRow("Collateral Value ($):", txtCollateralValue, ref y);
            AddRow("Years in Business:", txtYearsInBusiness, ref y);

            btnSubmit.Text = "Check Eligibility && Submit";
            btnSubmit.Location = new Point(180, y + 8);
            btnSubmit.Size = new Size(200, 34);
            btnSubmit.Click += btnSubmit_Click;

            lblResult.Location = new Point(20, y + 56);
            lblResult.Size = new Size(460, 90);
            lblResult.BorderStyle = BorderStyle.FixedSingle;
            lblResult.Text = "Enter application details and press Submit.";

            Controls.Add(btnSubmit);
            Controls.Add(lblResult);
        }

        private void AddRow(string label, Control input, ref int y)
        {
            var lbl = new Label { Text = label, Location = new Point(20, y + 4), Size = new Size(150, 20) };
            input.Location = new Point(180, y);
            input.Size = new Size(200, 24);
            Controls.Add(lbl);
            Controls.Add(input);
            y += 34;
        }

        // NOTE: eligibility rules below were transcribed from the 2011 credit
        // policy binder. Underwriting owns these numbers.
        private void btnSubmit_Click(object sender, EventArgs e)
        {
            try
            {
                string product = cboProduct.SelectedItem.ToString();
                decimal amount = decimal.Parse(txtAmount.Text);
                int termMonths = int.Parse(txtTermMonths.Text);
                decimal annualIncome = decimal.Parse(txtAnnualIncome.Text);
                decimal monthlyDebt = decimal.Parse(txtMonthlyDebt.Text);
                int creditScore = int.Parse(txtCreditScore.Text);
                decimal collateral = decimal.Parse(txtCollateralValue.Text);
                int yearsInBusiness = int.Parse(txtYearsInBusiness.Text);

                // ---- Amount limits ----
                if (amount < 25000m)
                {
                    Reject("Loan amount below $25,000 minimum.");
                    return;
                }
                if (amount > 5000000m)
                {
                    Reject("Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.");
                    return;
                }

                // ---- Term limits ----
                int maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36);
                if (termMonths < 12 || termMonths > maxTerm)
                {
                    Reject("Term must be between 12 and " + maxTerm + " months for product " + product + ".");
                    return;
                }

                // ---- Minimum credit score by product ----
                int minScore = 640;
                if (product == "LOC") minScore = 660;
                if (product == "EQUIP") minScore = 620;
                if (creditScore < minScore)
                {
                    Reject("Credit score " + creditScore + " below product minimum of " + minScore + ".");
                    return;
                }

                // ---- Debt-to-income ----
                decimal estPayment = Core.LoanCalculator.MonthlyPayment(amount, Core.LoanCalculator.GetBaseRate(product), termMonths);
                decimal dti = (monthlyDebt + estPayment) / (annualIncome / 12m);
                decimal maxDti = product == "LOC" ? 0.40m : 0.45m;
                if (dti > maxDti)
                {
                    Reject("DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + ".");
                    return;
                }

                // ---- Loan-to-value ----
                if (collateral <= 0m)
                {
                    Reject("Collateral value required.");
                    return;
                }
                decimal ltv = amount / collateral;
                decimal maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);
                if (ltv > maxLtv)
                {
                    Reject("LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + ".");
                    return;
                }

                // ---- Operating history (LOC only) ----
                if (product == "LOC" && yearsInBusiness < 2)
                {
                    Reject("Lines of credit require at least 2 years in business.");
                    return;
                }

                SaveApplication(product, amount, termMonths, creditScore, dti, ltv);
                lblResult.ForeColor = Color.DarkGreen;
                lblResult.Text = "APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") +
                                 "   LTV: " + ltv.ToString("0.000") +
                                 "\nEst. payment at base rate: " + estPayment.ToString("C2");
            }
            catch (FormatException)
            {
                MessageBox.Show("One or more fields contain invalid numbers.", "Validation",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Unexpected error: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Reject(string reason)
        {
            lblResult.ForeColor = Color.Firebrick;
            lblResult.Text = "DECLINED\n" + reason;
        }

        private void SaveApplication(string product, decimal amount, int termMonths, int creditScore, decimal dti, decimal ltv)
        {
            OracleDb.Execute(
                @"INSERT INTO LOAN_APPLICATION
                    (APP_ID, BORROWER_ID, PRODUCT_TYPE, AMOUNT, TERM_MONTHS, CREDIT_SCORE, DTI, LTV, STATUS, CREATED_AT)
                  VALUES
                    (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, :prod, :amt, :term, :score, :dti, :ltv, 'SUBMITTED', SYSDATE)",
                new OracleParameter("bid", int.Parse(txtBorrowerId.Text)),
                new OracleParameter("prod", product),
                new OracleParameter("amt", amount),
                new OracleParameter("term", termMonths),
                new OracleParameter("score", creditScore),
                new OracleParameter("dti", Math.Round(dti, 4)),
                new OracleParameter("ltv", Math.Round(ltv, 4)));
        }
    }
}
