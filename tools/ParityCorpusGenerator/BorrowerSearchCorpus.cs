using System;
using System.Collections.Generic;
using System.Data;
using Contoso.LendingDesk.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// BR-PQL-002 — borrower search semantics. The rule is the SQL itself, so every
    /// expected row set here is produced by running the borrower-lookup query
    /// verbatim against the seeded LENDING schema through the same
    /// <see cref="OracleDb"/> helper the WinForms client uses. The search term is
    /// built with the form's own expression, quirks included:
    /// <c>"%" + txtSearch.Text.Trim().ToUpperInvariant() + "%"</c>
    /// (src/LendingDesk/Forms/BorrowerLookupForm.cs:41-51).
    ///
    /// Requires the docker Oracle instance seeded by ./database/setup-db.sh.
    /// </summary>
    internal static class BorrowerSearchCorpus
    {
        public const string RefSearch = "src/LendingDesk/Forms/BorrowerLookupForm.cs:41-52";

        // Copied character-for-character from BorrowerLookupForm.btnSearch_Click.
        private const string SearchSql =
            @"SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE,
                         B.YEARS_IN_BUSINESS,
                         (SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS
                  FROM BORROWER B
                  WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term
                  ORDER BY B.LEGAL_NAME";

        public static List<object> Search()
        {
            var cases = new[]
            {
                new SearchCase("", "empty search term -> '%%' matches every borrower"),
                new SearchCase("   ", "whitespace-only term is trimmed to '%%' -> every borrower"),
                new SearchCase("acme", "lower-case name term matches: the name side is UPPER(...) so it is case-insensitive"),
                new SearchCase("ACME", "same term already upper-case -> identical result"),
                new SearchCase("harbor", "contains match hitting two borrowers, ordered by LEGAL_NAME"),
                new SearchCase("llc", "lower-case term upper-cased to %LLC%: matches a name, and could never match a tax id containing lower-case text (the tax-id side is case-SENSITIVE while the term is upper-cased)"),
                new SearchCase("84-", "tax-id path: no LEGAL_NAME contains '84-', so every row here matched on TAX_ID"),
                new SearchCase("84-3456789", "exact tax id"),
                new SearchCase("%", "user-supplied % is not escaped -> acts as a wildcard, matching everything"),
                new SearchCase("_", "user-supplied _ is not escaped -> matches any single character, so every borrower"),
                new SearchCase("ACME_INDUSTRIAL", "user-supplied _ matches the space in 'ACME INDUSTRIAL SUPPLY LLC'"),
                new SearchCase("BLUE%SEAFOOD", "user-supplied % spans 'HARBOR ' inside the name"),
                new SearchCase("evergreen dental", "multi-word lower-case term"),
                new SearchCase("ZZZ NONEXISTENT", "no match -> empty result set")
            };

            var records = new List<object>();
            foreach (var c in cases)
            {
                // BorrowerLookupForm.cs:43 — Trim + ToUpperInvariant, wrapped in % %.
                string term = "%" + c.Text.Trim().ToUpperInvariant() + "%";
                DataTable table = OracleDb.Query(SearchSql, new OracleParameter("term", term));

                var rows = new List<object>();
                foreach (DataRow row in table.Rows)
                {
                    rows.Add(new
                    {
                        borrowerId = Convert.ToInt32(row["BORROWER_ID"]),
                        legalName = Convert.ToString(row["LEGAL_NAME"]),
                        taxId = Convert.ToString(row["TAX_ID"]),
                        creditScore = Convert.ToInt32(row["CREDIT_SCORE"]),
                        depositBalance = Convert.ToDecimal(row["DEPOSIT_BALANCE"]),
                        yearsInBusiness = Convert.ToInt32(row["YEARS_IN_BUSINESS"]),
                        activeLoans = Convert.ToInt32(row["ACTIVE_LOANS"])
                    });
                }

                records.Add(new
                {
                    ruleId = "BR-PQL-002",
                    description = c.Description,
                    input = new { searchText = c.Text },
                    expected = new
                    {
                        boundTerm = term,
                        rowCount = rows.Count,
                        // Ordered by LEGAL_NAME under the database collation.
                        rows
                    },
                    dbContext = LoanStatusContext(),
                    sourceRef = RefSearch
                });
            }
            return records;
        }

        /// <summary>
        /// ACTIVE_LOANS is a COUNT(*) over LOAN with no STATUS predicate, so it counts
        /// closed and charged-off loans as active. Every seeded LOAN row happens to be
        /// ACTIVE, so the quirk cannot be observed as a differing count; the per-borrower
        /// status breakdown is recorded instead, together with the executed SQL, so the
        /// migration can be checked against the count semantics rather than the sample.
        /// </summary>
        private static object LoanStatusContext()
        {
            DataTable table = OracleDb.Query(
                @"SELECT L.BORROWER_ID, L.STATUS, COUNT(*) AS N
                    FROM LOAN L
                   GROUP BY L.BORROWER_ID, L.STATUS
                   ORDER BY L.BORROWER_ID, L.STATUS");

            var breakdown = new List<object>();
            foreach (DataRow row in table.Rows)
            {
                breakdown.Add(new
                {
                    borrowerId = Convert.ToInt32(row["BORROWER_ID"]),
                    status = Convert.ToString(row["STATUS"]),
                    loans = Convert.ToInt32(row["N"])
                });
            }
            return new
            {
                activeLoansCountsAllStatuses = true,
                seededLoanStatusBreakdown = breakdown
            };
        }

        private sealed class SearchCase
        {
            public readonly string Text;
            public readonly string Description;

            public SearchCase(string text, string description)
            {
                Text = text;
                Description = description;
            }
        }
    }
}
