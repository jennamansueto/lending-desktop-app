using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Contoso.Discovery;

/// <summary>
/// A pointer back to the exact source construct a claim was derived from. Every node, edge and
/// rule in the artifact set carries at least one. An artifact without provenance is a defect.
/// </summary>
public sealed record Provenance(
    string File,
    int Line,
    string Matcher,
    string Snippet)
{
    public override string ToString() => $"{File}:{Line} ({Matcher})";
}

public enum NodeKind
{
    Screen,
    Handler,
    Method,
    DataAccessSite,
    Table,
    PlSqlRoutine,
    ConfigKey,
    ExternalSystem,
    Job,
    Queue
}

/// <summary>
/// Evidence classes are how an edge was <em>established</em>, carried end to end so that a
/// reviewer can reason about strength instead of an opaque confidence score.
/// </summary>
public enum EvidenceClass
{
    /// <summary>Direct call, resolved callee from the semantic model.</summary>
    E1,

    /// <summary>Modal screen navigation (<c>new XForm().ShowDialog()</c>). Structurally E1, but
    /// it is the spine of the journey graph, so it is typed separately.</summary>
    E1NAV,

    /// <summary>Shared-state handoff: writer of table T to reader of table T, refined by column
    /// and by status literal.</summary>
    E2,

    /// <summary>Message handoff (publisher routing key to consumer binding).</summary>
    E3,

    /// <summary>Scheduled trigger (job definition to invoked code).</summary>
    E4,

    /// <summary>External call (client site to endpoint).</summary>
    E5,

    /// <summary>Runtime-confirmed: observed executing against a live system.</summary>
    E6,

    /// <summary>SME-asserted. Authoritative, unverifiable by tooling.</summary>
    E7,

    /// <summary>Model-inferred with no structural evidence. NEVER enters the graph; quarantined
    /// into the unresolved register as a question.</summary>
    E8
}

public enum EdgeStatus
{
    Candidate,
    Accepted,
    Rejected
}

public sealed class Node
{
    public required string Id { get; init; }
    public required NodeKind Kind { get; init; }
    public required string Label { get; init; }
    public string? Owner { get; init; }
    public List<Provenance> Provenance { get; init; } = new();
    public Dictionary<string, string> Attributes { get; init; } = new();
}

public sealed class EdgeRank
{
    public required int Score { get; init; }
    public List<string> Reasons { get; init; } = new();
}

public sealed class Adjudication
{
    public required string Decision { get; init; }
    public required string By { get; init; }
    public required string Date { get; init; }
    public string? Note { get; init; }
}

public sealed class Edge
{
    public required string Id { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required EvidenceClass Class { get; init; }

    public required string Matcher { get; init; }
    public required string Label { get; init; }
    public List<Provenance> Provenance { get; init; } = new();
    public EdgeRank? Rank { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public EdgeStatus Status { get; set; } = EdgeStatus.Candidate;

    public Adjudication? Adjudication { get; set; }
}

/// <summary>
/// A decision table extracted deterministically from a band ladder or a keyed ternary chain.
/// Two rule sites are compared by diffing these, which is a comparison artifact rather than a
/// model's opinion that two snippets "look the same".
/// </summary>
public sealed class DecisionTable
{
    public required string Input { get; init; }
    public required List<DecisionRow> Rows { get; init; } = new();
}

public sealed record DecisionRow(string Condition, string Result);

public sealed class Rule
{
    public required string Id { get; init; }
    public required string Area { get; init; }
    public required string Statement { get; init; }
    public required string Owner { get; init; }
    public required string Matcher { get; init; }
    public List<string> Inputs { get; init; } = new();
    public List<string> Literals { get; init; } = new();

    /// <summary>Rounding and precision behaviour is a rule attribute here, not an implementation
    /// detail: the legacy code documents penny-for-penny compatibility as a requirement.</summary>
    public string? Rounding { get; set; }

    public DecisionTable? DecisionTable { get; init; }
    public required Provenance Provenance { get; init; }
    public string? ParityCorpus { get; set; }
}

public sealed class UnresolvedItem
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Question { get; init; }
    public required string Escalation { get; init; }
    public string Owner { get; init; } = "UNASSIGNED";
    public List<Provenance> Evidence { get; init; } = new();
}

public sealed class SweepResult
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Method { get; init; }
    public required int Hits { get; init; }

    /// <summary>True when the sweep ran and deliberately found nothing. A recorded zero is a
    /// result; an unrun sweep is not.</summary>
    public bool NegativeResult { get; init; }

    public List<string> Patterns { get; init; } = new();
    public string? Note { get; init; }
}

public sealed class DiscoveryArtifacts
{
    public string GeneratedAtUtc { get; set; } = DateTime.UtcNow.ToString("O");
    public List<SweepResult> Sweeps { get; } = new();
    public List<Node> Nodes { get; } = new();
    public List<Edge> Edges { get; } = new();
    public List<Rule> Rules { get; } = new();
    public List<UnresolvedItem> Unresolved { get; } = new();
    public List<SqlStatement> SqlStatements { get; } = new();
    public List<TableDefinition> Schema { get; } = new();
    public List<EquivalenceFinding> Equivalence { get; } = new();

    public Node? NodeById(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    public void AddNode(Node node)
    {
        var existing = NodeById(node.Id);
        if (existing is null)
        {
            Nodes.Add(node);
            return;
        }

        foreach (var p in node.Provenance.Where(p => !existing.Provenance.Contains(p)))
            existing.Provenance.Add(p);
        foreach (var kv in node.Attributes)
            existing.Attributes[kv.Key] = kv.Value;
    }
}

public sealed class SqlStatement
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Text { get; init; }
    public List<string> Tables { get; init; } = new();
    public List<string> Columns { get; init; } = new();
    public List<string> BindVariables { get; init; } = new();
    public List<string> StatusLiterals { get; init; } = new();
    public required string SiteId { get; init; }
    public required Provenance Provenance { get; init; }

    /// <summary>
    /// "production" or "seed-tooling". Seed scripts write tables that the application itself never
    /// writes, so counting them as writers would erase exactly the gap this pipeline exists to find.
    /// They are kept and labelled rather than discarded.
    /// </summary>
    public string Classification { get; init; } = "production";

    public bool IsProduction => Classification == "production";
}

public sealed class ColumnDefinition
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public bool NotNull { get; init; }
    public string? References { get; init; }
    public List<string> CheckValues { get; init; } = new();
    public string? Default { get; init; }
}

public sealed class TableDefinition
{
    public required string Name { get; init; }
    public List<ColumnDefinition> Columns { get; init; } = new();
    public required Provenance Provenance { get; init; }
}

public sealed class EquivalenceFinding
{
    public required string Id { get; init; }
    public required string Verdict { get; init; }
    public required string LeftRuleId { get; init; }
    public required string RightRuleId { get; init; }
    public required string Summary { get; init; }
    public List<string> Differences { get; init; } = new();
}

public static class Ids
{
    /// <summary>
    /// Content-addressed identifiers. Deliberately not derived from line numbers: discovery is
    /// rerun two or three times against a moving codebase, and an ID that changes when a line
    /// moves destroys the diff and silently discards prior adjudications.
    /// </summary>
    public static string Hash(params string[] parts)
    {
        var joined = string.Join("|", parts.Select(Normalize));
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(joined));
        return Convert.ToHexString(bytes)[..8].ToLowerInvariant();
    }

    public static string Normalize(string s) =>
        string.Join(' ', (s ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Write(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, Options) + "\n");
    }

    public static T? Read<T>(string path) where T : class =>
        File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null;
}
