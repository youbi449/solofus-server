using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class AdventurerMechanicGraph
    {
        public PlayableBreedEnum Breed { get; set; }
        public string BreedName { get; set; }
        public List<AdventurerMechanicNode> Nodes { get; } = new List<AdventurerMechanicNode>();
        public List<AdventurerMechanicEdge> Edges { get; } = new List<AdventurerMechanicEdge>();
        public List<int> SpellIds { get; } = new List<int>();
        public List<string> Fingerprints { get; } = new List<string>();
    }

    public sealed class AdventurerMechanicNode
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Label { get; set; }
        public int? SpellId { get; set; }
        public int? EffectId { get; set; }
        public int? StateId { get; set; }
        public int? EntityId { get; set; }
    }

    public sealed class AdventurerMechanicEdge
    {
        public string From { get; set; }
        public string To { get; set; }
        public string Kind { get; set; }
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public uint SpellLevelRowId { get; set; }
        public int EffectId { get; set; }
        public string Source { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
    }

    public sealed class AdventurerMechanicGraphExportReport
    {
        public string Status { get; set; }
        public int BreedCount { get; set; }
        public int NodeCount { get; set; }
        public int EdgeCount { get; set; }
        public string OutputDirectory { get; set; }
        public string MarkdownPath { get; set; }
        public List<AdventurerMechanicGraph> Graphs { get; } = new List<AdventurerMechanicGraph>();
    }

    public sealed class AdventurerMechanicGraphBuilder
    {
        public List<AdventurerMechanicGraph> BuildGraphs(SpellContractRegistry registry = null)
        {
            registry = registry ?? new AdventurerSpellInventoryBuilder().BuildRegistry();

            return registry.Spells
                .SelectMany(spell => spell.Levels.Select(level => new SpellGraphEntry(spell, level)))
                .GroupBy(item => item.level.Breed)
                .OrderBy(group => (int)group.Key)
                .Select(BuildGraph)
                .ToList();
        }

        public AdventurerMechanicGraphExportReport Export(string outputDirectory = null, string markdownPath = null)
        {
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            var directory = Path.GetFullPath(string.IsNullOrWhiteSpace(outputDirectory)
                ? Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", "mechanics")
                : outputDirectory);
            var reportPath = Path.GetFullPath(string.IsNullOrWhiteSpace(markdownPath)
                ? Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", "mechanic-report.md")
                : markdownPath);
            var graphs = BuildGraphs();

            Directory.CreateDirectory(directory);
            foreach (var graph in graphs)
            {
                var path = Path.Combine(directory, SanitizeFileName(graph.BreedName) + ".json");
                File.WriteAllText(path, JsonConvert.SerializeObject(graph, Formatting.Indented));
            }

            var plan = ReadProbePlan();
            var coverage = ReadRuntimeProbeCoverage();
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, RenderMarkdown(graphs, plan, coverage));

            var report = new AdventurerMechanicGraphExportReport
            {
                Status = ComputeReportStatus(graphs, plan, coverage),
                BreedCount = graphs.Count,
                NodeCount = graphs.Sum(graph => graph.Nodes.Count),
                EdgeCount = graphs.Sum(graph => graph.Edges.Count),
                OutputDirectory = directory,
                MarkdownPath = reportPath
            };
            report.Graphs.AddRange(graphs);
            return report;
        }

        private static AdventurerMechanicGraph BuildGraph(IGrouping<PlayableBreedEnum, SpellGraphEntry> breedGroup)
        {
            var graph = new AdventurerMechanicGraph
            {
                Breed = breedGroup.Key,
                BreedName = breedGroup.Key.ToString()
            };
            var nodes = new Dictionary<string, AdventurerMechanicNode>();
            var edges = new HashSet<string>();

            foreach (var item in breedGroup.OrderBy(x => x.level.SpellId).ThenBy(x => x.level.SpellLevel))
            {
                SpellMechanicalContract spell = item.spell;
                SpellLevelMechanicalContract level = item.level;
                var spellNode = "spell:" + level.SpellId;
                AddNode(nodes, graph, new AdventurerMechanicNode
                {
                    Id = spellNode,
                    Kind = "Spell",
                    Label = level.SpellName,
                    SpellId = level.SpellId
                });
                AddUnique(graph.SpellIds, level.SpellId);
                AddUnique(graph.Fingerprints, level.Fingerprint);

                foreach (var effect in level.NormalEffects.Concat(level.CriticalEffects))
                    AddEffectMechanics(graph, nodes, edges, level, effect);
            }

            return graph;
        }

        private static void AddEffectMechanics(
            AdventurerMechanicGraph graph,
            Dictionary<string, AdventurerMechanicNode> nodes,
            HashSet<string> edges,
            SpellLevelMechanicalContract level,
            SpellEffectContract effect)
        {
            var spellNode = "spell:" + level.SpellId;

            foreach (var transition in effect.StateTransitions)
            {
                var stateNode = "state:" + transition.StateId;
                AddNode(nodes, graph, new AdventurerMechanicNode
                {
                    Id = stateNode,
                    Kind = "State",
                    Label = "State " + transition.StateId,
                    StateId = transition.StateId
                });
                AddEdge(graph, edges, spellNode, stateNode,
                    transition.Operation == "Remove" ? "ConsumesState" : "AppliesState",
                    level,
                    effect,
                    transition.Status,
                    transition.Operation);
            }

            foreach (var transition in effect.EntityTransitions)
            {
                var entityNode = "entity:" + transition.EntityId;
                AddNode(nodes, graph, new AdventurerMechanicNode
                {
                    Id = entityNode,
                    Kind = "SummonEntity",
                    Label = "Entity " + transition.EntityId,
                    EntityId = transition.EntityId
                });
                AddEdge(graph, edges, spellNode, entityNode, "CreatesEntity", level, effect, transition.Status, transition.Ownership);
            }

            if (effect.SubSpellId.HasValue)
            {
                var subSpellNode = "spell:" + effect.SubSpellId.Value;
                AddNode(nodes, graph, new AdventurerMechanicNode
                {
                    Id = subSpellNode,
                    Kind = "Spell",
                    Label = "Spell " + effect.SubSpellId.Value,
                    SpellId = effect.SubSpellId.Value
                });
                AddEdge(graph, edges, spellNode, subSpellNode, "TriggersSpell", level, effect, effect.Status, "level " + effect.SubSpellLevel.GetValueOrDefault(1));
            }

            if (!string.IsNullOrWhiteSpace(effect.ExpectedOwnership) || HasPredicate(effect.TargetPredicate, TargetPredicateKind.IsSummoner))
            {
                var ownedNode = "entity:owned-summon";
                AddNode(nodes, graph, new AdventurerMechanicNode
                {
                    Id = ownedNode,
                    Kind = "SummonEntity",
                    Label = "Owned summon"
                });
                AddEdge(graph, edges, spellNode, ownedNode, "TargetsOwnedEntity", level, effect, effect.Status, effect.ExpectedOwnership);
            }

            foreach (var outcome in effect.ExpectedOutcomes)
                AddOutcome(graph, nodes, edges, level, effect, outcome);
        }

        private static void AddOutcome(
            AdventurerMechanicGraph graph,
            Dictionary<string, AdventurerMechanicNode> nodes,
            HashSet<string> edges,
            SpellLevelMechanicalContract level,
            SpellEffectContract effect,
            OutcomeContract outcome)
        {
            var spellNode = "spell:" + level.SpellId;
            switch (outcome.Kind)
            {
                case OutcomeContractKind.Damage:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "damage", "Damage", "ProducesDamage", level, effect, outcome);
                    break;
                case OutcomeContractKind.EffectiveHeal:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "heal", "Heal", "ProducesHeal", level, effect, outcome);
                    break;
                case OutcomeContractKind.EffectiveBuff:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "buff:" + effect.RawEffectId, "Buff " + effect.RawEffectId, "BuffsEntity", level, effect, outcome);
                    break;
                case OutcomeContractKind.EffectiveDebuff:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "debuff:" + effect.RawEffectId, "Debuff " + effect.RawEffectId, "DebuffsEntity", level, effect, outcome);
                    break;
                case OutcomeContractKind.Movement:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "movement", "Movement", "MovesEntity", level, effect, outcome);
                    break;
                case OutcomeContractKind.SetupCreated:
                    AddOutcomeEdge(graph, nodes, edges, spellNode, "setup:" + (outcome.Detail ?? effect.RawEffectId.ToString()), outcome.Detail ?? "Setup", "CreatesEntity", level, effect, outcome);
                    break;
            }
        }

        private static void AddOutcomeEdge(
            AdventurerMechanicGraph graph,
            Dictionary<string, AdventurerMechanicNode> nodes,
            HashSet<string> edges,
            string from,
            string nodeKey,
            string label,
            string edgeKind,
            SpellLevelMechanicalContract level,
            SpellEffectContract effect,
            OutcomeContract outcome)
        {
            var nodeId = "outcome:" + nodeKey;
            AddNode(nodes, graph, new AdventurerMechanicNode
            {
                Id = nodeId,
                Kind = label.StartsWith("Buff") ? "Buff" : label,
                Label = label,
                EffectId = effect.RawEffectId
            });
            AddEdge(graph, edges, from, nodeId, edgeKind, level, effect, outcome.Status, outcome.Detail);
        }

        private static void AddNode(
            Dictionary<string, AdventurerMechanicNode> nodes,
            AdventurerMechanicGraph graph,
            AdventurerMechanicNode node)
        {
            if (nodes.ContainsKey(node.Id))
                return;

            nodes.Add(node.Id, node);
            graph.Nodes.Add(node);
        }

        private static void AddEdge(
            AdventurerMechanicGraph graph,
            HashSet<string> edges,
            string from,
            string to,
            string kind,
            SpellLevelMechanicalContract level,
            SpellEffectContract effect,
            ContractVerificationStatus status,
            string detail)
        {
            var key = string.Join("|", from, to, kind, level.SpellLevelRowId, effect.RawEffectId, detail ?? string.Empty);
            if (!edges.Add(key))
                return;

            graph.Edges.Add(new AdventurerMechanicEdge
            {
                From = from,
                To = to,
                Kind = kind,
                SpellId = level.SpellId,
                SpellLevel = level.SpellLevel,
                SpellLevelRowId = level.SpellLevelRowId,
                EffectId = effect.RawEffectId,
                Source = effect.Source,
                Status = status.ToString(),
                Detail = detail
            });
        }

        private static bool HasPredicate(TargetPredicateNode node, TargetPredicateKind kind)
        {
            return node != null && (node.Kind == kind || node.Children.Any(child => HasPredicate(child, kind)));
        }

        private static void AddUnique<T>(List<T> items, T value)
        {
            var text = value as string;
            if (text != null && string.IsNullOrWhiteSpace(text))
                return;

            if (items.Contains(value))
                return;

            items.Add(value);
        }

        private sealed class SpellGraphEntry
        {
            public SpellGraphEntry(SpellMechanicalContract spell, SpellLevelMechanicalContract level)
            {
                this.spell = spell;
                this.level = level;
            }

            public readonly SpellMechanicalContract spell;
            public readonly SpellLevelMechanicalContract level;
        }

        private static string RenderMarkdown(List<AdventurerMechanicGraph> graphs, ProbePlanSummary plan, RuntimeProbeCoverageSummary coverage)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Spell Contract Report");
            sb.AppendLine();
            sb.AppendLine("- Status: `" + ComputeReportStatus(graphs, plan, coverage) + "`");
            sb.AppendLine("- Breeds: `" + graphs.Count + "`");
            sb.AppendLine("- Nodes: `" + graphs.Sum(graph => graph.Nodes.Count) + "`");
            sb.AppendLine("- Edges: `" + graphs.Sum(graph => graph.Edges.Count) + "`");
            AppendProbePlan(sb, plan);
            AppendRuntimeProbeCoverage(sb, coverage);
            sb.AppendLine();
            sb.AppendLine("| Breed | Spells | Fingerprints | Nodes | Edges | Key mechanics |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | --- |");
            foreach (var graph in graphs.OrderBy(graph => (int)graph.Breed))
            {
                var mechanics = string.Join(", ", graph.Edges
                    .Select(edge => edge.Kind)
                    .Distinct()
                    .OrderBy(kind => kind)
                    .Take(8));
                sb.AppendLine(string.Format(
                    "| {0} | {1} | {2} | {3} | {4} | {5} |",
                    graph.BreedName,
                    graph.SpellIds.Count,
                    graph.Fingerprints.Count,
                    graph.Nodes.Count,
                    graph.Edges.Count,
                    mechanics));
            }

            return sb.ToString();
        }

        private static string ComputeReportStatus(
            List<AdventurerMechanicGraph> graphs,
            ProbePlanSummary plan,
            RuntimeProbeCoverageSummary coverage)
        {
            if (graphs.Count != 19)
                return "fail";
            if (plan.Status != "planned" || coverage.Status != "pass")
                return "incomplete";
            return "pass";
        }

        private static void AppendRuntimeProbeCoverage(StringBuilder sb, RuntimeProbeCoverageSummary coverage)
        {
            sb.AppendLine("- Runtime probe coverage artifact: `" + coverage.Path + "`");
            sb.AppendLine("- Runtime probe coverage status: `" + coverage.Status + "`");
            if (coverage.Status == "invalid")
            {
                sb.AppendLine("- Runtime probe coverage error: `" + EscapeMarkdown(coverage.Error) + "`");
            }

            sb.AppendLine("- Runtime probe total fingerprints: `" + coverage.TotalFingerprintCount + "`");
            sb.AppendLine("- Runtime probe covered fingerprints: `" + coverage.CoveredFingerprintCount + "`");
            sb.AppendLine("- Runtime probe fully covered fingerprints: `" + coverage.FullyCoveredFingerprintCount + "`");
            sb.AppendLine("- Runtime probe fully supported plan fingerprints: `" + coverage.FullySupportedPlanFingerprintCount + "`");
            sb.AppendLine("- Runtime probe unsupported plan fingerprints: `" + coverage.UnsupportedPlanFingerprintCount + "`");
            sb.AppendLine("- Runtime probe missing fingerprints: `" + coverage.MissingFingerprintCount + "`");
            sb.AppendLine("- Runtime probe required probes: `" + coverage.RequiredProbeCount + "`");
            sb.AppendLine("- Runtime probe supported required probes: `" + coverage.SupportedRequiredProbeCount + "`");
            sb.AppendLine("- Runtime probe unsupported required probes: `" + coverage.UnsupportedRequiredProbeCount + "`");
            sb.AppendLine("- Runtime probe satisfied required probes: `" + coverage.SatisfiedRequiredProbeCount + "`");
            sb.AppendLine("- Runtime probe missing required probes: `" + coverage.MissingRequiredProbeCount + "`");
        }

        private static void AppendProbePlan(StringBuilder sb, ProbePlanSummary plan)
        {
            sb.AppendLine("- Runtime probe plan artifact: `" + plan.Path + "`");
            sb.AppendLine("- Runtime probe plan status: `" + plan.Status + "`");
            if (plan.Status == "invalid")
                sb.AppendLine("- Runtime probe plan error: `" + EscapeMarkdown(plan.Error) + "`");

            sb.AppendLine("- Runtime probe planned fingerprints: `" + plan.FingerprintCount + "`");
            sb.AppendLine("- Runtime probe required probes: `" + plan.RequiredProbeCount + "`");
            sb.AppendLine("- Runtime probe positive requirements: `" + plan.PositiveProbeRequirementCount + "`");
            sb.AppendLine("- Runtime probe negative requirements: `" + plan.NegativeProbeRequirementCount + "`");
        }

        private static ProbePlanSummary ReadProbePlan()
        {
            var path = ResolveRepositoryArtifactPath("probe-plan.json");
            if (!File.Exists(path))
            {
                return new ProbePlanSummary
                {
                    Path = path,
                    Status = "missing",
                    FingerprintCount = "unknown",
                    RequiredProbeCount = "unknown",
                    PositiveProbeRequirementCount = "unknown",
                    NegativeProbeRequirementCount = "unknown"
                };
            }

            try
            {
                var json = JObject.Parse(File.ReadAllText(path));
                return new ProbePlanSummary
                {
                    Path = path,
                    Status = ReadString(json, "Status", ReadString(json, "status", "unknown")),
                    FingerprintCount = ReadString(json, "FingerprintCount", "unknown"),
                    RequiredProbeCount = ReadString(json, "RequiredProbeCount", "unknown"),
                    PositiveProbeRequirementCount = ReadString(json, "PositiveProbeRequirementCount", "unknown"),
                    NegativeProbeRequirementCount = ReadString(json, "NegativeProbeRequirementCount", "unknown")
                };
            }
            catch (Exception e)
            {
                return new ProbePlanSummary
                {
                    Path = path,
                    Status = "invalid",
                    FingerprintCount = "unknown",
                    RequiredProbeCount = "unknown",
                    PositiveProbeRequirementCount = "unknown",
                    NegativeProbeRequirementCount = "unknown",
                    Error = e.GetType().Name + ": " + e.Message
                };
            }
        }

        private static RuntimeProbeCoverageSummary ReadRuntimeProbeCoverage()
        {
            var path = ResolveRepositoryArtifactPath("probe-coverage.json");
            if (!File.Exists(path))
            {
                return new RuntimeProbeCoverageSummary
                {
                    Path = path,
                    Status = "missing",
                    TotalFingerprintCount = "unknown",
                    CoveredFingerprintCount = "0",
                    FullyCoveredFingerprintCount = "0",
                    FullySupportedPlanFingerprintCount = "unknown",
                    UnsupportedPlanFingerprintCount = "unknown",
                    MissingFingerprintCount = "unknown",
                    RequiredProbeCount = "unknown",
                    SupportedRequiredProbeCount = "unknown",
                    UnsupportedRequiredProbeCount = "unknown",
                    SatisfiedRequiredProbeCount = "unknown",
                    MissingRequiredProbeCount = "unknown"
                };
            }

            try
            {
                var json = JObject.Parse(File.ReadAllText(path));
                return new RuntimeProbeCoverageSummary
                {
                    Path = path,
                    Status = ReadString(json, "status", "unknown"),
                    TotalFingerprintCount = ReadString(json, "totalFingerprintCount", "unknown"),
                    CoveredFingerprintCount = ReadString(json, "coveredFingerprintCount", "unknown"),
                    FullyCoveredFingerprintCount = ReadString(json, "fullyCoveredFingerprintCount", "unknown"),
                    FullySupportedPlanFingerprintCount = ReadString(json, "fullySupportedPlanFingerprintCount", "unknown"),
                    UnsupportedPlanFingerprintCount = ReadString(json, "unsupportedPlanFingerprintCount", "unknown"),
                    MissingFingerprintCount = ReadString(json, "missingFingerprintCount", "unknown"),
                    RequiredProbeCount = ReadString(json, "requiredProbeCount", "unknown"),
                    SupportedRequiredProbeCount = ReadString(json, "supportedRequiredProbeCount", "unknown"),
                    UnsupportedRequiredProbeCount = ReadString(json, "unsupportedRequiredProbeCount", "unknown"),
                    SatisfiedRequiredProbeCount = ReadString(json, "satisfiedRequiredProbeCount", "unknown"),
                    MissingRequiredProbeCount = ReadString(json, "missingRequiredProbeCount", "unknown")
                };
            }
            catch (Exception e)
            {
                return new RuntimeProbeCoverageSummary
                {
                    Path = path,
                    Status = "invalid",
                    TotalFingerprintCount = "unknown",
                    CoveredFingerprintCount = "unknown",
                    FullyCoveredFingerprintCount = "unknown",
                    FullySupportedPlanFingerprintCount = "unknown",
                    UnsupportedPlanFingerprintCount = "unknown",
                    MissingFingerprintCount = "unknown",
                    RequiredProbeCount = "unknown",
                    SupportedRequiredProbeCount = "unknown",
                    UnsupportedRequiredProbeCount = "unknown",
                    SatisfiedRequiredProbeCount = "unknown",
                    MissingRequiredProbeCount = "unknown",
                    Error = e.GetType().Name + ": " + e.Message
                };
            }
        }

        private static string ReadString(JObject json, string property, string fallback)
        {
            var token = json[property];
            return token == null ? fallback : token.ToString();
        }

        private static string EscapeMarkdown(string value)
        {
            return (value ?? string.Empty).Replace("`", "'");
        }

        private static string ResolveRepositoryArtifactPath(string fileName)
        {
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            return Path.GetFullPath(Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", fileName));
        }

        private static string FindRepositoryRoot(string startDirectory)
        {
            var directory = new DirectoryInfo(startDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "server"))
                    && Directory.Exists(Path.Combine(directory.FullName, "shared")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            return null;
        }

        private static string SanitizeFileName(string value)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars())
                value = value.Replace(invalid, '_');

            return value;
        }

        private sealed class RuntimeProbeCoverageSummary
        {
            public string Path { get; set; }
            public string Status { get; set; }
            public string TotalFingerprintCount { get; set; }
            public string CoveredFingerprintCount { get; set; }
            public string FullyCoveredFingerprintCount { get; set; }
            public string FullySupportedPlanFingerprintCount { get; set; }
            public string UnsupportedPlanFingerprintCount { get; set; }
            public string MissingFingerprintCount { get; set; }
            public string RequiredProbeCount { get; set; }
            public string SupportedRequiredProbeCount { get; set; }
            public string UnsupportedRequiredProbeCount { get; set; }
            public string SatisfiedRequiredProbeCount { get; set; }
            public string MissingRequiredProbeCount { get; set; }
            public string Error { get; set; }
        }

        private sealed class ProbePlanSummary
        {
            public string Path { get; set; }
            public string Status { get; set; }
            public string FingerprintCount { get; set; }
            public string RequiredProbeCount { get; set; }
            public string PositiveProbeRequirementCount { get; set; }
            public string NegativeProbeRequirementCount { get; set; }
            public string Error { get; set; }
        }
    }
}
