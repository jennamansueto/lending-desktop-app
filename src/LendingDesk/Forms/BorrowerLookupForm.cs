using System;
using System.Drawing;
using System.Windows.Forms;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.Forms
{
    public class BorrowerLookupForm : Form
    {
        private readonly TextBox txtSearch = new TextBox();
        private readonly DataGridView grid = new DataGridView();
        private readonly Label lblEligibility = new Label();

        public BorrowerLookupForm()
        {
            Text = "Borrower Lookup";
            Size = new Size(760, 520);
            StartPosition = FormStartPosition.CenterParent;

            var lbl = new Label { Text = "Name or Tax ID:", Location = new Point(20, 24), AutoSize = true };
            txtSearch.Location = new Point(130, 20);
            txtSearch.Size = new Size(240, 24);
            var btnSearch = new Button { Text = "Search", Location = new Point(380, 18), Size = new Size(90, 28) };
            btnSearch.Click += btnSearch_Click;

            grid.Location = new Point(20, 60);
            grid.Size = new Size(700, 340);
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.SelectionChanged += grid_SelectionChanged;

            lblEligibility.Location = new Point(20, 410);
            lblEligibility.Size = new Size(700, 50);
            lblEligibility.BorderStyle = BorderStyle.FixedSingle;

            Controls.AddRange(new Control[] { lbl, txtSearch, btnSearch, grid, lblEligibility });
        }

        private void btnSearch_Click(object sender, EventArgs e)
        {
            var term = "%" + txtSearch.Text.Trim().ToUpperInvariant() + "%";
            grid.DataSource = OracleDb.Query(
                @"SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE,
                         B.YEARS_IN_BUSINESS,
                         (SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS
                  FROM BORROWER B
                  WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term
                  ORDER BY B.LEGAL_NAME",
                new OracleParameter("term", term));
        }

        private void grid_SelectionChanged(object sender, EventArgs e)
        {
            if (grid.SelectedRows.Count == 0) return;
            var row = grid.SelectedRows[0];
            try
            {
                int score = Convert.ToInt32(row.Cells["CREDIT_SCORE"].Value);

                // Pre-qualification hint. NB: same thresholds as the application
                // screen — keep in sync manually! (copied 2016-03, see LEND-3987)
                string prequal;
                if (score >= 660) prequal = "TERM, LOC, EQUIP";
                else if (score >= 640) prequal = "TERM, EQUIP";
                else if (score >= 620) prequal = "EQUIP only";
                else prequal = "None — refer to special assets";

                lblEligibility.Text = "Pre-qualified products: " + prequal;
            }
            catch
            {
                lblEligibility.Text = string.Empty;
            }
        }
    }
}
