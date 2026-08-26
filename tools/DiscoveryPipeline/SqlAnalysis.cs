using System.Text.RegularExpressions;

namespace Contoso.Discovery;

/// <summary>
/// Oracle-dialect statement analysis, sufficient for the statement shapes this codebase uses
/// (literal SQL with named binds). It is deliberately conservative: anything it cannot resolve is
/// reported as unresolved rather than guessed, because a wrong table attribution silently
/// produces a wrong E2 edge.
/// </summary>
public static partial class SqlAnalysis
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT","FROM","WHERE","INSERT","INTO","VALUES","UPDATE","SET","DELETE","JOIN","INNER",
        "LEFT","RIGHT","FULL","OUTER","ON","GROUP","BY","ORDER","HAVING","AND","OR","NOT","NULL",
        "AS","DISTINCT","COUNT","SUM","MIN","MAX","AVG","NVL","ROUND","SYSDATE","EXISTS","IN",
        "BETWEEN","LIKE","ASC","DESC","UNION","ALL","CASE","WHEN","THEN","ELSE","END","IS",
        "NEXTVAL","CURRVAL","DUAL","MERGE","USING","RETURNING","FETCH","ROWNUM","ADD_MONTHS",
        "POWER","DECODE","TRUNC","TO_DATE","TO_CHAR","UPPER","LOWER","COMMIT","BEGIN","DECLARE"
    };

    public static string Classify(string sql)
    {
        var t = sql.TrimStart();
        if (t.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)) return "SELECT";
        if (t.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)) return "INSERT";
        if (t.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)) return "UPDATE";
        if (t.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)) return "DELETE";
        if (t.StartsWith("MERGE", StringComparison.OrdinalIgnoreCase)) return "MERGE";
        return "UNKNOWN";
    }

    public static bool IsWrite(string kind) => kind is "INSERT" or "UPDATE" or "DELETE" or "MERGE";

    /// <summary>Tables referenced, split by whether the statement reads or writes them.</summary>
    public static (List<string> Read, List<string> Written) Tables(string sql)
    {
        var read = new List<string>();
        var written = new List<string>();
        var clean = StripStrings(sql);

        foreach (Match m in FromJoinRegex().Matches(clean))
            AddTable(read, m.Groups["t"].Value);

        foreach (Match m in InsertIntoRegex().Matches(clean))
            AddTable(written, m.Groups["t"].Value);

        foreach (Match m in UpdateRegex().Matches(clean))
            AddTable(written, m.Groups["t"].Value);

        foreach (Match m in DeleteFromRegex().Matches(clean))
        {
            AddTable(written, m.Groups["t"].Value);
            read.Remove(m.Groups["t"].Value.ToUpperInvariant());
        }

        return (read, written);
    }

    private static void AddTable(List<string> into, string raw)
    {
        var name = raw.Trim().ToUpperInvariant();
        if (name.Length == 0 || Keywords.Contains(name) || name == "DUAL") return;
        if (!into.Contains(name)) into.Add(name);
    }

    /// <summary>Column identifiers, alias-stripped. Over-approximate by design; used to refine
    /// E2 edges, where a superset weakens ranking but never fabricates an edge.</summary>
    public static List<string> Columns(string sql)
    {
        // Bind placeholders are removed before identifier scanning: ":bid" is a parameter name, and
        // reading it as a column invents columns that no table has.
        var clean = BindRegex().Replace(StripStrings(sql), " ? ");

        // "SELECT x INTO v_local FROM t" — the INTO targets are PL/SQL variables, not columns, and
        // letting them through pollutes the E2 column-overlap signal with names that no table has.
        if (Classify(clean) == "SELECT")
            clean = SelectIntoRegex().Replace(clean, " FROM ");

        var (read, written) = Tables(sql);
        var aliases = AliasRegex().Matches(clean)
            .Select(m => m.Groups["a"].Value.ToUpperInvariant())
            .Where(a => !Keywords.Contains(a))
            .ToHashSet();

        var cols = new List<string>();
        foreach (Match m in IdentifierRegex().Matches(clean))
        {
            var raw = m.Value;
            var name = (raw.Contains('.') ? raw[(raw.LastIndexOf('.') + 1)..] : raw).ToUpperInvariant();
            if (Keywords.Contains(name) || name.StartsWith("SEQ_") || name.StartsWith("PKG_")) continue;
            if (aliases.Contains(name)) continue;
            if (name.StartsWith("V_") || name.StartsWith("P_")) continue; // PL/SQL local / parameter convention
            if (read.Contains(name) || written.Contains(name)) continue;
            if (!cols.Contains(name)) cols.Add(name);
        }
        return cols;
    }

    public static List<string> BindVariables(string sql) =>
        BindRegex().Matches(StripStrings(sql)).Select(m => m.Groups["b"].Value).Distinct().ToList();

    /// <summary>
    /// String literals written into or compared against a STATUS-like column. These are the
    /// highest-specificity join key available for E2, so they are extracted explicitly rather
    /// than lumped in with other literals.
    /// </summary>
    public static List<string> StatusLiterals(string sql)
    {
        var results = new List<string>();
        var kind = Classify(sql);

        if (kind == "INSERT")
        {
            var colMatch = InsertColumnListRegex().Match(sql);
            var valMatch = InsertValuesRegex().Match(sql);
            if (colMatch.Success && valMatch.Success)
            {
                var cols = SplitTopLevel(colMatch.Groups["cols"].Value);
                var vals = SplitTopLevel(valMatch.Groups["vals"].Value);
                if (cols.Count == vals.Count)
                {
                    for (var i = 0; i < cols.Count; i++)
                    {
                        if (!cols[i].Trim().ToUpperInvariant().Contains("STATUS")) continue;
                        var v = vals[i].Trim();
                        if (v.StartsWith('\'') && v.EndsWith('\'')) results.Add(v.Trim('\''));
                    }
                }
            }
        }

        foreach (Match m in StatusComparisonRegex().Matches(sql))
            if (!results.Contains(m.Groups["v"].Value))
                results.Add(m.Groups["v"].Value);

        return results;
    }

    public static List<string> SplitTopLevel(string list)
    {
        var parts = new List<string>();
        var depth = 0;
        var current = new System.Text.StringBuilder();
        foreach (var c in list)
        {
            switch (c)
            {
                case '(': depth++; current.Append(c); break;
                case ')': depth--; current.Append(c); break;
                case ',' when depth == 0: parts.Add(current.ToString()); current.Clear(); break;
                default: current.Append(c); break;
            }
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }

    private static string StripStrings(string sql) => StringLiteralRegex().Replace(sql, "''");

    [GeneratedRegex(@"'[^']*'")]
    private static partial Regex StringLiteralRegex();

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+(?<t>[A-Za-z_][A-Za-z0-9_$#]*)", RegexOptions.IgnoreCase)]
    private static partial Regex FromJoinRegex();

    [GeneratedRegex(@"\bINSERT\s+INTO\s+(?<t>[A-Za-z_][A-Za-z0-9_$#]*)", RegexOptions.IgnoreCase)]
    private static partial Regex InsertIntoRegex();

    [GeneratedRegex(@"\bUPDATE\s+(?<t>[A-Za-z_][A-Za-z0-9_$#]*)", RegexOptions.IgnoreCase)]
    private static partial Regex UpdateRegex();

    [GeneratedRegex(@"\bDELETE\s+FROM\s+(?<t>[A-Za-z_][A-Za-z0-9_$#]*)", RegexOptions.IgnoreCase)]
    private static partial Regex DeleteFromRegex();

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_$#]*(?:\.[A-Za-z_][A-Za-z0-9_$#]*)?")]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@":(?<b>[A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex BindRegex();

    [GeneratedRegex(@"INSERT\s+INTO\s+[A-Za-z0-9_$#]+\s*\((?<cols>[^)]*)\)", RegexOptions.IgnoreCase)]
    private static partial Regex InsertColumnListRegex();

    [GeneratedRegex(@"VALUES\s*\((?<vals>.*)\)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex InsertValuesRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9_$#.]*STATUS\s*(?:=|\bIN\b\s*\()\s*'(?<v>[^']*)'", RegexOptions.IgnoreCase)]
    private static partial Regex StatusComparisonRegex();

    [GeneratedRegex(@"\bINTO\b[\s\S]*?\bFROM\b", RegexOptions.IgnoreCase)]
    private static partial Regex SelectIntoRegex();

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+[A-Za-z_][A-Za-z0-9_$#]*\s+(?<a>[A-Za-z][A-Za-z0-9_]*)", RegexOptions.IgnoreCase)]
    private static partial Regex AliasRegex();
}
