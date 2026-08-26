using System.Text.RegularExpressions;

namespace Contoso.Discovery;

/// <summary>
/// S6 (schema and constraints) and the PL/SQL half of S4/S5/S12.
///
/// The adaptation that matters here: PL/SQL package bodies are treated as first-class
/// data-access sites and rule sites, not as opaque endpoints. A sweep that only parses SQL
/// strings found in C# misses every table the in-database logic touches — a third of the read
/// set in this codebase — and misses the business rules that are hardest to migrate.
/// </summary>
public static partial class DatabaseSweeps
{
    public static void SweepSchema(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var files = Directory.GetFiles(Path.Combine(repoRoot, "database"), "*.sql", SearchOption.AllDirectories)
            .Where(f => !f.Contains("/seed/"))
            .OrderBy(f => f)
            .ToList();

        var tableCount = 0;
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var rel = Paths.Rel(repoRoot, file);
            foreach (Match m in CreateTableRegex().Matches(text))
            {
                var name = m.Groups["t"].Value.ToUpperInvariant();
                var body = m.Groups["body"].Value;
                var line = Paths.LineOf(text, m.Index);
                var table = new TableDefinition
                {
                    Name = name,
                    Provenance = new Provenance(rel, line, "S6.CreateTable", $"CREATE TABLE {name}")
                };

                foreach (var raw in SqlAnalysis.SplitTopLevel(body))
                {
                    var col = raw.Trim();
                    if (col.Length == 0) continue;
                    if (col.StartsWith("CONSTRAINT", StringComparison.OrdinalIgnoreCase)) continue;
                    var parts = col.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;

                    var refMatch = ReferencesRegex().Match(col);
                    var checkMatch = CheckInRegex().Match(col);
                    var defaultMatch = DefaultRegex().Match(col);

                    table.Columns.Add(new ColumnDefinition
                    {
                        Name = parts[0].ToUpperInvariant(),
                        Type = parts[1].ToUpperInvariant(),
                        NotNull = col.Contains("NOT NULL", StringComparison.OrdinalIgnoreCase),
                        References = refMatch.Success ? refMatch.Groups["r"].Value.ToUpperInvariant() : null,
                        Default = defaultMatch.Success ? defaultMatch.Groups["d"].Value.Trim() : null,
                        CheckValues = checkMatch.Success
                            ? checkMatch.Groups["vals"].Value.Split(',')
                                .Select(v => v.Trim().Trim('\'')).Where(v => v.Length > 0).ToList()
                            : new List<string>()
                    });
                }

                artifacts.Schema.Add(table);
                artifacts.AddNode(new Node
                {
                    Id = "table:" + name,
                    Kind = NodeKind.Table,
                    Label = name,
                    Provenance = { table.Provenance },
                    Attributes = { ["columns"] = string.Join(",", table.Columns.Select(c => c.Name)) }
                });
                tableCount++;
            }
        }

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S6",
            Name = "Schema and constraint pull",
            Method = "DDL parse of database/*.sql (CREATE TABLE, REFERENCES, CHECK IN, DEFAULT)",
            Hits = tableCount,
            Note = "Schema is in the repository as DDL, so this is a file parse rather than a live " +
                   "DBA_* pull. No triggers and no CREATE JOB exist in the DDL."
        });
    }

    /// <summary>Routines in PL/SQL package bodies, the SQL they execute, and the rules they encode.</summary>
    public static void SweepPlSql(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var files = Directory.GetFiles(Path.Combine(repoRoot, "database"), "*.sql", SearchOption.AllDirectories)
            .OrderBy(f => f).ToList();

        var routineCount = 0;
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var rel = Paths.Rel(repoRoot, file);
            var isSeed = rel.Contains("/seed/");
            var packageName = PackageBodyRegex().Match(text) is { Success: true } pm
                ? pm.Groups["p"].Value.ToUpperInvariant()
                : null;

            foreach (Match m in RoutineRegex().Matches(text))
            {
                var name = m.Groups["n"].Value.ToUpperInvariant();
                var qualified = packageName is null ? name : packageName + "." + name;
                var line = Paths.LineOf(text, m.Index);
                var body = BodyOf(text, m.Index, m.Groups["n"].Value);
                var nodeId = "plsql:" + qualified;

                artifacts.AddNode(new Node
                {
                    Id = nodeId,
                    Kind = NodeKind.PlSqlRoutine,
                    Label = qualified,
                    Owner = rel,
                    Provenance = { new Provenance(rel, line, "S4.PlSqlRoutine", m.Value.Trim()) },
                    Attributes =
                    {
                        ["kind"] = m.Groups["k"].Value.ToUpperInvariant(),
                        ["classification"] = isSeed ? "seed-tooling" : "in-database-business-logic"
                    }
                });
                routineCount++;

                foreach (var (stmt, offset) in EmbeddedStatements(body))
                {
                    var (read, written) = SqlAnalysis.Tables(stmt);
                    if (read.Count == 0 && written.Count == 0) continue;
                    var stmtLine = line + Paths.LineOf(body, offset) - 1;
                    var prov = new Provenance(rel, stmtLine, "S5.PlSqlEmbeddedSql", Truncate(stmt));
                    artifacts.SqlStatements.Add(new SqlStatement
                    {
                        Id = "sql:" + Ids.Hash(qualified, stmt),
                        Kind = SqlAnalysis.Classify(stmt),
                        Text = Ids.Normalize(stmt),
                        Tables = read.Concat(written).Distinct().ToList(),
                        Columns = SqlAnalysis.Columns(stmt),
                        BindVariables = SqlAnalysis.BindVariables(stmt),
                        StatusLiterals = SqlAnalysis.StatusLiterals(stmt),
                        SiteId = nodeId,
                        Classification = isSeed ? "seed-tooling" : "production",
                        Provenance = prov
                    });
                }

                if (!isSeed)
                    ExtractPlSqlRules(artifacts, qualified, body, rel, line);
            }
        }

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S4b/S5b",
            Name = "PL/SQL routine and embedded-SQL extraction",
            Method = "Package-body parse: FUNCTION/PROCEDURE blocks, SELECT INTO / DML inside bodies",
            Hits = routineCount,
            Note = "Adaptation: in-database logic is a data-access site, not an opaque endpoint."
        });
    }

    /// <summary>
    /// S6b — DML in seed and setup scripts, captured and labelled as seed tooling. Recording it is
    /// what allows the table×writer matrix to say "the only thing that has ever written this table
    /// is a seed script", which is a much stronger statement than the table simply being absent.
    /// </summary>
    public static void SweepSeedScripts(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var databaseDir = Path.Combine(repoRoot, "database");
        if (!Directory.Exists(databaseDir)) return;

        var statementCount = 0;
        foreach (var file in Directory.GetFiles(databaseDir, "*.sql", SearchOption.AllDirectories).OrderBy(f => f))
        {
            var text = File.ReadAllText(file);
            var rel = Paths.Rel(repoRoot, file);

            // Files with routines are handled by the package-body sweep; parsing them again here
            // would double-count every statement inside a body.
            if (RoutineRegex().IsMatch(text) || rel.Contains("schema")) continue;

            var nodeId = "script:" + rel;
            artifacts.AddNode(new Node
            {
                Id = nodeId,
                Kind = NodeKind.PlSqlRoutine,
                Label = rel,
                Owner = rel,
                Provenance = { new Provenance(rel, 1, "S6b.SeedScript", rel) },
                Attributes = { ["classification"] = "seed-tooling" }
            });

            var offset = 0;
            foreach (var raw in text.Split(';'))
            {
                var start = StatementStartRegex().Match(raw);
                if (start.Success)
                {
                    var stmt = raw[start.Index..].Trim();
                    var (read, written) = SqlAnalysis.Tables(stmt);
                    if (SqlAnalysis.Classify(stmt) != "UNKNOWN" && (read.Count > 0 || written.Count > 0))
                    {
                        artifacts.SqlStatements.Add(new SqlStatement
                        {
                            Id = "sql:" + Ids.Hash(rel, stmt),
                            Kind = SqlAnalysis.Classify(stmt),
                            Text = Ids.Normalize(stmt),
                            Tables = read.Concat(written).Distinct().ToList(),
                            Columns = SqlAnalysis.Columns(stmt),
                            StatusLiterals = SqlAnalysis.StatusLiterals(stmt),
                            SiteId = nodeId,
                            Classification = "seed-tooling",
                            Provenance = new Provenance(rel, Paths.LineOf(text, offset + start.Index),
                                "S6b.SeedScriptDml", Truncate(stmt))
                        });
                        statementCount++;
                    }
                }
                offset += raw.Length + 1;
            }
        }

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S6b",
            Name = "Seed and setup script DML (added)",
            Method = "Statement split over database/**/*.sql files that contain no routine definitions",
            Hits = statementCount,
            Note = "Labelled seed-tooling and excluded from the application write set, so that a table " +
                   "written only by seed data is still reported as having no application writer."
        });
    }

    private static void ExtractPlSqlRules(DiscoveryArtifacts artifacts, string routine, string body, string rel, int startLine)
    {
        foreach (Match m in PlSqlThresholdRegex().Matches(body))
        {
            var condition = Ids.Normalize(m.Groups["cond"].Value);
            var line = startLine + Paths.LineOf(body, m.Index) - 1;
            artifacts.Rules.Add(new Rule
            {
                Id = "BR-SVC-" + Ids.Hash(routine, condition),
                Area = "Servicing",
                Statement = $"In {routine}: when {condition}, {Ids.Normalize(m.Groups["then"].Value)}.",
                Owner = routine,
                Matcher = "S12.PlSqlThreshold",
                Literals = NumberRegex().Matches(condition + " " + m.Groups["then"].Value)
                    .Select(x => x.Value).Distinct().ToList(),
                Provenance = new Provenance(rel, line, "S12.PlSqlThreshold", Truncate(m.Value))
            });
        }

        foreach (Match m in PlSqlRoundRegex().Matches(body))
        {
            var line = startLine + Paths.LineOf(body, m.Index) - 1;
            artifacts.Rules.Add(new Rule
            {
                Id = "BR-SVC-" + Ids.Hash(routine, m.Value),
                Area = "Servicing",
                Statement = $"In {routine}: {Ids.Normalize(m.Value)}.",
                Owner = routine,
                Matcher = "S12.PlSqlRounding",
                Rounding = "Oracle ROUND(x, 2) — half-away-from-zero; differs from IEEE/banker's rounding " +
                           "and from .NET default MidpointRounding.ToEven",
                Provenance = new Provenance(rel, line, "S12.PlSqlRounding", Truncate(m.Value))
            });
        }
    }

    /// <summary>
    /// Coded values present in seeded data, keyed by TABLE.COLUMN. Used to detect values that no
    /// code path produces — an absence signal, which at this scale is stronger than fan-out. The
    /// column is resolved positionally against the schema rather than by name resemblance: seeded
    /// inserts are positional, and guessing the column attributes product codes to the status
    /// column and invents state transitions that were never in the data.
    /// </summary>
    public static Dictionary<string, List<string>> SeedCodedValues(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var result = new Dictionary<string, List<string>>();
        var seedDir = Path.Combine(repoRoot, "database", "seed");
        if (!Directory.Exists(seedDir)) return result;

        foreach (var file in Directory.GetFiles(seedDir, "*.sql"))
        {
            foreach (Match m in SeedInsertRegex().Matches(File.ReadAllText(file)))
            {
                var table = m.Groups["t"].Value.ToUpperInvariant();
                var columns = artifacts.Schema.FirstOrDefault(t => t.Name == table)?.Columns;
                if (columns is null) continue;

                var values = SqlAnalysis.SplitTopLevel(m.Groups["vals"].Value).ToList();
                if (values.Count != columns.Count) continue;

                for (var i = 0; i < values.Count; i++)
                {
                    var trimmed = values[i].Trim();
                    if (!trimmed.StartsWith('\'') || !trimmed.EndsWith('\'')) continue;
                    var literal = trimmed.Trim('\'');
                    if (!UpperTokenRegex().IsMatch(literal)) continue;

                    var key = $"{table}.{columns[i].Name}";
                    if (!result.TryGetValue(key, out var list)) result[key] = list = new List<string>();
                    if (!list.Contains(literal)) list.Add(literal);
                }
            }
        }
        return result;
    }

    /// <summary>
    /// SQL executed inside a routine body. Statements are found within each ';'-delimited chunk
    /// rather than at its start, because in PL/SQL a statement is routinely preceded by control
    /// flow ("IF v_balance IS NULL THEN SELECT ...") and anchoring on the chunk start silently
    /// drops every conditional read.
    /// </summary>
    private static IEnumerable<(string Statement, int Offset)> EmbeddedStatements(string body)
    {
        var offset = 0;
        foreach (var raw in body.Split(';'))
        {
            var start = StatementStartRegex().Match(raw);
            if (start.Success)
            {
                var stmt = raw[start.Index..].Trim();
                if (stmt.Length > 0 && SqlAnalysis.Classify(stmt) != "UNKNOWN")
                    yield return (stmt, offset + start.Index);
            }
            offset += raw.Length + 1;
        }
    }

    /// <summary>
    /// A routine body runs to its matching "END &lt;name&gt;", not to the first "END": bodies here
    /// contain END IF, and stopping at one truncates the routine and loses the statements after it.
    /// </summary>
    private static string BodyOf(string text, int index, string routineName)
    {
        var next = RoutineRegex().Match(text, index + 1);
        var limit = next.Success ? next.Index : text.Length;
        var end = Regex.Match(text[index..limit], @"\bEND\s+" + Regex.Escape(routineName) + @"\s*;",
            RegexOptions.IgnoreCase);
        return end.Success ? text.Substring(index, end.Index) : text[index..limit];
    }

    private static string Truncate(string s) =>
        Ids.Normalize(s).Length <= 160 ? Ids.Normalize(s) : Ids.Normalize(s)[..160] + " …";

    [GeneratedRegex(@"CREATE\s+TABLE\s+(?<t>[A-Za-z0-9_$#]+)\s*\((?<body>[\s\S]*?)\n\);", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableRegex();

    [GeneratedRegex(@"REFERENCES\s+(?<r>[A-Za-z0-9_$#]+\s*\([A-Za-z0-9_$#]+\))", RegexOptions.IgnoreCase)]
    private static partial Regex ReferencesRegex();

    [GeneratedRegex(@"CHECK\s*\([^)]*IN\s*\((?<vals>[^)]*)\)", RegexOptions.IgnoreCase)]
    private static partial Regex CheckInRegex();

    [GeneratedRegex(@"DEFAULT\s+(?<d>'[^']*'|[A-Za-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DefaultRegex();

    [GeneratedRegex(@"CREATE\s+OR\s+REPLACE\s+PACKAGE\s+BODY\s+(?<p>[A-Za-z0-9_$#]+)", RegexOptions.IgnoreCase)]
    private static partial Regex PackageBodyRegex();

    [GeneratedRegex(@"^\s*(?<k>FUNCTION|PROCEDURE)\s+(?<n>[A-Za-z0-9_$#]+)\s*(\(|IS\b|RETURN\b)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex RoutineRegex();

    [GeneratedRegex(@"\bIF\s+(?<cond>[^\n]+?)\s+THEN\s*(?<then>[^;]*);", RegexOptions.IgnoreCase)]
    private static partial Regex PlSqlThresholdRegex();

    [GeneratedRegex(@"ROUND\s*\([^;]*?\)", RegexOptions.IgnoreCase)]
    private static partial Regex PlSqlRoundRegex();

    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"INSERT\s+INTO\s+(?<t>[A-Za-z0-9_$#]+)\s+VALUES\s*\((?<vals>[^;]*)\)\s*;", RegexOptions.IgnoreCase)]
    private static partial Regex SeedInsertRegex();

    [GeneratedRegex(@"^[A-Z][A-Z_ ]*$")]
    private static partial Regex UpperTokenRegex();

    [GeneratedRegex(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StatementStartRegex();
}

public static class Paths
{
    public static string Rel(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    public static int LineOf(string text, int index) =>
        text[..Math.Min(index, text.Length)].Count(c => c == '\n') + 1;

    /// <summary>
    /// The pipeline's own sources and outputs are not part of the system under discovery. Without
    /// this, the pattern sweeps match their own pattern lists and report the tool as evidence.
    /// </summary>
    public static bool IsSubjectOfDiscovery(string root, string path)
    {
        var rel = Rel(root, path);
        return !rel.StartsWith("tools/DiscoveryPipeline/")
               && !rel.StartsWith("discovery/")
               && !rel.Contains("/obj/")
               && !rel.Contains("/bin/")
               && !rel.StartsWith(".git/");
    }
}
