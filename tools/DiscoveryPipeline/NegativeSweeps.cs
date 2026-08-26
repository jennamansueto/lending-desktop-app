using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Contoso.Discovery;

/// <summary>
/// S7-S10 and M3.
///
/// S7-S10 are expected to find nothing in this codebase. They are still run, and their zero is
/// recorded with the patterns that produced it: "there are no scheduled jobs" and "there is no
/// messaging" are load-bearing assumptions for a target architecture with an orchestration layer,
/// and an assumption with a matcher behind it is a different object from an assumption.
/// </summary>
public static class NegativeSweeps
{
    private static readonly string[] JobPatterns =
    {
        @"DBA_SCHEDULER", @"DBMS_SCHEDULER", @"CREATE\s+JOB", @"System\.Timers\.Timer",
        @"System\.Threading\.Timer", @"ServiceBase", @"<Task\b", @"crontab", @"Quartz"
    };

    private static readonly string[] QueuePatterns =
    {
        @"RabbitMQ", @"IModel\b", @"BasicPublish", @"routingKey", @"ExchangeDeclare",
        @"System\.Messaging", @"MSMQ", @"ServiceBusClient", @"KafkaProducer", @"IBusControl"
    };

    private static readonly string[] IntegrationPatterns =
    {
        @"HttpClient", @"WebRequest", @"WebClient", @"System\.ServiceModel", @"ChannelFactory",
        @"SoapHttpClientProtocol", @"RestClient", @"<endpoint\b", @"https?://"
    };

    public static void Run(DiscoveryArtifacts artifacts, string repoRoot)
    {
        var sourceFiles = Directory.EnumerateFiles(repoRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains("/.git/") && Paths.IsSubjectOfDiscovery(repoRoot, f))
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".sql") || f.EndsWith(".config") ||
                        f.EndsWith(".xml") || f.EndsWith(".csproj") || f.EndsWith(".yml"))
            .OrderBy(f => f)
            .ToList();

        artifacts.Sweeps.Add(Scan("S7", "Job and timer inventory", JobPatterns, sourceFiles, repoRoot, artifacts,
            "No scheduler jobs, service timers or Task Scheduler definitions. Note that " +
            "database/seed/generate_schedules.sql is an anonymous PL/SQL block that looks like batch " +
            "process logic and is in fact seed tooling — classified explicitly so it is not migrated as a job."));

        artifacts.Sweeps.Add(Scan("S8", "Queue topology", QueuePatterns, sourceFiles, repoRoot, artifacts,
            "No messaging of any kind. Evidence class E3 is empty for this system."));

        artifacts.Sweeps.Add(Scan("S9", "External integration sites", IntegrationPatterns, sourceFiles, repoRoot, artifacts,
            "No HTTP/WCF/SOAP clients and no endpoints in configuration. The only out-of-process " +
            "boundary is Oracle, so evidence class E5 is empty."));

        var projects = Directory.GetFiles(repoRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(f => Paths.IsSubjectOfDiscovery(repoRoot, f)).ToList();
        var references = projects.SelectMany(p => Regex.Matches(File.ReadAllText(p), @"ProjectReference\s+Include=""([^""]+)""")
            .Select(m => $"{Path.GetFileNameWithoutExtension(p)} → {Path.GetFileNameWithoutExtension(m.Groups[1].Value.Replace('\\', '/'))}"))
            .ToList();
        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "S10",
            Name = "Shared-library fan-in",
            Method = "ProjectReference graph across the solution",
            Hits = references.Count,
            NegativeResult = references.Count == 0,
            Note = $"{projects.Count} projects, {references.Count} project reference(s)" +
                   (references.Count == 0 ? string.Empty : ": " + string.Join("; ", references)) +
                   ". No load-bearing shared library exists, so fan-in cannot be used to prioritise the slice " +
                   "the way the source methodology assumes."
        });

        SweepConfig(artifacts, repoRoot, sourceFiles);
    }

    private static SweepResult Scan(string id, string name, string[] patterns, List<string> files,
        string repoRoot, DiscoveryArtifacts artifacts, string note)
    {
        var hits = 0;
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var pattern in patterns)
            {
                foreach (Match m in Regex.Matches(text, pattern, RegexOptions.IgnoreCase))
                {
                    hits++;
                    artifacts.AddNode(new Node
                    {
                        Id = $"{id.ToLowerInvariant()}:{Ids.Hash(file, m.Value)}",
                        Kind = id switch { "S7" => NodeKind.Job, "S8" => NodeKind.Queue, _ => NodeKind.ExternalSystem },
                        Label = m.Value,
                        Provenance = { new Provenance(Paths.Rel(repoRoot, file), Paths.LineOf(text, m.Index), id + ".PatternHit", m.Value) }
                    });
                }
            }
        }

        return new SweepResult
        {
            Id = id,
            Name = name,
            Method = "Pattern scan across all source, SQL, project and configuration files of the " +
                     "system under discovery (the pipeline's own sources are excluded)",
            Hits = hits,
            NegativeResult = hits == 0,
            Patterns = patterns.ToList(),
            // The narrative note describes an empty result, so it is only allowed to be attached to one.
            Note = hits == 0 ? note : $"{hits} pattern hit(s) — review before treating this area as empty."
        };
    }

    /// <summary>
    /// M3 — configuration-key reachability. Not in the source methodology. Config that nothing
    /// reads is a migration trap: it looks like behaviour that must be preserved and is not.
    /// </summary>
    private static void SweepConfig(DiscoveryArtifacts artifacts, string repoRoot, List<string> sourceFiles)
    {
        var configFiles = sourceFiles.Where(f => f.EndsWith(".config")).ToList();
        var csharp = sourceFiles.Where(f => f.EndsWith(".cs")).ToDictionary(f => f, File.ReadAllText);
        var unused = 0;
        var total = 0;

        foreach (var configFile in configFiles)
        {
            var rel = Paths.Rel(repoRoot, configFile);
            var text = File.ReadAllText(configFile);
            var doc = XDocument.Parse(text);

            var keys = doc.Descendants("add")
                .Select(a => (Kind: a.Parent?.Name.LocalName ?? "unknown",
                              Key: a.Attribute("key")?.Value ?? a.Attribute("name")?.Value,
                              Value: a.Attribute("value")?.Value ?? a.Attribute("connectionString")?.Value))
                .Where(k => k.Key is not null)
                .ToList();

            foreach (var (kind, key, value) in keys)
            {
                total++;
                var referenced = csharp.Any(kv => kv.Value.Contains($"\"{key}\"", StringComparison.Ordinal));
                var index = text.IndexOf(key!, StringComparison.Ordinal);
                var prov = new Provenance(rel, Paths.LineOf(text, index < 0 ? 0 : index), "M3.ConfigKey", $"{kind}: {key}");

                artifacts.AddNode(new Node
                {
                    Id = "config:" + key,
                    Kind = NodeKind.ConfigKey,
                    Label = key!,
                    Owner = rel,
                    Provenance = { prov },
                    Attributes = { ["section"] = kind, ["referencedInCode"] = referenced.ToString().ToLowerInvariant() }
                });

                if (!referenced)
                {
                    unused++;
                    artifacts.Unresolved.Add(new UnresolvedItem
                    {
                        Id = "UNR-" + Ids.Hash("config", key!),
                        Kind = "unread-config-key",
                        Question = $"Configuration key '{key}' (= {value}) is never read by any code path. " +
                                   "Confirm it is vestigial before carrying it into the target configuration.",
                        Escalation = "SME",
                        Evidence = { prov }
                    });
                }

                if (kind == "connectionStrings" && value?.Contains("Password=", StringComparison.OrdinalIgnoreCase) == true)
                {
                    artifacts.Unresolved.Add(new UnresolvedItem
                    {
                        Id = "UNR-" + Ids.Hash("secret", key!),
                        Kind = "plaintext-credential",
                        Question = $"Connection string '{key}' carries a plaintext database password in " +
                                   "version control. Needs a secret-management decision before the target " +
                                   "service layer is stood up.",
                        Escalation = "SME",
                        Evidence = { prov }
                    });
                }
            }
        }

        artifacts.Sweeps.Add(new SweepResult
        {
            Id = "M3",
            Name = "Configuration-key reachability (added)",
            Method = "Parse *.config add/@key and add/@name; search source for the literal key",
            Hits = total,
            Note = $"{unused} of {total} keys are never read."
        });
    }
}
