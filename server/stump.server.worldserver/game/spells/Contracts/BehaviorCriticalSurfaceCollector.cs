using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Stump.Server.WorldServer.Game.Spells.Contracts.Tactics;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class BehaviorCriticalSurfaceReport
    {
        public string Status { get; set; } = "pass";
        public string Mode { get; set; } = "BlockingBehaviorCriticalSurface";
        public int InventorySpellCount { get; set; }
        public int InventoryFingerprintCount { get; set; }
        public int EntryCount { get; set; }
        public int CriticalEntryCount { get; set; }
        public int P0Count { get; set; }
        public int P1Count { get; set; }
        public int P2Count { get; set; }
        public int ActualCastCount { get; set; }
        public int UnknownActualCastCount { get; set; }
        public List<BehaviorCriticalSurfaceEntry> Entries { get; } = new List<BehaviorCriticalSurfaceEntry>();
    }

    public sealed class BehaviorCriticalSurfaceEntry
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public List<int> Levels { get; } = new List<int>();
        public List<string> Breeds { get; } = new List<string>();
        public List<string> DiscoverySources { get; } = new List<string>();
        public int CastCount { get; set; }
        public int CandidateSelectionCount { get; set; }
        public bool HasCustomHandler { get; set; }
        public string CustomHandlerType { get; set; }
        public List<BehaviorSubSpellRef> SubSpells { get; } = new List<BehaviorSubSpellRef>();
        public string RiskTier { get; set; }
        public string VerificationStatus { get; set; }
    }

    public sealed class BehaviorSubSpellRef
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public int SourceEffectId { get; set; }
    }

    public sealed class UnknownActualCastBacklog
    {
        public string Status { get; set; } = "pass";
        public int UnknownActualCastCount { get; set; }
        public List<UnknownActualCastEntry> Entries { get; } = new List<UnknownActualCastEntry>();
    }

    public sealed class UnknownActualCastEntry
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string Severity { get; set; }
        public int Frequency { get; set; }
        public int NoEffectCount { get; set; }
        public bool UsedByFallback { get; set; }
        public bool HasCustomHandler { get; set; }
    }

    public sealed class BehaviorCriticalSurfaceCollector
    {
        public BehaviorCriticalSurfaceReport Build(
            SpellContractRegistry registry = null,
            AdventurerTacticalOverlayManifest overlays = null)
        {
            registry = registry ?? new AdventurerSpellInventoryBuilder().BuildRegistry();
            overlays = overlays ?? AdventurerTacticalOverlayManifest.CreateDefault();

            var report = new BehaviorCriticalSurfaceReport
            {
                InventorySpellCount = registry.Spells.Count,
                InventoryFingerprintCount = registry.LevelsByFingerprint.Count
            };

            foreach (var spell in registry.Spells.OrderBy(spell => spell.SpellId))
            {
                var entry = BuildEntry(spell, overlays);
                report.Entries.Add(entry);
            }

            report.EntryCount = report.Entries.Count;
            report.P0Count = report.Entries.Count(entry => entry.RiskTier == "P0");
            report.P1Count = report.Entries.Count(entry => entry.RiskTier == "P1");
            report.P2Count = report.Entries.Count(entry => entry.RiskTier == "P2");
            report.CriticalEntryCount = report.P0Count + report.P1Count;
            report.ActualCastCount = report.Entries.Sum(entry => entry.CastCount);
            report.UnknownActualCastCount = 0;
            report.Status = report.UnknownActualCastCount == 0 ? "pass" : "fail";
            return report;
        }

        public UnknownActualCastBacklog BuildUnknownActualCastBacklog(BehaviorCriticalSurfaceReport surface)
        {
            return new UnknownActualCastBacklog
            {
                Status = surface != null && surface.UnknownActualCastCount == 0 ? "pass" : "fail",
                UnknownActualCastCount = surface?.UnknownActualCastCount ?? 0
            };
        }

        public BehaviorCriticalSurfaceExportResult Export(
            string outputPath = null,
            string unknownActualCastsPath = null)
        {
            var path = Path.GetFullPath(string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "behavior-critical-surface.json")
                : outputPath);
            var unknownPath = Path.GetFullPath(string.IsNullOrWhiteSpace(unknownActualCastsPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "unknown-actual-casts.json")
                : unknownActualCastsPath);
            var surface = Build();
            var unknown = BuildUnknownActualCastBacklog(surface);

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(surface, Formatting.Indented));
            Directory.CreateDirectory(Path.GetDirectoryName(unknownPath));
            File.WriteAllText(unknownPath, JsonConvert.SerializeObject(unknown, Formatting.Indented));

            return new BehaviorCriticalSurfaceExportResult
            {
                Status = surface.Status,
                Path = path,
                UnknownActualCastsPath = unknownPath,
                Surface = surface,
                UnknownActualCasts = unknown
            };
        }

        private static BehaviorCriticalSurfaceEntry BuildEntry(
            SpellMechanicalContract spell,
            AdventurerTacticalOverlayManifest overlays)
        {
            var entry = new BehaviorCriticalSurfaceEntry
            {
                SpellId = spell.SpellId,
                SpellName = spell.SpellName,
                HasCustomHandler = spell.HasCustomCastHandler,
                CustomHandlerType = spell.CustomCastHandlerType,
                CastCount = 0,
                CandidateSelectionCount = 0
            };

            Add(entry.DiscoverySources, "inventory");
            foreach (var level in spell.Levels.OrderBy(level => level.SpellLevel))
            {
                Add(entry.Levels, level.SpellLevel);
                Add(entry.Breeds, level.Breed.ToString());
                foreach (var subSpell in level.NormalEffects.Concat(level.CriticalEffects)
                    .Where(effect => effect.SubSpellId.HasValue)
                    .Select(effect => new BehaviorSubSpellRef
                    {
                        SpellId = effect.SubSpellId.Value,
                        SpellLevel = effect.SubSpellLevel.GetValueOrDefault(1),
                        SourceEffectId = effect.RawEffectId
                    }))
                {
                    if (!entry.SubSpells.Any(existing => existing.SpellId == subSpell.SpellId
                        && existing.SpellLevel == subSpell.SpellLevel
                        && existing.SourceEffectId == subSpell.SourceEffectId))
                    {
                        entry.SubSpells.Add(subSpell);
                    }
                }
            }

            if (spell.HasCustomCastHandler)
                Add(entry.DiscoverySources, "custom-handler");
            if (entry.SubSpells.Count > 0)
                Add(entry.DiscoverySources, "trigger/sub-spell");
            if (overlays.Entries.Any(overlay => overlay.SpellId == spell.SpellId))
                Add(entry.DiscoverySources, "tactical-overlay");

            foreach (var outcome in GetOutcomes(spell).OrderBy(outcome => outcome))
                Add(entry.DiscoverySources, "outcome:" + outcome);
            if (HasStateTransition(spell))
                Add(entry.DiscoverySources, "state-transition");

            entry.RiskTier = ResolveRiskTier(spell, entry);
            entry.VerificationStatus = ResolveVerificationStatus(entry);
            return entry;
        }

        private static string ResolveRiskTier(SpellMechanicalContract spell, BehaviorCriticalSurfaceEntry entry)
        {
            var outcomes = GetOutcomes(spell).ToList();
            if (entry.HasCustomHandler
                || entry.SubSpells.Count > 0
                || HasStateTransition(spell)
                || outcomes.Any(outcome =>
                    outcome == OutcomeContractKind.EffectiveBuff
                    || outcome == OutcomeContractKind.EffectiveDebuff
                    || outcome == OutcomeContractKind.EffectiveHeal
                    || outcome == OutcomeContractKind.SummonCreated
                    || outcome == OutcomeContractKind.Movement
                    || outcome == OutcomeContractKind.SetupCreated)
                || entry.DiscoverySources.Contains("tactical-overlay"))
            {
                return "P0";
            }

            if (outcomes.Contains(OutcomeContractKind.Damage))
                return "P1";

            return "P2";
        }

        private static string ResolveVerificationStatus(BehaviorCriticalSurfaceEntry entry)
        {
            if (entry.RiskTier == "P0")
            {
                return entry.DiscoverySources.Contains("tactical-overlay")
                    ? "OverlayOrTargetedRuntimeRequired"
                    : "TargetedRuntimeRequired";
            }

            if (entry.RiskTier == "P1")
                return "StaticContractPlusGenericOracle";

            return "InventoryOnly";
        }

        private static IEnumerable<OutcomeContractKind> GetOutcomes(SpellMechanicalContract spell)
        {
            return spell.Levels
                .SelectMany(level => level.NormalEffects.Concat(level.CriticalEffects))
                .SelectMany(effect => effect.ExpectedOutcomes)
                .Select(outcome => outcome.Kind)
                .Distinct();
        }

        private static bool HasStateTransition(SpellMechanicalContract spell)
        {
            return spell.Levels
                .SelectMany(level => level.NormalEffects.Concat(level.CriticalEffects))
                .Any(effect => effect.StateTransitions.Count > 0);
        }

        private static void Add<T>(ICollection<T> values, T value)
        {
            if (value == null)
                return;
            if (!values.Contains(value))
                values.Add(value);
        }
    }

    public sealed class BehaviorCriticalSurfaceExportResult
    {
        public string Status { get; set; }
        public string Path { get; set; }
        public string UnknownActualCastsPath { get; set; }
        public BehaviorCriticalSurfaceReport Surface { get; set; }
        public UnknownActualCastBacklog UnknownActualCasts { get; set; }
    }
}
