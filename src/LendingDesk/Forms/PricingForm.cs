using System;
using System.Drawing;
using System.Windows.Forms;
using Contoso.LendingDesk.Core;
using Contoso.LendingDesk.Data;

namespace Contoso.LendingDesk.Forms
{
    public class PricingForm : Form
    {
        private readonly ComboBox cboProduct = new ComboBox();
        private readonly TextBox txtAmount = new TextBox();
        private readonly TextBox txtTermMonths = new TextBox();
        private readonly TextBox txtCreditScore = new TextBox();
        private readonly TextBox txtLtv = new TextBox();
        private readonly TextBox txtDeposits = new TextBox();
        private readonly Label lblRate = new Label();
        private readonly Label lblFee = new Label();
        private readonly Label lblPayment = new Label();
        private readonly DataGridView grid = new DataGridView();
        private readonly TextBox txtLateDays = new TextBox();
        private readonly Label lblLateFee = new Label();

        public PricingForm()
        {
            Text = "Pricing & Amortization";
            Size = new Size(760, 640);
            StartPosition = FormStartPosition.CenterParent;

            int y = 20;
            cboProduct.DropDownStyle = ComboBoxStyle.DropDownList;
            cboProduct.Items.AddRange(new object[] { "TERM", "LOC", "EQUIP" });
            cboProduct.SelectedIndex = 0;
            AddRow("Product:", cboProduct, ref y);
            AddRow("Loan Amount ($):", txtAmount, ref y);
            AddRow("Term (months):", txtTermMonths, ref y);
            AddRow("Credit Score:", txtCreditScore, ref y);
            AddRow("LTV (0-1):", txtLtv, ref y);
            AddRow("Deposit Balance ($):", txtDeposits, ref y);

            var btnPrice = new Button { Text = "Price Loan", Location = new Point(180, y + 4), Size = new Size(140, 30) };
            btnPrice.Click += btnPrice_Click;
            Controls.Add(btnPrice);

            lblRate.Location = new Point(360, 24); lblRate.AutoSize = true;
            lblFee.Location = new Point(360, 52); lblFee.AutoSize = true;
            lblPayment.Location = new Point(360, 80); lblPayment.AutoSize = true;
            lblRate.Font = new Font("Microsoft Sans Serif", 10f, FontStyle.Bold);
            Controls.AddRange(new Control[] { lblRate, lblFee, lblPayment });

            var lblLate = new Label { Text = "Days late:", Location = new Point(360, 120), AutoSize = true };
            txtLateDays.Location = new Point(430, 116); txtLateDays.Size = new Size(60, 24);
            var btnLate = new Button { Text = "Late Fee (DB)", Location = new Point(500, 114), Size = new Size(110, 26) };
            btnLate.Click += btnLateFee_Click;
            lblLateFee.Location = new Point(360, 148); lblLateFee.AutoSize = true;
            Controls.AddRange(new Control[] { lblLate, txtLateDays, btnLate, lblLateFee });

            grid.Location = new Point(20, y + 48);
            grid.Size = new Size(700, 340);
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(grid);
        }

        private void AddRow(string label, Control input, ref int y)
        {
            var lbl = new Label { Text = label, Location = new Point(20, y + 4), Size = new Size(150, 20) };
            input.Location = new Point(180, y);
            input.Size = new Size(150, 24);
            Controls.Add(lbl);
            Controls.Add(input);
            y += 32;
        }

        private void btnPrice_Click(object sender, EventArgs e)
        {
            try
            {
                string product = cboProduct.SelectedItem.ToString();
                decimal amount = decimal.Parse(txtAmount.Text);
                int termMonths = int.Parse(txtTermMonths.Text);
                int creditScore = int.Parse(txtCreditScore.Text);
                decimal ltv = decimal.Parse(txtLtv.Text);
                decimal deposits = string.IsNullOrWhiteSpace(txtDeposits.Text) ? 0m : decimal.Parse(txtDeposits.Text);

                decimal rate = LoanCalculator.PriceRate(product, creditScore, ltv, deposits);
                decimal fee = LoanCalculator.CalcOriginationFee(amount, product);
                decimal payment = LoanCalculator.MonthlyPayment(amount, rate, termMonths);

                lblRate.Text = "Rate: " + rate.ToString("0.00") + " %";
                lblFee.Text = "Origination fee: " + fee.ToString("C2");
                lblPayment.Text = "Monthly payment: " + payment.ToString("C2");

                grid.DataSource = LoanCalculator.BuildSchedule(amount, rate, termMonths);
            }
            catch (FormatException)
            {
                MessageBox.Show("One or more fields contain invalid numbers.", "Validation",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void btnLateFee_Click(object sender, EventArgs e)
        {
            try
            {
                decimal payment = decimal.Parse(txtAmount.Text); // yes, reuses amount box; known quirk LEND-5102
                int days = int.Parse(txtLateDays.Text);
                decimal fee = OracleDb.CalcLateFee(payment, days);
                lblLateFee.Text = "Late fee: " + fee.ToString("C2");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Late fee lookup failed: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
