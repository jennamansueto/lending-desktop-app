namespace Contoso.Discovery;

public sealed class AdjudicationOverlay
{
    public List<AdjudicationRecord> Decisions { get; init; } = new();
    public List<AssertedEdge> AssertedEdges { get; init; } = new();
}

public sealed class AdjudicationRecord
{
    public required string EdgeId { get; init; }
    public required string Decision { get; init; }
    public required string By { get; init; }
    public required string Date { get; init; }
    public string? Note { get; init; }
}

public sealed class AssertedEdge
{
    public required string From { get; init; }
    public required string To { get; init; }
    public required string Label { get; init; }
    public required string By { get; init; }
    public required string Date { get; init; }
}

/// <summary>
/// Phase B — flow reconstruction. Nodes come from Phase A; this produces the edges, and edges are
/// the part that cannot be checked by local inspection, so every one of them is derived rather
/// than proposed. E8 is generated deliberately and then refused entry to the graph.
/// </summary>
public sealed class PhaseB
{
    private readonly DiscoveryArtifacts _artifacts;
    private readonly CodeSweeps _code;

    public PhaseB(DiscoveryArtifacts artifacts, CodeSweeps code)
    {
        _artifacts = artifacts;
        _code = code;
    }

    /// <summary>E1 from handlers to the boundary nodes they reach, including across the
    /// C#/PL-SQL boundary where a stored-procedure name is a resolvable literal.</summary>
    public void DeriveCallEdges(List<DataAccessSite> sites)
    {
        foreach (var site in sites)
        {
            var handler = _code.Handlers.FirstOrDefault(h => Reaches(HandlerMethodId(h), site.EnclosingMethodId));
            if (handler is not null)
            {
                _artifacts.Edges.Add(new Edge
                {
                    Id = "edge:" + Ids.Hash(handler.Id, site.Id, "E1"),
                    From = handler.Id,
                    To = site.Id,
                    Class = EvidenceClass.E1,
                    Matcher = "B2.EntryPointExpansion",
                    Label = site.IsStoredProcedure ? $"calls {site.CommandText}" : SqlAnalysis.Classify(site.CommandText),
                    Provenance = { handler.Provenance, site.Provenance },
                    Rank = new EdgeRank { Score = 100, Reasons = { "resolved call chain from handler to data-access site" } }
                });
            }

            if (!site.IsStoredProcedure) continue;

            var routineId = "plsql:" + site.CommandText.ToUpperInvariant();
            if (_artifacts.NodeById(routineId) is null) continue;

            _artifacts.Edges.Add(new Edge
            {
                Id = "edge:" + Ids.Hash(site.Id, routineId, "xlang"),
                From = site.Id,
                To = routineId,
                Class = EvidenceClass.E1,
                Matcher = "S4b.CrossLanguageCall",
                Label = "stored-procedure call",
                Provenance = { site.Provenance },
                Rank = new EdgeRank
                {
                    Score = 100,
                    Reasons = { "literal routine name + CommandType.StoredProcedure resolved to a package body in this repository" }
                }
            });
        }
    }

    /// <summary>
    /// E2 — shared-state handoff. Ranking is by match specificity, but the fan-out penalty from the
    /// source methodology is replaced with orphan detection: with five tables, the informative
    /// signal is a missing counterpart, not a crowded one.
    /// </summary>
    public void DeriveSharedStateEdges()
    {
        var writers = _artifacts.SqlStatements.Where(s => s.IsProduction && SqlAnalysis.IsWrite(s.Kind)).ToList();
        var readers = _artifacts.SqlStatements.Where(s => s.IsProduction && !SqlAnalysis.IsWrite(s.Kind)).ToList();

        foreach (var writer in writers)
        foreach (var reader in readers)
        {
            var sharedTables = writer.Tables.Intersect(reader.Tables).ToList();
            if (sharedTables.Count == 0) continue;

            var sharedColumns = writer.Columns.Intersect(reader.Columns).ToList();
            var sharedStatus = writer.StatusLiterals.Intersect(reader.StatusLiterals).ToList();

            var score = 10;
            var reasons = new List<string> { $"shared table(s): {string.Join(", ", sharedTables)}" };
            if (sharedColumns.Count > 0)
            {
                score += 30;
                reasons.Add($"shared column(s): {string.Join(", ", sharedColumns)}");
            }
            if (sharedStatus.Count > 0)
            {
                score += 50;
                reasons.Add($"matching status literal(s): {string.Join(", ", sharedStatus)}");
            }

            _artifacts.Edges.Add(new Edge
            {
                Id = "edge:" + Ids.Hash(writer.SiteId, reader.SiteId, "E2"),
                From = writer.SiteId,
                To = reader.SiteId,
                Class = EvidenceClass.E2,
                Matcher = "B4.WriterReaderJoin",
                Label = $"via {string.Join(", ", sharedTables)}",
                Provenance = { writer.Provenance, reader.Provenance },
                Rank = new EdgeRank { Score = score, Reasons = reasons }
            });
        }
    }

    /// <summary>
    /// Absence detection. Every finding here is a gap in the graph rather than an edge, which is
    /// the whole point: the pipeline is built so its failure mode is a visible hole.
    /// </summary>
    public void DetectOrphans(Dictionary<string, List<string>> seedCodedValues)
    {
        var writtenTables = _artifacts.SqlStatements.Where(s => s.IsProduction && SqlAnalysis.IsWrite(s.Kind))
            .SelectMany(s => s.Tables).Distinct().ToList();
        var readTables = _artifacts.SqlStatements.Where(s => s.IsProduction && !SqlAnalysis.IsWrite(s.Kind))
            .SelectMany(s => s.Tables).Distinct().ToList();
        var schemaTables = _artifacts.Schema.Select(t => t.Name).ToList();

        foreach (var table in writtenTables.Except(readTables))
        {
            var evidence = _artifacts.SqlStatements.Where(s => s.Tables.Contains(table)).Select(s => s.Provenance).ToList();
            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("orphan-writer", table),
                Kind = "orphan-writer",
                Question = $"{table} is written by this application and read by nothing in it. What consumes " +
                           $"{table}, and is that consumer in the migration slice or outside it?",
                Escalation = "SME",
                Evidence = evidence
            });
        }

        foreach (var table in readTables.Except(writtenTables))
        {
            var evidence = _artifacts.SqlStatements.Where(s => s.Tables.Contains(table)).Select(s => s.Provenance).ToList();
            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("orphan-reader", table),
                Kind = "orphan-reader",
                Question = $"{table} is read by this application but written by nothing in it. Which system " +
                           $"populates {table}? Until that is answered the write set of the slice is unbounded.",
                Escalation = "SME",
                Evidence = evidence
            });
        }

        foreach (var table in schemaTables.Except(readTables).Except(writtenTables))
        {
            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("untouched-table", table),
                Kind = "untouched-table",
                Question = $"{table} exists in the schema but no code path in this repository reads or writes it. " +
                           "Confirm which system owns it.",
                Escalation = "SME",
                Evidence = { _artifacts.Schema.First(t => t.Name == table).Provenance }
            });
        }

        // Status values that exist in the data or the schema's CHECK constraints but that no code
        // path produces. These are the states the journey passes through with no visible actor.
        var produced = _artifacts.SqlStatements.Where(s => s.IsProduction)
            .SelectMany(s => s.StatusLiterals).Distinct().ToList();

        foreach (var (key, literals) in seedCodedValues.Where(kv => kv.Key.Contains("STATUS")))
        foreach (var literal in literals.Except(produced))
        {
            var table = key.Split('.')[0];
            if (!schemaTables.Contains(table)) continue;

            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("unproduced-status", key, literal),
                Kind = "unproduced-status-value",
                Question = $"{key} takes the value '{literal}' in seeded data, but no statement in this " +
                           $"repository ever writes it. Which actor performs the transition to '{literal}'?",
                Escalation = "SME",
                Evidence = { _artifacts.Schema.First(t => t.Name == table).Provenance }
            });
        }
    }

    /// <summary>
    /// The E8 quarantine. Connections a model would find it natural to assert are generated here
    /// explicitly, typed E8, and then written to the register as questions instead of the graph.
    /// The register is the deliverable; the absence of these edges is the guarantee.
    /// </summary>
    public int QuarantineInferredEdges()
    {
        var quarantined = 0;
        var writtenTables = _artifacts.SqlStatements.Where(s => s.IsProduction && SqlAnalysis.IsWrite(s.Kind))
            .SelectMany(s => s.Tables).Distinct().ToList();
        var readTables = _artifacts.SqlStatements.Where(s => s.IsProduction && !SqlAnalysis.IsWrite(s.Kind))
            .SelectMany(s => s.Tables).Distinct().ToList();

        // The temptation is a table this application fills and a table it only ever reads: the
        // narrative "the application submits an application and it becomes a loan" writes itself.
        // It is generated here so that it can be visibly refused.
        foreach (var source in writtenTables.Except(readTables))
        foreach (var target in readTables.Except(writtenTables))
        {
            var fk = _artifacts.Schema.FirstOrDefault(t => t.Name == target)?.Columns
                .FirstOrDefault(c => c.References is not null &&
                                     c.References.StartsWith(source, StringComparison.OrdinalIgnoreCase));

            quarantined++;
            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("e8", source, target),
                Kind = "inferred-edge-refused",
                Question = $"This application writes {source} and only ever reads {target}, so a handoff from " +
                           $"{source} to {target} is the natural inference" +
                           (fk is null
                               ? " — but no foreign key and no code path in this repository performs it."
                               : $" and a foreign key ({target}.{fk.Name}) is consistent with it, but no code path " +
                                 "in this repository performs it.") +
                           $" It is therefore NOT recorded as an edge. What moves a record from {source} to {target}?",
                Escalation = "SME",
                Evidence = _artifacts.SqlStatements
                    .Where(s => s.IsProduction && (s.Tables.Contains(source) || s.Tables.Contains(target)))
                    .Select(s => s.Provenance).ToList()
            });
        }

        return quarantined;
    }

    /// <summary>Candidate end-to-end paths from each entry point, over accepted edges only.</summary>
    public List<List<string>> Traverse(string entryNodeId, int maxDepth = 8)
    {
        var paths = new List<List<string>>();
        var adjacency = _artifacts.Edges
            .Where(e => e.Status != EdgeStatus.Rejected)
            .GroupBy(e => e.From)
            .ToDictionary(g => g.Key, g => g.Select(e => e.To).Distinct().ToList());

        void Walk(string node, List<string> path)
        {
            if (path.Count > maxDepth) return;
            if (!adjacency.TryGetValue(node, out var next) || next.Count == 0)
            {
                if (path.Count > 1) paths.Add(new List<string>(path));
                return;
            }
            foreach (var child in next)
            {
                if (path.Contains(child)) continue;
                path.Add(child);
                Walk(child, path);
                path.RemoveAt(path.Count - 1);
            }
        }

        Walk(entryNodeId, new List<string> { entryNodeId });
        return paths;
    }

    /// <summary>
    /// Applies the SME overlay and reports decisions whose edge no longer exists. Reruns must not
    /// silently discard prior human input — a dropped rejection is the same failure as a wrong edge.
    /// </summary>
    public List<string> ApplyAdjudication(AdjudicationOverlay overlay)
    {
        var lost = new List<string>();
        foreach (var decision in overlay.Decisions)
        {
            var edge = _artifacts.Edges.FirstOrDefault(e => e.Id == decision.EdgeId);
            if (edge is null)
            {
                lost.Add(decision.EdgeId);
                continue;
            }
            edge.Status = decision.Decision.Equals("accepted", StringComparison.OrdinalIgnoreCase)
                ? EdgeStatus.Accepted
                : EdgeStatus.Rejected;
            edge.Adjudication = new Adjudication
            {
                Decision = decision.Decision,
                By = decision.By,
                Date = decision.Date,
                Note = decision.Note
            };
        }

        foreach (var asserted in overlay.AssertedEdges)
        {
            _artifacts.Edges.Add(new Edge
            {
                Id = "edge:" + Ids.Hash(asserted.From, asserted.To, "E7"),
                From = asserted.From,
                To = asserted.To,
                Class = EvidenceClass.E7,
                Matcher = "B4.SmeAsserted",
                Label = asserted.Label,
                Status = EdgeStatus.Accepted,
                Adjudication = new Adjudication { Decision = "asserted", By = asserted.By, Date = asserted.Date },
                Provenance = { new Provenance("discovery/adjudication.json", 1, "B4.SmeAsserted", asserted.Label) }
            });
        }

        return lost;
    }

    private static string HandlerMethodId(HandlerSite handler) =>
        handler.Symbol is not null ? CodeSweeps.MethodId(handler.Symbol) : handler.Id;

    private bool Reaches(string from, string to)
    {
        if (from == to) return true;
        var seen = new HashSet<string>();
        var queue = new Queue<string>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!seen.Add(current)) continue;
            if (current == to) return true;
            if (!_code.CallGraph.TryGetValue(current, out var callees)) continue;
            foreach (var callee in callees) queue.Enqueue(callee);
        }
        return false;
    }
}
