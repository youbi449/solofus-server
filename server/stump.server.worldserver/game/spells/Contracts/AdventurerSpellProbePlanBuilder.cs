using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class AdventurerSpellProbePlanReport
    {
        public string Status { get; set; }
        public int FingerprintCount { get; set; }
        public int RequiredProbeCount { get; set; }
        public int PositiveProbeRequirementCount { get; set; }
        public int NegativeProbeRequirementCount { get; set; }
        public List<AdventurerSpellProbePlanEntry> Entries { get; } = new List<AdventurerSpellProbePlanEntry>();
    }

    public sealed class AdventurerSpellProbePlanEntry
    {
        public string Fingerprint { get; set; }
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public uint SpellLevelRowId { get; set; }
        public string SpellName { get; set; }
        public PlayableBreedEnum Breed { get; set; }
        public List<AdventurerSpellProbeRequirement> RequiredProbes { get; } = new List<AdventurerSpellProbeRequirement>();
    }

    public sealed class AdventurerSpellProbeRequirement
    {
        public string Kind { get; set; }
        public string Reason { get; set; }
        public bool IsPositive { get; set; }
    }

    public sealed class AdventurerSpellProbePlanBuilder
    {
        public AdventurerSpellProbePlanReport Build(SpellContractRegistry registry = null)
        {
            registry = registry ?? new AdventurerSpellInventoryBuilder().BuildRegistry();
            var report = new AdventurerSpellProbePlanReport();
            foreach (var pair in registry.LevelsByFingerprint.OrderBy(pair => pair.Value.SpellId).ThenBy(pair => pair.Value.SpellLevel))
            {
                var level = pair.Value;
                var entry = new AdventurerSpellProbePlanEntry
                {
                    Fingerprint = pair.Key,
                    SpellId = level.SpellId,
                    SpellLevel = level.SpellLevel,
                    SpellLevelRowId = level.SpellLevelRowId,
                    SpellName = level.SpellName,
                    Breed = level.Breed
                };

                AddBaseRequirements(entry);
                AddStateRequirements(entry, level);
                AddResourceRequirements(entry, level);
                AddCellRequirements(entry, level);
                AddOutcomeRequirements(entry, level);
                report.Entries.Add(entry);
            }

            report.FingerprintCount = report.Entries.Count;
            report.RequiredProbeCount = report.Entries.Sum(entry => entry.RequiredProbes.Count);
            report.PositiveProbeRequirementCount = report.Entries
                .SelectMany(entry => entry.RequiredProbes)
                .Count(requirement => requirement.IsPositive);
            report.NegativeProbeRequirementCount = report.RequiredProbeCount - report.PositiveProbeRequirementCount;
            report.Status = report.Entries.All(entry =>
                entry.RequiredProbes.Any(requirement => requirement.Kind == "Positive")
                && entry.RequiredProbes.Any(requirement => !requirement.IsPositive))
                    ? "planned"
                    : "fail";
            return report;
        }

        private static void AddBaseRequirements(AdventurerSpellProbePlanEntry entry)
        {
            AddRequirement(entry, "Positive", "valid target and usable fight state", true);
            AddRequirement(entry, "InvalidTarget", "wrong target must be rejected or produce no effect", false);
        }

        private static void AddStateRequirements(AdventurerSpellProbePlanEntry entry, SpellLevelMechanicalContract level)
        {
            if (level.Constraints.StatesRequired.Count > 0)
            {
                AddRequirement(entry, "RequiredStatePresent", "statesRequired must allow cast when present", true);
                AddRequirement(entry, "RequiredStateAbsent", "statesRequired must reject cast when absent", false);
            }

            if (level.Constraints.StatesForbidden.Count > 0)
            {
                AddRequirement(entry, "ForbiddenStateAbsent", "statesForbidden must allow cast when absent", true);
                AddRequirement(entry, "ForbiddenStatePresent", "statesForbidden must reject cast when present", false);
            }

            if (!string.IsNullOrWhiteSpace(level.Constraints.StatesCriterion)
                && !string.Equals(level.Constraints.StatesCriterion.Trim(), "null", System.StringComparison.OrdinalIgnoreCase))
            {
                AddRequirement(entry, "StateCriterionSatisfied", "statesCriterion must allow a satisfying state combination", true);
                AddRequirement(entry, "StateCriterionDenied", "statesCriterion must reject a failing state combination", false);
            }
        }

        private static void AddResourceRequirements(AdventurerSpellProbePlanEntry entry, SpellLevelMechanicalContract level)
        {
            if (level.Constraints.ApCost > 0)
                AddRequirement(entry, "InsufficientAp", "not enough AP must reject cast", false);

            if (level.Constraints.InitialCooldown > 0
                || level.Constraints.GlobalCooldown > 0
                || level.Constraints.MinCastInterval > 0)
            {
                AddRequirement(entry, "CooldownAvailable", "cooldown-free state must allow cast", true);
                AddRequirement(entry, "CooldownActive", "active cooldown must reject cast", false);
            }

            if (level.Constraints.MaxCastPerTurn > 0 || level.Constraints.MaxCastPerTarget > 0)
                AddRequirement(entry, "MaxCastReached", "cast limits must reject repeated casts", false);
        }

        private static void AddCellRequirements(AdventurerSpellProbePlanEntry entry, SpellLevelMechanicalContract level)
        {
            if (level.Constraints.NeedFreeCell)
            {
                AddRequirement(entry, "FreeCell", "needFreeCell requires a free target cell", true);
                AddRequirement(entry, "OccupiedCell", "needFreeCell must reject occupied cells", false);
            }

            if (level.Constraints.NeedTakenCell)
            {
                AddRequirement(entry, "OccupiedCell", "needTakenCell requires an occupied target cell", true);
                AddRequirement(entry, "EmptyCell", "needTakenCell must reject empty cells", false);
            }

            if (level.Constraints.NeedFreeTrapCell)
            {
                AddRequirement(entry, "FreeTrapCell", "needFreeTrapCell requires a trap-free target cell", true);
                AddRequirement(entry, "OccupiedTrapCell", "needFreeTrapCell must reject a cell occupied by an active trap", false);
            }

            if (level.Constraints.NeedVisibleEntity)
            {
                AddRequirement(entry, "VisibleEntity", "needVisibleEntity requires a visible fighter on the target cell", true);
                AddRequirement(entry, "InvisibleOrEmptyEntity", "needVisibleEntity must reject an empty or invisible target cell", false);
            }

            if (level.Constraints.NeedCellWithoutPortal)
            {
                AddRequirement(entry, "CellWithoutPortal", "needCellWithoutPortal requires a target cell without an active portal", true);
                AddRequirement(entry, "PortalCell", "needCellWithoutPortal must reject an active portal cell", false);
            }

            if (level.Constraints.PortalProjectionForbidden)
            {
                AddRequirement(entry, "DirectTarget", "portalProjectionForbidden must preserve the direct target cell", true);
                AddRequirement(entry, "PortalProjectionRejected", "portalProjectionForbidden must reject a cast that requires portal projection", false);
            }

            if (level.Constraints.MaxRange > 0)
            {
                AddRequirement(entry, "RangeValid", "target inside min/max range must be checked", true);
                AddRequirement(entry, "TooFar", "target beyond max range must reject cast", false);
            }

            if (level.Constraints.MinRange > 0)
                AddRequirement(entry, "TooClose", "target below min range must reject cast", false);

            if (level.Constraints.LineOfSight)
            {
                AddRequirement(entry, "LineOfSightPresent", "line of sight must allow cast", true);
                AddRequirement(entry, "LineOfSightBlocked", "blocked line of sight must reject cast", false);
            }
        }

        private static void AddOutcomeRequirements(AdventurerSpellProbePlanEntry entry, SpellLevelMechanicalContract level)
        {
            var effects = level.NormalEffects.Concat(level.CriticalEffects).ToList();
            var outcomes = effects.SelectMany(effect => effect.ExpectedOutcomes).Select(outcome => outcome.Kind).Distinct().ToList();

            if (outcomes.Contains(OutcomeContractKind.EffectiveBuff)
                || effects.Any(effect => effect.StateTransitions.Count > 0))
            {
                AddRequirement(entry, "RedundantEffect", "already-active mechanical buff/state must be redundant", false);
            }

            if (outcomes.Contains(OutcomeContractKind.SummonCreated))
            {
                AddRequirement(entry, "SummonSlotAvailable", "summon creation needs available summon capacity", true);
                AddRequirement(entry, "SummonSlotFull", "summon creation must reject full summon capacity", false);
                AddRequirement(entry, "Ownership", "created summon ownership must match contract", false);
            }

            if (effects.Any(effect => !string.IsNullOrWhiteSpace(effect.ExpectedOwnership)))
                AddRequirement(entry, "Ownership", "target ownership must match contract", false);

            if (outcomes.Contains(OutcomeContractKind.SetupCreated))
                AddRequirement(entry, "NoEffectSetup", "setup spells must prove empty/no-payoff cases are not useful", false);

            if (outcomes.Contains(OutcomeContractKind.Damage))
                AddRequirement(entry, "FriendlyFire", "zone damage must check friendly-fire deltas where applicable", false);
        }

        private static void AddRequirement(AdventurerSpellProbePlanEntry entry, string kind, string reason, bool isPositive)
        {
            if (entry.RequiredProbes.Any(requirement => requirement.Kind == kind && requirement.IsPositive == isPositive))
                return;

            entry.RequiredProbes.Add(new AdventurerSpellProbeRequirement
            {
                Kind = kind,
                Reason = reason,
                IsPositive = isPositive
            });
        }
    }
}
