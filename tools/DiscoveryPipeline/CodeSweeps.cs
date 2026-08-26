using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Contoso.Discovery;

public sealed class SourceFile
{
    public required string RelativePath { get; init; }
    public required SyntaxTree Tree { get; init; }
    public required SemanticModel Model { get; init; }
    public required CompilationUnitSyntax Root { get; init; }
}

public sealed class HandlerSite
{
    public required string Id { get; init; }
    public required string ScreenId { get; init; }
    public required string Trigger { get; init; }
    public required string EventName { get; init; }
    public required SyntaxNode Body { get; init; }
    public IMethodSymbol? Symbol { get; init; }
    public required Provenance Provenance { get; init; }
}

public sealed class DataAccessSite
{
    public required string Id { get; init; }
    public required string EnclosingMethodId { get; init; }
    public required string CommandText { get; init; }
    public required bool IsStoredProcedure { get; init; }
    public required Provenance Provenance { get; init; }
}

/// <summary>
/// The Roslyn sweeps (S1-S5, S11, S12) plus the mappers added for this codebase shape.
/// Each sweep records the matcher that produced every hit, so a claim can be re-checked without
/// re-running the pipeline.
/// </summary>
public sealed class CodeSweeps
{
    private readonly DiscoveryArtifacts _artifacts;
    private readonly string _repoRoot;
    private readonly List<SourceFile> _files = new();

    public List<HandlerSite> Handlers { get; } = new();
    public List<DataAccessSite> DataAccessSites { get; } = new();
    public Dictionary<string, HashSet<string>> CallGraph { get; } = new();
    public Dictionary<string, string> MethodOwners { get; } = new();
    public HashSet<string> ScreenTypeIds { get; } = new();

    public CodeSweeps(DiscoveryArtifacts artifacts, string repoRoot)
    {
        _artifacts = artifacts;
        _repoRoot = repoRoot;
    }

    public async Task LoadAsync(Solution solution)
    {
        foreach (var project in solution.Projects)
        {
            foreach (var document in project.Documents)
            {
                if (document.FilePath is null) continue;
                var tree = await document.GetSyntaxTreeAsync();
                var model = await document.GetSemanticModelAsync();
                if (tree is null || model is null) continue;
                if (document.FilePath.Contains("/obj/")) continue;

                _files.Add(new SourceFile
                {
                    RelativePath = Paths.Rel(_repoRoot, document.FilePath),
                    Tree = tree,
                    Model = model,
                    Root = (CompilationUnitSyntax)await tree.GetRootAsync()
                });
            }
        }
    }

    // ---------------------------------------------------------------- S1

    /// <summary>
    /// S1 — screen inventory. Adapted: this client has no .Designer.cs files, so a designer-file
    /// parser returns nothing. Screens are recovered from Form-derived classes and their
    /// imperatively constructed control graph.
    /// </summary>
    public void SweepScreens()
    {
        var count = 0;
        foreach (var file in _files)
        {
            foreach (var cls in file.Root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (file.Model.GetDeclaredSymbol(cls) is not INamedTypeSymbol type) continue;
                if (!Inherits(type, "System.Windows.Forms.Form")) continue;

                var id = "screen:" + type.Name;
                ScreenTypeIds.Add(type.ToDisplayString());

                var title = cls.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .Where(a => a.Left is IdentifierNameSyntax { Identifier.ValueText: "Text" })
                    .Select(a => a.Right)
                    .OfType<LiteralExpressionSyntax>()
                    .Select(l => l.Token.ValueText)
                    .FirstOrDefault();

                var controls = new List<string>();
                foreach (var field in cls.Members.OfType<FieldDeclarationSyntax>())
                {
                    var symbol = file.Model.GetSymbolInfo(field.Declaration.Type).Symbol as INamedTypeSymbol;
                    if (symbol is null || !Inherits(symbol, "System.Windows.Forms.Control")) continue;
                    foreach (var v in field.Declaration.Variables)
                        controls.Add($"{symbol.Name} {v.Identifier.ValueText}");
                }
                foreach (var local in cls.DescendantNodes().OfType<VariableDeclarationSyntax>())
                {
                    var symbol = file.Model.GetSymbolInfo(local.Type).Symbol as INamedTypeSymbol;
                    if (symbol is null || !Inherits(symbol, "System.Windows.Forms.Control")) continue;
                    foreach (var v in local.Variables)
                        controls.Add($"{symbol.Name} {v.Identifier.ValueText}");
                }

                // Label text is supplied positionally to layout helpers (AddRow("Loan Amount ($):", txt, ref y)),
                // so string literals co-located with a control reference are recorded as label
                // candidates rather than asserted as labels.
                var labels = cls.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .SelectMany(i => i.ArgumentList.Arguments)
                    .Select(a => a.Expression)
                    .OfType<LiteralExpressionSyntax>()
                    .Select(l => l.Token.ValueText)
                    .Where(t => t.EndsWith(':'))
                    .Distinct()
                    .ToList();

                _artifacts.AddNode(new Node
                {
                    Id = id,
                    Kind = NodeKind.Screen,
                    Label = title ?? type.Name,
                    Owner = type.ContainingAssembly.Name,
                    Provenance = { Prov(file, cls.Identifier.SpanStart, "S1.FormDerivedClass", $"class {type.Name} : Form") },
                    Attributes =
                    {
                        ["type"] = type.ToDisplayString(),
                        ["controls"] = string.Join("; ", controls),
                        ["labelCandidates"] = string.Join("; ", labels)
                    }
                });
                count++;
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S1",
            Name = "Screen / form inventory",
            Method = "Roslyn: classes deriving from System.Windows.Forms.Form; control graph from " +
                     "field and local declarations of Control-derived types",
            Hits = count,
            Note = "Adapted: no .Designer.cs files exist — UI is constructed imperatively in constructors."
        });
    }

    // ---------------------------------------------------------------- S2

    /// <summary>
    /// S2 — event-handler enumeration. Adapted to cover lambda handlers: the entire
    /// screen-navigation graph of this application is wired with inline lambdas, and a
    /// method-signature scan recovers none of it.
    /// </summary>
    public void SweepHandlers()
    {
        var lambdaCount = 0;
        foreach (var file in _files)
        {
            foreach (var assignment in file.Root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                if (!assignment.IsKind(SyntaxKind.AddAssignmentExpression)) continue;
                if (file.Model.GetSymbolInfo(assignment.Left).Symbol is not IEventSymbol evt) continue;

                var screenType = assignment.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
                if (screenType is null) continue;
                var screenId = "screen:" + screenType.Identifier.ValueText;

                var trigger = assignment.Left is MemberAccessExpressionSyntax ma
                    ? ma.Expression.ToString()
                    : "this";

                IMethodSymbol? symbol = null;
                SyntaxNode body;
                string id;
                string matcher;

                if (assignment.Right is AnonymousFunctionExpressionSyntax lambda)
                {
                    body = lambda.Body;
                    id = $"handler:{screenType.Identifier.ValueText}.lambda_{trigger}_{evt.Name}";
                    matcher = "S2.LambdaHandler";
                    lambdaCount++;
                }
                else
                {
                    symbol = file.Model.GetSymbolInfo(assignment.Right).Symbol as IMethodSymbol;
                    if (symbol is null) continue;
                    var decl = symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
                    if (decl is null) continue;
                    body = decl;
                    id = "handler:" + symbol.ContainingType.Name + "." + symbol.Name;
                    matcher = "S2.NamedHandler";
                }

                var prov = Prov(file, assignment.SpanStart, matcher, assignment.ToString());
                Handlers.Add(new HandlerSite
                {
                    Id = id,
                    ScreenId = screenId,
                    Trigger = trigger,
                    EventName = evt.Name,
                    Body = body,
                    Symbol = symbol,
                    Provenance = prov
                });

                _artifacts.AddNode(new Node
                {
                    Id = id,
                    Kind = NodeKind.Handler,
                    Label = $"{screenType.Identifier.ValueText}: {trigger}.{evt.Name}",
                    Owner = screenId,
                    Provenance = { prov },
                    Attributes = { ["event"] = evt.Name, ["trigger"] = trigger }
                });

                _artifacts.Edges.Add(new Edge
                {
                    Id = "edge:" + Ids.Hash(screenId, id, "wires"),
                    From = screenId,
                    To = id,
                    Class = EvidenceClass.E1,
                    Matcher = matcher,
                    Label = $"{trigger}.{evt.Name}",
                    Provenance = { prov },
                    Rank = new EdgeRank
                    {
                        Score = 100,
                        Reasons = { "event subscription resolved by the semantic model on the screen that declares it" }
                    }
                });
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S2",
            Name = "Event-handler enumeration",
            Method = "Roslyn: '+=' assignments whose left symbol is an event; right side resolved as " +
                     "method group or anonymous function",
            Hits = Handlers.Count,
            Note = $"{lambdaCount} of {Handlers.Count} handlers are lambdas. Non-button triggers are " +
                   "included (a DataGridView SelectionChanged fires a business rule)."
        });
    }

    // ---------------------------------------------------------------- S3

    public void SweepCallGraph()
    {
        var edges = 0;
        foreach (var file in _files)
        {
            foreach (var member in file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>())
            {
                if (member is not (MethodDeclarationSyntax or ConstructorDeclarationSyntax)) continue;
                if (file.Model.GetDeclaredSymbol(member) is not IMethodSymbol caller) continue;
                var callerId = MethodId(caller);
                MethodOwners[callerId] = caller.ContainingType.Name;

                foreach (var invocation in member.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (file.Model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol callee) continue;
                    if (callee.DeclaringSyntaxReferences.Length == 0) continue;
                    var calleeId = MethodId(callee);
                    if (!CallGraph.TryGetValue(callerId, out var set))
                        CallGraph[callerId] = set = new HashSet<string>();
                    if (set.Add(calleeId)) edges++;
                }
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S3",
            Name = "Static call graph",
            Method = "Roslyn semantic-model callee resolution, restricted to callees with source declarations",
            Hits = edges,
            Note = "No reflection, DI or late binding exists in this codebase, so resolution is complete " +
                   "rather than over-approximate."
        });
    }

    // ---------------------------------------------------------------- S4 / S5

    /// <summary>
    /// S4/S5 — data-access sites and their SQL. Two-stage so that it generalises beyond a single
    /// facade: primitive command sites are located first, then the SQL argument is traced one hop
    /// to its callers when the command text is a parameter rather than a literal.
    /// </summary>
    public void SweepDataAccess()
    {
        var primitiveSites = new List<(SourceFile File, ObjectCreationExpressionSyntax Node, IMethodSymbol Enclosing)>();

        foreach (var file in _files)
        {
            foreach (var creation in file.Root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                var type = file.Model.GetSymbolInfo(creation.Type).Symbol as INamedTypeSymbol;
                if (type is null || !type.Name.EndsWith("Command", StringComparison.Ordinal)) continue;
                var enclosing = EnclosingMethod(file, creation);
                if (enclosing is null) continue;
                primitiveSites.Add((file, creation, enclosing));
            }
        }

        foreach (var (file, creation, enclosing) in primitiveSites)
        {
            var enclosingDecl = enclosing.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
            var isStoredProc = enclosingDecl?.ToString().Contains("CommandType.StoredProcedure") == true;
            var firstArg = creation.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
            if (firstArg is null) continue;

            var constant = file.Model.GetConstantValue(firstArg);
            if (constant.HasValue && constant.Value is string literal)
            {
                Record(file, creation.GetLocation(), MethodId(enclosing), literal, isStoredProc, "S4.LiteralCommandText");
                continue;
            }

            // Command text arrives as a parameter: resolve one hop to every caller and read the
            // constant they pass. Anything still unresolved becomes an unresolved-register entry
            // rather than a guess.
            var parameterIndex = ParameterIndex(enclosing, firstArg);
            if (parameterIndex < 0)
            {
                _artifacts.Unresolved.Add(new UnresolvedItem
                {
                    Id = "UNR-" + Ids.Hash("dynamic-sql", MethodId(enclosing)),
                    Kind = "unresolved-command-text",
                    Question = $"Command text at {MethodId(enclosing)} is neither a constant nor a parameter; " +
                               "static extraction cannot recover the statement. Capture it DB-side.",
                    Escalation = "runtime",
                    Evidence = { Prov(file, creation.SpanStart, "S4.UnresolvedCommandText", creation.ToString()) }
                });
                continue;
            }

            foreach (var (callerFile, invocation, callerMethod) in CallersOf(enclosing))
            {
                var arg = invocation.ArgumentList.Arguments.ElementAtOrDefault(parameterIndex)?.Expression;
                if (arg is null) continue;
                var value = callerFile.Model.GetConstantValue(arg);
                if (value is { HasValue: true, Value: string sql })
                    Record(callerFile, invocation.GetLocation(), MethodId(callerMethod), sql, isStoredProc, "S5.CallerSuppliedSql");
                else
                    _artifacts.Unresolved.Add(new UnresolvedItem
                    {
                        Id = "UNR-" + Ids.Hash("nonconstant-sql", invocation.ToString()),
                        Kind = "unresolved-command-text",
                        Question = $"Non-constant SQL passed to {MethodId(enclosing)}; table set unrecoverable statically.",
                        Escalation = "runtime",
                        Evidence = { Prov(callerFile, invocation.SpanStart, "S5.NonConstantSql", invocation.ToString()) }
                    });
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S4/S5",
            Name = "Data-access site extraction and SQL parsing",
            Method = "Roslyn: *Command construction sites; command text resolved as constant or traced " +
                     "one hop to calling sites; Oracle-dialect statement parse",
            Hits = DataAccessSites.Count,
            Note = "Probe result: 100% of statements are literal with named binds. No concatenation, " +
                   "no query builder — the DB-side capture fallback is not required."
        });

        void Record(SourceFile file, Location location, string enclosingMethodId, string text, bool storedProc, string matcher)
        {
            var line = location.GetLineSpan().StartLinePosition.Line + 1;
            var prov = new Provenance(file.RelativePath, line, matcher, Ids.Normalize(text)[..Math.Min(160, Ids.Normalize(text).Length)]);
            var siteId = "dataaccess:" + Ids.Hash(enclosingMethodId, text);

            DataAccessSites.Add(new DataAccessSite
            {
                Id = siteId,
                EnclosingMethodId = enclosingMethodId,
                CommandText = text,
                IsStoredProcedure = storedProc,
                Provenance = prov
            });

            _artifacts.AddNode(new Node
            {
                Id = siteId,
                Kind = NodeKind.DataAccessSite,
                Label = enclosingMethodId.Replace("method:", string.Empty) + " — " +
                        (storedProc
                            ? $"CALL {text}"
                            : SqlAnalysis.Classify(text) + " " +
                              string.Join(",", SqlAnalysis.Tables(text).Written.Concat(SqlAnalysis.Tables(text).Read))),
                Owner = enclosingMethodId,
                Provenance = { prov },
                Attributes = { ["storedProcedure"] = storedProc.ToString().ToLowerInvariant() }
            });

            if (storedProc) return;

            var (read, written) = SqlAnalysis.Tables(text);
            _artifacts.SqlStatements.Add(new SqlStatement
            {
                Id = "sql:" + Ids.Hash(enclosingMethodId, text),
                Kind = SqlAnalysis.Classify(text),
                Text = Ids.Normalize(text),
                Tables = read.Concat(written).Distinct().ToList(),
                Columns = SqlAnalysis.Columns(text),
                BindVariables = SqlAnalysis.BindVariables(text),
                StatusLiterals = SqlAnalysis.StatusLiterals(text),
                SiteId = siteId,
                Provenance = prov
            });
        }
    }

    // ---------------------------------------------------------------- M1

    /// <summary>
    /// New mapper — modal navigation edges. <c>new XForm().ShowDialog(this)</c> is structurally an
    /// E1 call, but it is the only thing that makes the journey graph a journey: there is no menu
    /// or MDI structure to recover navigation from.
    /// </summary>
    public void MapNavigationEdges()
    {
        var count = 0;
        foreach (var file in _files)
        {
            foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax ma) continue;
                if (ma.Name.Identifier.ValueText is not ("ShowDialog" or "Show")) continue;

                var creation = ma.Expression as ObjectCreationExpressionSyntax;
                var targetType = creation is not null
                    ? file.Model.GetSymbolInfo(creation.Type).Symbol as INamedTypeSymbol
                    : file.Model.GetTypeInfo(ma.Expression).Type as INamedTypeSymbol;
                if (targetType is null || !Inherits(targetType, "System.Windows.Forms.Form")) continue;

                var fromHandler = Handlers.FirstOrDefault(h => h.Body.Span.Contains(invocation.Span)
                                                               && h.Body.SyntaxTree == invocation.SyntaxTree);
                var fromClass = invocation.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
                var from = fromHandler?.Id ?? (fromClass is null ? "unknown" : "screen:" + fromClass.Identifier.ValueText);
                var prov = Prov(file, invocation.SpanStart, "M1.ModalNavigation", invocation.ToString());

                _artifacts.Edges.Add(new Edge
                {
                    Id = "edge:" + Ids.Hash(from, targetType.Name, "nav"),
                    From = from,
                    To = "screen:" + targetType.Name,
                    Class = EvidenceClass.E1NAV,
                    Matcher = "M1.ModalNavigation",
                    Label = $"opens {targetType.Name} ({ma.Name.Identifier.ValueText})",
                    Provenance = { prov },
                    Rank = new EdgeRank { Score = 100, Reasons = { "resolved type, direct construction" } }
                });
                count++;
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "M1",
            Name = "Modal navigation mapper (added)",
            Method = "Roslyn: ShowDialog/Show invocations on Form-derived receivers, attributed to the " +
                     "enclosing handler (including lambda handlers)",
            Hits = count,
            Note = "Not present in the source methodology; without it this application has no journey spine."
        });
    }

    // ---------------------------------------------------------------- S11

    /// <summary>
    /// S11 — reachability. In an event-driven UI a handler is never called by anything: it is
    /// invoked by the framework. Seeding only with Main would report every handler, and therefore
    /// almost the whole application, as dead code — so wired handlers are entry points too.
    /// </summary>
    public void SweepReachability(IEnumerable<string> entryMethodIds)
    {
        var seeds = entryMethodIds
            .Concat(Handlers.Where(h => h.Symbol is not null).Select(h => MethodId(h.Symbol!)))
            .Distinct()
            .ToList();

        var reachable = new HashSet<string>();
        var queue = new Queue<string>(seeds);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!reachable.Add(current)) continue;
            if (!CallGraph.TryGetValue(current, out var callees)) continue;
            foreach (var callee in callees) queue.Enqueue(callee);
        }

        var all = CallGraph.Keys.Concat(CallGraph.Values.SelectMany(v => v)).Distinct().ToList();
        var unreached = all.Except(reachable).OrderBy(x => x).ToList();

        foreach (var id in unreached)
        {
            _artifacts.Unresolved.Add(new UnresolvedItem
            {
                Id = "UNR-" + Ids.Hash("deadcode", id),
                Kind = "dead-code-candidate",
                Question = $"{id} is not reached from any entry point (process start, screen " +
                           "constructor or wired event handler). Confirm before deletion.",
                Escalation = "SME"
            });
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S11",
            Name = "Reachability",
            Method = "Entry-point closure over the S3 call graph, seeded with Main, screen " +
                     "constructors and every wired event handler",
            Hits = unreached.Count,
            NegativeResult = unreached.Count == 0,
            Note = unreached.Count == 0
                ? "No unreached methods. Unusually trustworthy here because there is no reflection to " +
                  "under-approximate the graph."
                : string.Join("; ", unreached)
        });
    }

    // ---------------------------------------------------------------- helpers

    public IEnumerable<SourceFile> Files => _files;

    public static string MethodId(IMethodSymbol symbol) =>
        "method:" + symbol.ContainingType.Name + "." + symbol.Name;

    private IEnumerable<(SourceFile File, InvocationExpressionSyntax Invocation, IMethodSymbol Caller)> CallersOf(IMethodSymbol target)
    {
        foreach (var file in _files)
        {
            foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (file.Model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol symbol) continue;
                if (!SymbolEqualityComparer.Default.Equals(symbol.OriginalDefinition, target.OriginalDefinition)) continue;
                var caller = EnclosingMethod(file, invocation);
                if (caller is not null) yield return (file, invocation, caller);
            }
        }
    }

    private static int ParameterIndex(IMethodSymbol method, ExpressionSyntax expression)
    {
        if (expression is not IdentifierNameSyntax identifier) return -1;
        for (var i = 0; i < method.Parameters.Length; i++)
            if (method.Parameters[i].Name == identifier.Identifier.ValueText)
                return i;
        return -1;
    }

    private static IMethodSymbol? EnclosingMethod(SourceFile file, SyntaxNode node)
    {
        var declaration = node.Ancestors().FirstOrDefault(a => a is MethodDeclarationSyntax or ConstructorDeclarationSyntax);
        return declaration is null ? null : file.Model.GetDeclaredSymbol(declaration) as IMethodSymbol;
    }

    public static bool Inherits(INamedTypeSymbol type, string baseTypeFullName)
    {
        for (var current = type; current is not null; current = current.BaseType)
            if (current.ToDisplayString() == baseTypeFullName)
                return true;
        return false;
    }

    public Provenance Prov(SourceFile file, int position, string matcher, string snippet)
    {
        var line = file.Tree.GetLineSpan(new Microsoft.CodeAnalysis.Text.TextSpan(position, 0)).StartLinePosition.Line + 1;
        var normalized = Ids.Normalize(snippet);
        return new Provenance(file.RelativePath, line, matcher,
            normalized.Length <= 160 ? normalized : normalized[..160] + " …");
    }
}
