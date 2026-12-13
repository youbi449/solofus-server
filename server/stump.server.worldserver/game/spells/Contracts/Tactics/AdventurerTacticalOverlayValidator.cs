using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Tactics
{
    public sealed class AdventurerTacticalOverlayValidationReport
    {
        public string Status { get; set; }
        public int ManifestVersion { get; set; }
        public int EntryCount { get; set; }
        public int IssueCount { get; set; }
        public List<AdventurerTacticalOverlayValidationIssue> Issues { get; } =
            new List<AdventurerTacticalOverlayValidationIssue>();
        public List<AdventurerTacticalOverlayValidatedEntry> ValidatedEntries { get; } =
            new List<AdventurerTacticalOverlayValidatedEntry>();
    }

    public sealed class AdventurerTacticalOverlayValidatedEntry
    {
        public int BreedId { get; set; }
        public string BreedName { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string TacticalPriority { get; set; }
        public int RequiredMechanicEdgeCount { get; set; }
        public int ReservedFollowUpSpellCount { get; set; }
    }

    public sealed class AdventurerTacticalOverlayValidationIssue
    {
        public string Code { get; set; }
        public int? BreedId { get; set; }
        public int? SpellId { get; set; }
        public string Message { get; set; }
    }

    public sealed class AdventurerTacticalOverlayValidator
    {
        public AdventurerTacticalOverlayValidationReport Validate(
            AdventurerTacticalOverlayManifest manifest = null,
            SpellContractRegistry registry = null,
            IReadOnlyCollection<AdventurerMechanicGraph> graphs = null)
        {
            manifest = manifest ?? AdventurerTacticalOverlayManifest.CreateDefault();
            registry = registry ?? new AdventurerSpellInventoryBuilder().BuildRegistry();
            graphs = graphs ?? new AdventurerMechanicGraphBuilder().BuildGraphs(registry);

            var report = new AdventurerTacticalOverlayValidationReport
            {
                ManifestVersion = manifest.Version,
                EntryCount = manifest.Entries.Count
            };
            var spellsById = registry.Spells.ToDictionary(spell => spell.SpellId);
            var graphsByBreed = graphs.ToDictionary(graph => (int)graph.Breed);

            if (manifest.Version <= 0)
                AddIssue(report, "INVALID_VERSION", null, null, "Tactical overlay manifest version must be positive.");

            foreach (var entry in manifest.Entries)
                ValidateEntry(report, entry, spellsById, graphsByBreed);

            report.IssueCount = report.Issues.Count;
            report.Status = report.IssueCount == 0 ? "pass" : "fail";
            return report;
        }

        private static void ValidateEntry(
            AdventurerTacticalOverlayValidationReport report,
            AdventurerTacticalOverlayEntry entry,
            IReadOnlyDictionary<int, SpellMechanicalContract> spellsById,
            IReadOnlyDictionary<int, AdventurerMechanicGraph> graphsByBreed)
        {
            SpellMechanicalContract spell;
            if (!spellsById.TryGetValue(entry.SpellId, out spell))
            {
                AddIssue(report, "UNKNOWN_SPELL", entry.BreedId, entry.SpellId,
                    "Overlay references a spellId that is absent from the generated adventurer spell registry.");
                return;
            }

            if (!spell.Levels.Any(level => (int)level.Breed == entry.BreedId))
                AddIssue(report, "BREED_MISMATCH", entry.BreedId, entry.SpellId,
                    "Overlay breed does not match the generated spell contract breed.");

            AdventurerMechanicGraph graph;
            if (!graphsByBreed.TryGetValue(entry.BreedId, out graph))
            {
                AddIssue(report, "MISSING_BREED_GRAPH", entry.BreedId, entry.SpellId,
                    "Overlay breed has no generated mechanic graph.");
                return;
            }

            if (!graph.SpellIds.Contains(entry.SpellId))
                AddIssue(report, "SPELL_NOT_IN_BREED_GRAPH", entry.BreedId, entry.SpellId,
                    "Overlay spell is absent from the generated mechanic graph for its breed.");

            if (entry.RequiredMechanicEdges.Count == 0)
                AddIssue(report, "NO_MECHANIC_EDGE", entry.BreedId, entry.SpellId,
                    "Every tactical overlay entry must pin at least one generated mechanic graph edge.");

            foreach (var edgeRef in entry.RequiredMechanicEdges)
                ValidateEdgeRef(report, entry, edgeRef, graph, spellsById);

            foreach (var followUpSpellId in entry.ReservedFollowUpSpellIds)
                ValidateFollowUpSpell(report, entry, followUpSpellId, spellsById, graphsByBreed);

            report.ValidatedEntries.Add(new AdventurerTacticalOverlayValidatedEntry
            {
                BreedId = entry.BreedId,
                BreedName = entry.BreedName,
                SpellId = entry.SpellId,
                SpellName = entry.SpellName,
                TacticalPriority = entry.TacticalPriority,
                RequiredMechanicEdgeCount = entry.RequiredMechanicEdges.Count,
                ReservedFollowUpSpellCount = entry.ReservedFollowUpSpellIds.Count
            });
        }

        private static void ValidateEdgeRef(
            AdventurerTacticalOverlayValidationReport report,
            AdventurerTacticalOverlayEntry entry,
            AdventurerTacticalMechanicEdgeRef edgeRef,
            AdventurerMechanicGraph graph,
            IReadOnlyDictionary<int, SpellMechanicalContract> spellsById)
        {
            if (string.IsNullOrWhiteSpace(edgeRef.Kind))
            {
                AddIssue(report, "MISSING_EDGE_KIND", entry.BreedId, entry.SpellId,
                    "Overlay mechanic edge reference is missing its kind.");
                return;
            }

            if (!TryValidateSpellNode(report, entry, edgeRef.From, spellsById))
                return;
            if (!TryValidateSpellNode(report, entry, edgeRef.To, spellsById))
                return;

            var exists = graph.Edges.Any(edge =>
                edge.SpellId == entry.SpellId
                && string.Equals(edge.Kind, edgeRef.Kind, StringComparison.Ordinal)
                && (string.IsNullOrWhiteSpace(edgeRef.From) || string.Equals(edge.From, edgeRef.From, StringComparison.Ordinal))
                && (string.IsNullOrWhiteSpace(edgeRef.To) || string.Equals(edge.To, edgeRef.To, StringComparison.Ordinal)));

            if (!exists)
            {
                AddIssue(report, "MISSING_MECHANIC_EDGE", entry.BreedId, entry.SpellId,
                    string.Format(
                        "Overlay references mechanic edge kind='{0}', from='{1}', to='{2}', but the generated graph does not contain it.",
                        edgeRef.Kind,
                        edgeRef.From ?? string.Empty,
                        edgeRef.To ?? string.Empty));
            }
        }

        private static bool TryValidateSpellNode(
            AdventurerTacticalOverlayValidationReport report,
            AdventurerTacticalOverlayEntry entry,
            string node,
            IReadOnlyDictionary<int, SpellMechanicalContract> spellsById)
        {
            int spellId;
            if (!TryParseSpellNode(node, out spellId))
                return true;

            if (spellsById.ContainsKey(spellId))
                return true;

            AddIssue(report, "UNKNOWN_EDGE_SPELL", entry.BreedId, entry.SpellId,
                "Overlay mechanic edge references spell node " + node + " that is absent from the generated registry.");
            return false;
        }

        private static void ValidateFollowUpSpell(
            AdventurerTacticalOverlayValidationReport report,
            AdventurerTacticalOverlayEntry entry,
            int followUpSpellId,
            IReadOnlyDictionary<int, SpellMechanicalContract> spellsById,
            IReadOnlyDictionary<int, AdventurerMechanicGraph> graphsByBreed)
        {
            if (!spellsById.ContainsKey(followUpSpellId))
            {
                AddIssue(report, "UNKNOWN_FOLLOWUP_SPELL", entry.BreedId, entry.SpellId,
                    "Overlay reserves a follow-up spellId that is absent from the generated registry.");
                return;
            }

            AdventurerMechanicGraph graph;
            if (graphsByBreed.TryGetValue(entry.BreedId, out graph) && !graph.SpellIds.Contains(followUpSpellId))
                AddIssue(report, "FOLLOWUP_SPELL_NOT_IN_BREED_GRAPH", entry.BreedId, entry.SpellId,
                    "Overlay reserves a follow-up spell that is absent from the same breed mechanic graph.");
        }

        private static bool TryParseSpellNode(string node, out int spellId)
        {
            spellId = 0;
            const string Prefix = "spell:";
            if (string.IsNullOrWhiteSpace(node) || !node.StartsWith(Prefix, StringComparison.Ordinal))
                return false;

            return int.TryParse(node.Substring(Prefix.Length), out spellId);
        }

        private static void AddIssue(
            AdventurerTacticalOverlayValidationReport report,
            string code,
            int? breedId,
            int? spellId,
            string message)
        {
            report.Issues.Add(new AdventurerTacticalOverlayValidationIssue
            {
                Code = code,
                BreedId = breedId,
                SpellId = spellId,
                Message = message
            });
        }
    }
}
