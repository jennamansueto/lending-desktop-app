using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Contoso.Discovery;

/// <summary>
/// S12 — business-rule candidate location, retuned for the shapes this codebase actually uses,
/// plus M2, the added cross-copy equivalence mapper.
///
/// Two adaptations carry weight:
/// (a) rounding and precision are captured as rule attributes, because the legacy code documents
///     penny-for-penny compatibility as a requirement rather than an accident;
/// (b) duplicated rules are compared with a generated artifact (a decision-table diff) instead of
///     being clustered on a model's judgement that two snippets look alike.
/// </summary>
public sealed class RuleSweeps
{
    private readonly DiscoveryArtifacts _artifacts;
    private readonly CodeSweeps _code;

    public RuleSweeps(DiscoveryArtifacts artifacts, CodeSweeps code)
    {
        _artifacts = artifacts;
        _code = code;
    }

    private static string AreaOf(string owner) => owner switch
    {
        var o when o.Contains("LoanApplicationForm") => "Eligibility",
        var o when o.Contains("BorrowerLookupForm") => "Prequalification",
        var o when o.Contains("LoanCalculator") && o.Contains("Schedule") => "Amortization",
        var o when o.Contains("LoanCalculator") && o.Contains("Payment") => "Amortization",
        var o when o.Contains("LoanCalculator") => "Pricing",
        var o when o.Contains("PKG_LENDING") => "Servicing",
        _ => "Other"
    };

    public void Sweep()
    {
        var before = _artifacts.Rules.Count;

        foreach (var file in _code.Files)
        {
            foreach (var method in file.Root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (file.Model.GetDeclaredSymbol(method) is not IMethodSymbol symbol) continue;
                var owner = symbol.ContainingType.Name + "." + symbol.Name;

                ExtractGuardClauses(file, method, owner);
                ExtractBandLadder(file, method, owner);
                ExtractKeyedConditionals(file, method, owner);
                ExtractRounding(file, method, owner);
            }

            foreach (var field in file.Root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                if (!field.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
                var owner = field.Ancestors().OfType<ClassDeclarationSyntax>().First().Identifier.ValueText;
                foreach (var v in field.Declaration.Variables)
                {
                    if (v.Initializer is null) continue;
                    _artifacts.Rules.Add(new Rule
                    {
                        Id = "BR-" + Code(AreaOf(owner)) + "-" + Ids.Hash(owner, v.Identifier.ValueText),
                        Area = AreaOf(owner),
                        Statement = $"{Humanise(v.Identifier.ValueText)} is {v.Initializer.Value}.",
                        Owner = owner,
                        Matcher = "S12.ThresholdConstant",
                        Literals = { v.Initializer.Value.ToString() },
                        Provenance = _code.Prov(file, v.SpanStart, "S12.ThresholdConstant", field.ToString())
                    });
                }
            }
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S12",
            Name = "Business-rule candidates",
            Method = "Roslyn matchers: guard-clause rejects, descending band ladders, product-keyed " +
                     "conditional chains, threshold constants, rounding/precision sites",
            Hits = _artifacts.Rules.Count - before,
            Note = "Retuned for this codebase: rules are guard clauses and nested ternaries in " +
                   "code-behind, not a rules engine."
        });
    }

    /// <summary>if (&lt;condition&gt;) { Reject("..."); return; } — the dominant eligibility shape.</summary>
    private void ExtractGuardClauses(SourceFile file, MethodDeclarationSyntax method, string owner)
    {
        foreach (var ifStatement in method.DescendantNodes().OfType<IfStatementSyntax>())
        {
            var rejectCall = ifStatement.Statement.DescendantNodesAndSelf()
                .OfType<InvocationExpressionSyntax>()
                .FirstOrDefault(i => IsRejection(i));
            if (rejectCall is null) continue;

            var message = rejectCall.ArgumentList.Arguments.FirstOrDefault()?.Expression.ToString() ?? string.Empty;
            var condition = Ids.Normalize(ifStatement.Condition.ToString());

            _artifacts.Rules.Add(new Rule
            {
                Id = "BR-" + Code(AreaOf(owner)) + "-" + Ids.Hash(owner, condition),
                Area = AreaOf(owner),
                Statement = $"Decline when {condition}. Message: {Ids.Normalize(message)}",
                Owner = owner,
                Matcher = "S12.GuardClauseReject",
                Inputs = Identifiers(ifStatement.Condition),
                Literals = Literals(ifStatement.Condition),
                Provenance = _code.Prov(file, ifStatement.SpanStart, "S12.GuardClauseReject", ifStatement.Condition.ToString())
            });
        }

        bool IsRejection(InvocationExpressionSyntax invocation)
        {
            var name = invocation.Expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax ma => ma.ToString(),
                _ => string.Empty
            };
            return name is "Reject" or "Fail" or "Decline" || name.StartsWith("MessageBox.Show", StringComparison.Ordinal);
        }
    }

    /// <summary>Descending threshold ladders (risk spread, LTV adjustment, prequal bands).</summary>
    private void ExtractBandLadder(SourceFile file, MethodDeclarationSyntax method, string owner)
    {
        var rows = new List<DecisionRow>();
        string? input = null;

        foreach (var node in method.DescendantNodes())
        {
            switch (node)
            {
                case IfStatementSyntax { Condition: BinaryExpressionSyntax binary } ifs
                    when binary.IsKind(SyntaxKind.GreaterThanOrEqualExpression) || binary.IsKind(SyntaxKind.LessThanOrEqualExpression):
                {
                    var result = ResultOf(ifs.Statement);
                    if (result is null) continue;
                    input ??= binary.Left.ToString();
                    if (binary.Left.ToString() != input) continue;
                    rows.Add(new DecisionRow(Ids.Normalize(binary.ToString()), result));
                    break;
                }
                case ReturnStatementSyntax ret when rows.Count > 0 && ret.Parent == method.Body && ret.Expression is not null:
                    rows.Add(new DecisionRow("otherwise", ret.Expression.ToString()));
                    break;
            }
        }

        if (rows.Count < 2 || input is null) return;

        _artifacts.Rules.Add(new Rule
        {
            Id = "BR-" + Code(AreaOf(owner)) + "-" + Ids.Hash(owner, "ladder", input),
            Area = AreaOf(owner),
            Statement = $"{Humanise(method.Identifier.ValueText)} by {input}: " +
                        string.Join("; ", rows.Select(r => $"{r.Condition} → {r.Result}")),
            Owner = owner,
            Matcher = "S12.BandLadder",
            Inputs = { input },
            Literals = rows.SelectMany(r => new[] { r.Condition, r.Result }).SelectMany(NumbersIn).Distinct().ToList(),
            DecisionTable = new DecisionTable { Input = input, Rows = rows },
            Provenance = _code.Prov(file, method.SpanStart, "S12.BandLadder", method.Identifier.ValueText)
        });

        string? ResultOf(StatementSyntax statement) => statement switch
        {
            ReturnStatementSyntax { Expression: not null } r => r.Expression.ToString(),
            ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax a } => a.Right.ToString(),
            BlockSyntax b when b.Statements.Count == 1 => ResultOf(b.Statements[0]),
            _ => null
        };
    }

    /// <summary>Product-keyed nested ternaries and equality chains — max term, DTI cap, LTV cap.</summary>
    private void ExtractKeyedConditionals(SourceFile file, MethodDeclarationSyntax method, string owner)
    {
        foreach (var declarator in method.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (declarator.Initializer?.Value is not ConditionalExpressionSyntax conditional) continue;
            var rows = new List<DecisionRow>();
            string? key = null;
            Flatten(conditional, rows, ref key);
            if (rows.Count < 2 || key is null) continue;

            _artifacts.Rules.Add(new Rule
            {
                Id = "BR-" + Code(AreaOf(owner)) + "-" + Ids.Hash(owner, declarator.Identifier.ValueText),
                Area = AreaOf(owner),
                Statement = $"{Humanise(declarator.Identifier.ValueText)} by {key}: " +
                            string.Join("; ", rows.Select(r => $"{r.Condition} → {r.Result}")),
                Owner = owner,
                Matcher = "S12.KeyedConditional",
                Inputs = { key },
                Literals = rows.Select(r => r.Result).Distinct().ToList(),
                DecisionTable = new DecisionTable { Input = key, Rows = rows },
                Provenance = _code.Prov(file, declarator.SpanStart, "S12.KeyedConditional", declarator.ToString())
            });
        }

        static void Flatten(ConditionalExpressionSyntax conditional, List<DecisionRow> rows, ref string? key)
        {
            if (conditional.Condition is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression } eq)
            {
                key ??= eq.Left.ToString();
                rows.Add(new DecisionRow(eq.Right.ToString().Trim('"'), conditional.WhenTrue.ToString()));
            }
            else
            {
                rows.Add(new DecisionRow(Ids.Normalize(conditional.Condition.ToString()), conditional.WhenTrue.ToString()));
            }

            var whenFalse = conditional.WhenFalse is ParenthesizedExpressionSyntax p ? p.Expression : conditional.WhenFalse;
            if (whenFalse is ConditionalExpressionSyntax nested) Flatten(nested, rows, ref key);
            else rows.Add(new DecisionRow("otherwise", whenFalse.ToString()));
        }
    }

    /// <summary>
    /// Rounding and precision sites. These are recorded as rules in their own right: the migrated
    /// service layer reproducing the arithmetic but not the rounding is the failure mode this
    /// catches, and it is invisible to a rule catalogue that treats rounding as plumbing.
    /// </summary>
    private void ExtractRounding(SourceFile file, MethodDeclarationSyntax method, string owner)
    {
        var notes = new List<string>();
        Provenance? provenance = null;

        foreach (var invocation in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var target = invocation.Expression.ToString();
            if (target == "Math.Round")
            {
                var midpoint = invocation.ArgumentList.Arguments
                    .Select(a => a.Expression.ToString())
                    .FirstOrDefault(a => a.StartsWith("MidpointRounding", StringComparison.Ordinal));
                notes.Add($"Math.Round(..., {invocation.ArgumentList.Arguments.ElementAtOrDefault(1)?.Expression}, {midpoint ?? "MidpointRounding.ToEven (implicit)"})");
                provenance ??= _code.Prov(file, invocation.SpanStart, "S12.Rounding", invocation.ToString());
            }
            else if (target == "Math.Pow")
            {
                notes.Add("binary floating point (Math.Pow on double) inside a decimal computation — " +
                          "result is not exactly representable and the drift is load-bearing for parity");
                provenance ??= _code.Prov(file, invocation.SpanStart, "S12.PrecisionHazard", invocation.ToString());
            }
        }

        if (provenance is null) return;

        var ownerRules = _artifacts.Rules.Where(r => r.Owner == owner).ToList();
        var summary = string.Join("; ", notes.Distinct());
        foreach (var rule in ownerRules) rule.Rounding = summary;

        if (ownerRules.Count == 0)
        {
            _artifacts.Rules.Add(new Rule
            {
                Id = "BR-" + Code(AreaOf(owner)) + "-" + Ids.Hash(owner, "rounding"),
                Area = AreaOf(owner),
                Statement = $"{Humanise(method.Identifier.ValueText)} rounding contract: {summary}.",
                Owner = owner,
                Matcher = "S12.Rounding",
                Rounding = summary,
                Provenance = provenance
            });
        }
    }

    // ------------------------------------------------------------------ M2

    /// <summary>
    /// M2 — cross-copy rule equivalence. The methodology permits an agent to cluster near-duplicate
    /// rules only if a comparison artifact exists; here the rules are pure, so the comparison is
    /// generated: decision tables are diffed cell by cell, and arithmetic is compared on a
    /// normalised operator/literal signature across the C#/PL-SQL boundary.
    /// </summary>
    public void MapEquivalence()
    {
        var tabled = _artifacts.Rules.Where(r => r.DecisionTable is not null).ToList();

        for (var i = 0; i < tabled.Count; i++)
        for (var j = i + 1; j < tabled.Count; j++)
        {
            var left = tabled[i];
            var right = tabled[j];
            if (left.Owner == right.Owner) continue;

            var leftValues = left.DecisionTable!.Rows.Select(r => r.Result).ToList();
            var rightValues = right.DecisionTable!.Rows.Select(r => r.Result).ToList();
            var leftThresholds = left.Literals.SelectMany(NumbersIn).ToHashSet();
            var rightThresholds = right.Literals.SelectMany(NumbersIn).ToHashSet();
            var shared = leftThresholds.Intersect(rightThresholds).ToList();
            if (shared.Count < 2) continue;

            var differences = new List<string>();
            if (!leftThresholds.SetEquals(rightThresholds))
            {
                differences.Add($"{left.Owner} thresholds {{{string.Join(", ", leftThresholds.OrderBy(x => x))}}} vs " +
                                $"{right.Owner} thresholds {{{string.Join(", ", rightThresholds.OrderBy(x => x))}}}");
            }
            if (!leftValues.SequenceEqual(rightValues))
                differences.Add($"result columns differ: [{string.Join(", ", leftValues)}] vs [{string.Join(", ", rightValues)}]");

            _artifacts.Equivalence.Add(new EquivalenceFinding
            {
                Id = "EQ-" + Ids.Hash(left.Id, right.Id),
                Verdict = differences.Count == 0 ? "identical" : "divergent",
                LeftRuleId = left.Id,
                RightRuleId = right.Id,
                Summary = $"{left.Owner} and {right.Owner} share thresholds {{{string.Join(", ", shared.OrderBy(x => x))}}} " +
                          $"but are {(differences.Count == 0 ? "the same decision table" : "not the same decision table")}.",
                Differences = differences
            });
        }

        _artifacts.Sweeps.Add(new SweepResult
        {
            Id = "M2",
            Name = "Cross-copy rule equivalence (added)",
            Method = "Decision-table diff over shared thresholds; comparison artifact generated rather " +
                     "than asserted",
            Hits = _artifacts.Equivalence.Count
        });
    }

    /// <summary>
    /// Cross-language clone detection for arithmetic, on a normalised operator and literal
    /// signature. Reported as a candidate with its similarity artifact — never as an edge.
    /// </summary>
    public void MapArithmeticClones(string repoRoot)
    {
        var signatures = new List<(string Owner, string Signature, Provenance Provenance)>();

        foreach (var file in _code.Files)
        foreach (var method in file.Root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var signature = ArithmeticSignature(method.ToString());
            if (signature.Length < 8) continue;
            var owner = method.Ancestors().OfType<ClassDeclarationSyntax>().First().Identifier.ValueText + "." + method.Identifier.ValueText;
            signatures.Add((owner, signature, _code.Prov(file, method.SpanStart, "M2.ArithmeticSignature", method.Identifier.ValueText)));
        }

        foreach (var sqlFile in Directory.GetFiles(Path.Combine(repoRoot, "database"), "*.sql", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(sqlFile);
            var rel = Paths.Rel(repoRoot, sqlFile);
            var signature = ArithmeticSignature(text);
            if (signature.Length < 8) continue;
            signatures.Add((rel, signature, new Provenance(rel, 1, "M2.ArithmeticSignature", "PL/SQL body")));
        }

        for (var i = 0; i < signatures.Count; i++)
        for (var j = i + 1; j < signatures.Count; j++)
        {
            var similarity = Similarity(signatures[i].Signature, signatures[j].Signature);
            if (similarity < 0.7) continue;
            if (signatures[i].Owner == signatures[j].Owner) continue;

            _artifacts.Equivalence.Add(new EquivalenceFinding
            {
                Id = "EQ-" + Ids.Hash(signatures[i].Owner, signatures[j].Owner, "arith"),
                Verdict = similarity >= 0.95 ? "candidate-clone-strong" : "candidate-clone",
                LeftRuleId = signatures[i].Owner,
                RightRuleId = signatures[j].Owner,
                Summary = $"Normalised arithmetic signatures match at {similarity:P0} across " +
                          $"{signatures[i].Provenance.File} and {signatures[j].Provenance.File}.",
                Differences =
                {
                    signatures[i].Owner + ": " + signatures[i].Signature,
                    signatures[j].Owner + ": " + signatures[j].Signature
                }
            });
        }
    }

    private static string ArithmeticSignature(string code)
    {
        var operators = code.Where(c => c is '+' or '-' or '*' or '/').ToList();
        var hasPower = code.Contains("Math.Pow") || code.Contains("POWER(", StringComparison.OrdinalIgnoreCase);
        var hasRound = code.Contains("Math.Round") || code.Contains("ROUND(", StringComparison.OrdinalIgnoreCase);
        return string.Concat(operators) + (hasPower ? "^" : string.Empty) + (hasRound ? "R" : string.Empty);
    }

    private static double Similarity(string a, string b)
    {
        var setA = a.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        var setB = b.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        var keys = setA.Keys.Union(setB.Keys).ToList();
        double intersection = keys.Sum(k => Math.Min(setA.GetValueOrDefault(k), setB.GetValueOrDefault(k)));
        double union = keys.Sum(k => Math.Max(setA.GetValueOrDefault(k), setB.GetValueOrDefault(k)));
        return union == 0 ? 0 : intersection / union;
    }

    // ------------------------------------------------------------------ small helpers

    private static string Code(string area) => area.ToUpperInvariant()[..Math.Min(4, area.Length)];

    private static string Humanise(string identifier)
    {
        var spaced = string.Concat(identifier.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    private static List<string> Identifiers(SyntaxNode node) =>
        node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Select(i => i.Identifier.ValueText).Distinct().ToList();

    private static List<string> Literals(SyntaxNode node) =>
        node.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>()
            .Select(l => l.Token.ValueText?.ToString() ?? l.ToString()).Distinct().ToList();

    private static IEnumerable<string> NumbersIn(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"-?\d+(\.\d+)?").Select(m => m.Value.TrimEnd('m', 'M'));
}
