using System;
using System.Drawing;
using System.Windows.Forms;

namespace Contoso.LendingDesk.Forms
{
    public class MainForm : Form
    {
        public MainForm()
        {
            Text = "Contoso Commercial Lending Desk v3.8.2";
            Size = new Size(560, 420);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = SystemColors.Control;

            var header = new Label
            {
                Text = "Contoso Bank — Commercial Lending Desk",
                Font = new Font("Microsoft Sans Serif", 14f, FontStyle.Bold),
                Location = new Point(24, 24),
                AutoSize = true
            };

            var sub = new Label
            {
                Text = "Internal use only.  Direct issues to the Lending Systems team (x4471).",
                Location = new Point(24, 56),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            var btnNewApp = MakeButton("New Loan Application", 110);
            btnNewApp.Click += (s, e) => new LoanApplicationForm().ShowDialog(this);

            var btnPricing = MakeButton("Pricing && Amortization", 160);
            btnPricing.Click += (s, e) => new PricingForm().ShowDialog(this);

            var btnLookup = MakeButton("Borrower Lookup", 210);
            btnLookup.Click += (s, e) => new BorrowerLookupForm().ShowDialog(this);

            var btnStatements = MakeButton("Statements Export", 260);
            btnStatements.Click += (s, e) => new StatementsForm().ShowDialog(this);

            var status = new Label
            {
                Text = "Connected: PROD (ORCL/lending)   |   User: " + Environment.UserName.ToUpperInvariant(),
                Dock = DockStyle.Bottom,
                Height = 24,
                TextAlign = ContentAlignment.MiddleLeft,
                BorderStyle = BorderStyle.Fixed3D
            };

            Controls.AddRange(new Control[] { header, sub, btnNewApp, btnPricing, btnLookup, btnStatements, status });
        }

        private static Button MakeButton(string text, int y)
        {
            return new Button
            {
                Text = text,
                Location = new Point(24, y),
                Size = new Size(240, 36)
            };
        }
    }
}
