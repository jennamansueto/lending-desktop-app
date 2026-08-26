using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace Contoso.Discovery;

/// <summary>
/// Orchestrates Phase A (deterministic sweeps) and Phase B (edge derivation and reconstruction).
///
/// Phase A parallelises and Phase B does not: the join is a convergent step over one shared graph,
/// so it runs as a single line of work here by construction.
/// </summary>
internal static class Runner
{
    public static async Task<int> RunAsync(string[] args)
    {
        var repoRoot = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
        var outputDir = Path.Combine(repoRoot, args.Length > 1 ? args[1] : "discovery");
        var slnPath = Directory.GetFiles(repoRoot, "*.sln").FirstOrDefault();
        if (slnPath is null)
        {
            Console.Error.WriteLine($"No .sln found under {repoRoot}");
            return 1;
        }

        var previous = Json.Read<DiscoveryArtifacts>(Path.Combine(outputDir, "artifacts.json"));
        var overlay = Json.Read<AdjudicationOverlay>(Path.Combine(outputDir, "adjudication.json")) ?? new AdjudicationOverlay();

        using var workspace = MSBuildWorkspace.Create();
        workspace.WorkspaceFailed += (_, e) =>
        {
            if (e.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
                Console.Error.WriteLine("[workspace] " + e.Diagnostic.Message);
        };

        Console.WriteLine($"Loading {Path.GetFileName(slnPath)} …");
        var solution = await workspace.OpenSolutionAsync(slnPath);

        var artifacts = new DiscoveryArtifacts();
        var code = new CodeSweeps(artifacts, repoRoot);
        await code.LoadAsync(solution);

        // ---- Phase A -------------------------------------------------------
        Console.WriteLine("Phase A — deterministic sweeps");
        code.SweepScreens();
        code.SweepHandlers();
        code.SweepCallGraph();
        code.SweepDataAccess();
        code.MapNavigationEdges();

        DatabaseSweeps.SweepSchema(artifacts, repoRoot);
        DatabaseSweeps.SweepPlSql(artifacts, repoRoot);
        DatabaseSweeps.SweepSeedScripts(artifacts, repoRoot);
        NegativeSweeps.Run(artifacts, repoRoot);

        var rules = new RuleSweeps(artifacts, code);
        rules.Sweep();
        rules.MapEquivalence();
        rules.MapArithmeticClones(repoRoot);

        var runtimeCases = RuntimeEvidence.Ingest(artifacts, repoRoot, outputDir);
        MapParityCoverage(artifacts, repoRoot);

        var entryPoints = EntryPoints(artifacts, code);
        code.SweepReachability(entryPoints.Select(e => e.MethodId));

        // ---- Phase B -------------------------------------------------------
        Console.WriteLine("Phase B — flow reconstruction");
        var phaseB = new PhaseB(artifacts, code);
        phaseB.DeriveCallEdges(code.DataAccessSites);
        phaseB.DeriveSharedStateEdges();
        phaseB.DetectOrphans(DatabaseSweeps.SeedCodedValues(artifacts, repoRoot));
        var quarantined = phaseB.QuarantineInferredEdges();
        var lostDecisions = phaseB.ApplyAdjudication(overlay);

        var paths = new List<List<string>>();
        foreach (var nodeId in entryPoints.Select(e => e.NodeId).OfType<string>().Distinct())
            paths.AddRange(phaseB.Traverse(nodeId));

        // Screens are entry points in their own right and are also reachable from the launcher, so
        // the same walk arrives twice; a path already contained in a longer one adds nothing.
        paths = paths
            .GroupBy(p => string.Join(">", p)).Select(g => g.First())
            .Where(p => !paths.Any(other => other.Count > p.Count &&
                                            string.Join(">", other).EndsWith(string.Join(">", p))))
            .ToList();

        var e8Count = artifacts.Edges.Count(e => e.Class == EvidenceClass.E8);
        if (e8Count > 0)
        {
            Console.Error.WriteLine($"FATAL: {e8Count} inferred (E8) edges reached the graph. This is a defect.");
            return 2;
        }

        // ---- Output --------------------------------------------------------
        Directory.CreateDirectory(outputDir);
        Json.Write(Path.Combine(outputDir, "artifacts.json"), artifacts);
        Json.Write(Path.Combine(outputDir, "entry-points.json"), entryPoints);
        File.WriteAllText(Path.Combine(outputDir, "sweep-log.md"), Render.Sweeps(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "journey-graph.md"), Render.JourneyGraph(artifacts, paths));
        File.WriteAllText(Path.Combine(outputDir, "rule-catalogue.md"), Render.RuleCatalogue(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "matrices.md"), Render.Matrices(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "unresolved-register.md"), Render.UnresolvedRegister(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "duplicated-rules.md"), Render.Equivalence(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "run-diff.md"), Render.RunDiff(artifacts, previous, lostDecisions));
        File.WriteAllText(Path.Combine(outputDir, "runtime-evidence.md"), RuntimeEvidence.Render(runtimeCases));
        File.WriteAllText(Path.Combine(outputDir, "slice-boundary.md"), Render.SliceBoundary(artifacts));
        File.WriteAllText(Path.Combine(outputDir, "traceability.md"),
            Render.Traceability(artifacts, JourneysByRule(artifacts, code)));

        if (!File.Exists(Path.Combine(outputDir, "adjudication.json")))
            Json.Write(Path.Combine(outputDir, "adjudication.json"), overlay);

        Console.WriteLine();
        Console.WriteLine($"  screens            {artifacts.Nodes.Count(n => n.Kind == NodeKind.Screen)}");
        Console.WriteLine($"  handlers           {artifacts.Nodes.Count(n => n.Kind == NodeKind.Handler)}");
        Console.WriteLine($"  data-access sites  {artifacts.Nodes.Count(n => n.Kind == NodeKind.DataAccessSite)}");
        Console.WriteLine($"  tables             {artifacts.Schema.Count}");
        Console.WriteLine($"  rules              {artifacts.Rules.Count}");
        Console.WriteLine($"  edges              {artifacts.Edges.Count} (E8 in graph: {e8Count})");
        Console.WriteLine($"  unresolved         {artifacts.Unresolved.Count} ({quarantined} refused inferred edges)");
        Console.WriteLine($"  artifacts written  {Paths.Rel(repoRoot, outputDir)}/");
        return 0;
    }

    private sealed record EntryPoint(string Channel, string MethodId, string? NodeId, string Owner, Provenance Provenance);

    /// <summary>
    /// Which user actions reach each rule, resolved over the call graph rather than by matching
    /// names. A rule reached by no action is either dead or triggered by something the sweeps did
    /// not see, and both are worth a row in the spine.
    /// </summary>
    private static Dictionary<string, List<string>> JourneysByRule(DiscoveryArtifacts artifacts, CodeSweeps code)
    {
        var reachableFromHandler = new Dictionary<string, HashSet<string>>();
        foreach (var handler in code.Handlers.Where(h => h.Symbol is not null))
        {
            var seen = new HashSet<string>();
            var queue = new Queue<string>();
            queue.Enqueue(CodeSweeps.MethodId(handler.Symbol!));
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!seen.Add(current)) continue;
                if (!code.CallGraph.TryGetValue(current, out var callees)) continue;
                foreach (var callee in callees) queue.Enqueue(callee);
            }

            var label = artifacts.NodeById(handler.Id)?.Label ?? handler.Id;
            reachableFromHandler[label] = seen;
        }

        var result = new Dictionary<string, List<string>>();
        foreach (var rule in artifacts.Rules)
        {
            // PL/SQL rules are owned by a package routine, which the call graph reaches through the
            // stored-procedure edge rather than through a method call.
            var ownerNode = artifacts.Nodes.FirstOrDefault(n => n.Label == rule.Owner &&
                                                                n.Kind == NodeKind.PlSqlRoutine);
            var journeys = ownerNode is not null
                ? artifacts.Edges.Where(e => e.To == ownerNode.Id)
                    .SelectMany(e => artifacts.Edges.Where(h => h.To == e.From))
                    .Select(h => artifacts.NodeById(h.From)?.Label)
                    .OfType<string>()
                    .Distinct().ToList()
                : reachableFromHandler
                    // A rule owned by a type rather than a method (a threshold constant) is reached
                    // wherever any of that type's methods is reached.
                    .Where(kv => rule.Owner.Contains('.')
                        ? kv.Value.Contains("method:" + rule.Owner)
                        : kv.Value.Any(m => m.StartsWith("method:" + rule.Owner + ".", StringComparison.Ordinal)))
                    .Select(kv => kv.Key)
                    .ToList();

            result[rule.Id] = journeys;
        }

        return result;
    }

    /// <summary>
    /// A1 — entry-point register. Scoped by observable journey rather than by code subtree: the
    /// launcher screen and every screen reachable from it are entry points to a lending journey.
    /// </summary>
    private static List<EntryPoint> EntryPoints(DiscoveryArtifacts artifacts, CodeSweeps code)
    {
        var entries = new List<EntryPoint>();

        foreach (var file in code.Files)
        {
            foreach (var method in file.Root.DescendantNodes()
                         .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>())
            {
                if (method.Identifier.ValueText != "Main") continue;
                if (file.Model.GetDeclaredSymbol(method) is not IMethodSymbol symbol) continue;
                entries.Add(new EntryPoint(
                    "process-start",
                    CodeSweeps.MethodId(symbol),
                    "screen:MainForm",
                    symbol.ContainingType.Name,
                    code.Prov(file, method.SpanStart, "A1.ProcessEntryPoint", "static void Main")));
            }
        }

        foreach (var screen in artifacts.Nodes.Where(n => n.Kind == NodeKind.Screen))
        {
            entries.Add(new EntryPoint(
                "fat-client screen",
                "method:" + screen.Id.Split(':')[1] + "..ctor",
                screen.Id,
                screen.Owner ?? "LendingDesk",
                screen.Provenance.First()));
        }

        return entries;
    }

    /// <summary>
    /// Ties the rule catalogue to the existing golden corpus so that the parity gap is a measured
    /// number rather than an impression.
    /// </summary>
    private static void MapParityCoverage(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var parityDir = Path.Combine(repoRoot, "parity", "golden");
        if (!Directory.Exists(parityDir)) return;

        var corpus = Directory.GetFiles(parityDir, "*.json").Select(f => Path.GetFileName(f)).ToList();
        var covered = 0;

        foreach (var rule in artifacts.Rules)
        {
            var method = rule.Owner.Contains('.') ? rule.Owner.Split('.').Last() : rule.Owner;
            var snake = string.Concat(method.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
            foreach (var candidate in new[] { snake, snake.Replace("get_", string.Empty), snake.Replace("calc_", string.Empty), snake.Replace("build_", string.Empty) })
            {
                var match = corpus.FirstOrDefault(f => f.Contains(candidate, StringComparison.OrdinalIgnoreCase));
                if (match is null) continue;
                rule.ParityCorpus = "parity/golden/" + match;
                covered++;
                break;
            }
        }

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "P1",
            Name = "Parity-corpus coverage",
            Method = "Match rule owner method names against parity/golden/*.json",
            Hits = covered,
            Note = $"{artifacts.Rules.Count - covered} of {artifacts.Rules.Count} located rules have no golden record."
        });

        foreach (var rule in artifacts.Rules.Where(r => r.ParityCorpus is null && r.Area is "Eligibility" or "Servicing"))
        {
            artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("parity", rule.Id),
                Kind = "no-parity-coverage",
                Question = $"Rule {rule.Id} ({rule.Area}) has no golden record, so nothing will detect a behavioural " +
                           "change when it is reimplemented.",
                Escalation = "runtime",
                Evidence = { rule.Provenance }
            });
        }
    }
}

internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = Json.Options;
}
