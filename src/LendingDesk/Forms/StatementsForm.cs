using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.Forms
{
    public class StatementsForm : Form
    {
        private readonly TextBox txtLoanId = new TextBox();
        private readonly DataGridView grid = new DataGridView();
        private readonly Label lblPayoff = new Label();

        public StatementsForm()
        {
            Text = "Statements Export";
            Size = new Size(720, 520);
            StartPosition = FormStartPosition.CenterParent;

            var lbl = new Label { Text = "Loan ID:", Location = new Point(20, 24), AutoSize = true };
            txtLoanId.Location = new Point(90, 20);
            txtLoanId.Size = new Size(120, 24);
            var btnLoad = new Button { Text = "Load Schedule", Location = new Point(220, 18), Size = new Size(120, 28) };
            btnLoad.Click += btnLoad_Click;
            var btnExport = new Button { Text = "Export CSV", Location = new Point(350, 18), Size = new Size(110, 28) };
            btnExport.Click += btnExport_Click;
            var btnPayoff = new Button { Text = "Payoff Quote (DB)", Location = new Point(470, 18), Size = new Size(140, 28) };
            btnPayoff.Click += btnPayoff_Click;

            grid.Location = new Point(20, 60);
            grid.Size = new Size(660, 360);
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;

            lblPayoff.Location = new Point(20, 430);
            lblPayoff.AutoSize = true;
            lblPayoff.Font = new Font("Microsoft Sans Serif", 10f, FontStyle.Bold);

            Controls.AddRange(new Control[] { lbl, txtLoanId, btnLoad, btnExport, btnPayoff, grid, lblPayoff });
        }

        private void btnLoad_Click(object sender, EventArgs e)
        {
            grid.DataSource = OracleDb.Query(
                @"SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER
                  FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO",
                new OracleParameter("id", int.Parse(txtLoanId.Text)));
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            if (grid.DataSource == null) { MessageBox.Show("Load a schedule first."); return; }
            var sb = new StringBuilder("PERIOD_NO,DUE_DATE,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER\r\n");
            foreach (DataGridViewRow row in grid.Rows)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    sb.Append(row.Cells[c].Value);
                    sb.Append(c == grid.ColumnCount - 1 ? "\r\n" : ",");
                }
            }
            var path = Path.Combine(Path.GetTempPath(), "loan_" + txtLoanId.Text + "_schedule.csv");
            File.WriteAllText(path, sb.ToString());
            MessageBox.Show("Exported to " + path, "Export complete");
        }

        private void btnPayoff_Click(object sender, EventArgs e)
        {
            try
            {
                decimal payoff = OracleDb.GetPayoffAmount(int.Parse(txtLoanId.Text), DateTime.Today);
                lblPayoff.Text = "Payoff as of " + DateTime.Today.ToShortDateString() + ": " + payoff.ToString("C2");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Payoff lookup failed: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
