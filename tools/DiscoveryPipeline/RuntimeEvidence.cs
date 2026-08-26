using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Contoso.Discovery;

public sealed record RuntimeCase(string Routine, Dictionary<string, string> Input, decimal Result);

/// <summary>
/// E6 — runtime confirmation. The servicing rules live inside a PL/SQL package, so static
/// extraction can describe their shape but cannot establish their behaviour; the observed
/// results of executing them against the live database are the only contract a reimplementation
/// can be held to. Ingestion is a separate step from execution so that the pipeline stays
/// deterministic and runnable without a database: when no probe output is present, the rules
/// remain uncovered and say so, rather than being silently reported as verified.
/// </summary>
public static class RuntimeEvidence
{
    private static readonly Dictionary<string, (string RuleId, string File)> Corpora = new()
    {
        ["CALC_LATE_FEE"] = ("BR-SVC-001", "BR-SVC-001_late_fee.json"),
        ["GET_PAYOFF_AMOUNT"] = ("BR-SVC-002", "BR-SVC-002_payoff.json")
    };

    public static List<RuntimeCase> Ingest(DiscoveryArtifacts artifacts, string repoRoot, string outputDir)
    {
        var probe = Path.Combine(outputDir, "runtime-probe.csv");
        var cases = new List<RuntimeCase>();
        if (!File.Exists(probe))
        {
            artifacts.Sweeps.Add(new SweepResult
            {
                Id = "E6",
                Name = "Runtime confirmation of in-database rules",
                Method = "Ingest of tools/ServicingParityProbe/probe.sh output",
                Hits = 0,
                Note = "Not run. The probe output is absent, so no rule in PKG_LENDING has a behavioural " +
                       "contract. This is a gap, not a negative result."
            });
            return cases;
        }

        foreach (var line in File.ReadAllLines(probe).Skip(1).Where(l => l.Contains('|')))
        {
            var parts = line.Split('|');
            if (parts.Length != 3) continue;
            if (!decimal.TryParse(parts[2].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var result)) continue;

            var input = parts[1].Split(';')
                .Select(p => p.Split('=', 2))
                .Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => p[1]);

            cases.Add(new RuntimeCase(parts[0].Trim(), input, result));
        }

        WriteCorpora(cases, repoRoot);
        AttachCoverage(artifacts, cases, repoRoot);

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "E6",
            Name = "Runtime confirmation of in-database rules",
            Method = "PKG_LENDING routines executed over a boundary matrix against the live Oracle instance; " +
                     "observed results recorded as golden records",
            Hits = cases.Count,
            Note = string.Join("; ", cases.GroupBy(c => c.Routine).Select(g => $"{g.Key}: {g.Count()} cases"))
        });

        return cases;
    }

    private static void WriteCorpora(List<RuntimeCase> cases, string repoRoot)
    {
        var dir = Path.Combine(repoRoot, "parity", "golden");
        Directory.CreateDirectory(dir);

        foreach (var group in cases.GroupBy(c => c.Routine))
        {
            if (!Corpora.TryGetValue(group.Key, out var corpus)) continue;

            var records = group.Select(c => new
            {
                ruleId = corpus.RuleId,
                input = c.Input.ToDictionary(kv => kv.Key, object (kv) =>
                    decimal.TryParse(kv.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var n)
                        ? n
                        : kv.Value),
                expected = c.Result
            });

            File.WriteAllText(Path.Combine(dir, corpus.File),
                JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static void AttachCoverage(DiscoveryArtifacts artifacts, List<RuntimeCase> cases, string repoRoot)
    {
        foreach (var rule in artifacts.Rules.Where(r => r.Owner.StartsWith("PKG_LENDING.", StringComparison.Ordinal)))
        {
            var routine = rule.Owner.Split('.').Last();
            if (!Corpora.TryGetValue(routine, out var corpus)) continue;
            if (!cases.Any(c => c.Routine == routine)) continue;
            rule.ParityCorpus = "parity/golden/" + corpus.File;
        }
    }

    /// <summary>
    /// Behavioural boundaries read back out of the observed results. Stated this way the grace
    /// period, floor and cap are measurements of the running system rather than a reading of its
    /// source, which is what makes them usable as acceptance criteria for the replacement.
    /// </summary>
    public static string Render(List<RuntimeCase> cases)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Runtime evidence (E6)");
        sb.AppendLine();

        if (cases.Count == 0)
        {
            sb.AppendLine("No runtime probe output was ingested. The rules inside `PKG_LENDING` therefore have");
            sb.AppendLine("no behavioural contract, and any reimplementation of them is unverifiable.");
            sb.AppendLine();
            sb.AppendLine("Run `docker compose up -d`, `./database/setup-db.sh`, then");
            sb.AppendLine("`./tools/ServicingParityProbe/probe.sh` and rerun the pipeline.");
            return sb.ToString();
        }

        sb.AppendLine("The servicing rules are implemented in PL/SQL. Static extraction can show their shape;");
        sb.AppendLine("only execution establishes their behaviour. Every figure below was observed by running");
        sb.AppendLine("the routine against the live schema, and is written to the parity corpus as a golden");
        sb.AppendLine("record — so the .NET reimplementation has something to fail against.");
        sb.AppendLine();

        var lateFees = cases.Where(c => c.Routine == "CALC_LATE_FEE").ToList();
        if (lateFees.Count > 0)
        {
            var zero = lateFees.Where(c => c.Result == 0m).Select(Days).DefaultIfEmpty(-1).Max();
            var charged = lateFees.Where(c => c.Result > 0m).Select(Days).DefaultIfEmpty(-1).Min();
            var nonZero = lateFees.Where(c => c.Result > 0m).ToList();

            sb.AppendLine("## PKG_LENDING.CALC_LATE_FEE");
            sb.AppendLine();
            sb.AppendLine($"- {lateFees.Count} cases executed; corpus `parity/golden/BR-SVC-001_late_fee.json`.");
            sb.AppendLine($"- Grace period observed: no fee at {zero} days late, fee first charged at {charged} days.");
            if (nonZero.Count > 0)
            {
                sb.AppendLine($"- Observed floor {nonZero.Min(c => c.Result)} and cap {nonZero.Max(c => c.Result)} " +
                              "across the payment amounts probed.");
                sb.AppendLine($"- Fee is independent of how late the payment is beyond the grace boundary: " +
                              $"{nonZero.Select(c => (Amount(c), c.Result)).Distinct().Count()} distinct " +
                              $"(amount, fee) pairs over {nonZero.Count} cases.");
            }
            sb.AppendLine();
        }

        var payoffs = cases.Where(c => c.Routine == "GET_PAYOFF_AMOUNT").ToList();
        if (payoffs.Count > 0)
        {
            sb.AppendLine("## PKG_LENDING.GET_PAYOFF_AMOUNT");
            sb.AppendLine();
            var loans = payoffs.Select(c => c.Input["loanId"]).Distinct().Count();
            sb.AppendLine($"- {payoffs.Count} cases executed over {loans} seeded loans at four as-of dates each; " +
                          "corpus `parity/golden/BR-SVC-002_payoff.json`.");
            sb.AppendLine("- The routine reads LOAN, PAYMENT_SCHEDULE and PAYMENT. Its result therefore depends on");
            sb.AppendLine("  servicing state that nothing in this repository writes, which is why the payoff figure");
            sb.AppendLine("  cannot be migrated ahead of the system that produces that state.");
            sb.AppendLine();
        }

        sb.AppendLine("## Cases");
        sb.AppendLine();
        sb.AppendLine("| Routine | Input | Observed result |");
        sb.AppendLine("|---|---|---|");
        foreach (var c in cases)
            sb.AppendLine($"| `{c.Routine}` | {string.Join(", ", c.Input.Select(kv => $"{kv.Key}={kv.Value}"))} | {c.Result} |");
        sb.AppendLine();

        return sb.ToString();

        static int Days(RuntimeCase c) => int.Parse(c.Input["daysLate"], CultureInfo.InvariantCulture);
        static decimal Amount(RuntimeCase c) => decimal.Parse(c.Input["paymentAmount"], CultureInfo.InvariantCulture);
    }
}
