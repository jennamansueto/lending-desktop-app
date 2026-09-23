using System.Collections.Generic;

namespace Contoso.LendingDesk.ParityCorpus
{
    /// <summary>
    /// Golden records for BR-PQL-001, the pre-qualification hint shown by
    /// BorrowerLookupForm.grid_SelectionChanged. The banding logic is reproduced here
    /// statement-for-statement from that handler (which is not modified), including
    /// the em dash in "None — refer to special assets" and the label prefix.
    /// </summary>
    internal static class Prequalification
    {
        internal static List<object> Generate()
        {
            var records = new List<object>();
            int[] scores = { 300, 500, 600, 619, 620, 621, 639, 640, 641, 659, 660, 661, 700, 742, 850 };
            foreach (var score in scores)
            {
                // ---- verbatim from BorrowerLookupForm.grid_SelectionChanged ----
                string prequal;
                if (score >= 660) prequal = "TERM, LOC, EQUIP";
                else if (score >= 640) prequal = "TERM, EQUIP";
                else if (score >= 620) prequal = "EQUIP only";
                else prequal = "None — refer to special assets";

                string labelText = "Pre-qualified products: " + prequal;
                // ----------------------------------------------------------------

                records.Add(new
                {
                    ruleId = "BR-PQL-001",
                    input = new { creditScore = score },
                    expected = new { prequalifiedProducts = prequal, labelText = labelText }
                });
            }
            return records;
        }
    }
}
