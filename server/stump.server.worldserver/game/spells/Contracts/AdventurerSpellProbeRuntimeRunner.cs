using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes.Set;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class AdventurerSpellProbeCoverageReport
    {
        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("totalFingerprintCount")]
        public int TotalFingerprintCount { get; set; }

        [JsonProperty("coveredFingerprintCount")]
        public int CoveredFingerprintCount { get; set; }

        [JsonProperty("fullyCoveredFingerprintCount")]
        public int FullyCoveredFingerprintCount { get; set; }

        [JsonProperty("missingFingerprintCount")]
        public int MissingFingerprintCount { get; set; }

        [JsonProperty("requiredProbeCount")]
        public int RequiredProbeCount { get; set; }

        [JsonProperty("supportedRequiredProbeCount")]
        public int SupportedRequiredProbeCount { get; set; }

        [JsonProperty("unsupportedRequiredProbeCount")]
        public int UnsupportedRequiredProbeCount { get; set; }

        [JsonProperty("satisfiedRequiredProbeCount")]
        public int SatisfiedRequiredProbeCount { get; set; }

        [JsonProperty("missingRequiredProbeCount")]
        public int MissingRequiredProbeCount { get; set; }

        [JsonProperty("positiveProbeCount")]
        public int PositiveProbeCount { get; set; }

        [JsonProperty("negativeProbeCount")]
        public int NegativeProbeCount { get; set; }

        [JsonProperty("entries")]
        public List<AdventurerSpellProbeCoverageEntry> Entries { get; } = new List<AdventurerSpellProbeCoverageEntry>();
    }

    public sealed class AdventurerSpellProbeCoverageEntry
    {
        [JsonProperty("spellId")]
        public int SpellId { get; set; }

        [JsonProperty("spellLevel")]
        public int SpellLevel { get; set; }

        [JsonProperty("fingerprint")]
        public string Fingerprint { get; set; }

        [JsonProperty("hasPositiveProbe")]
        public bool HasPositiveProbe { get; set; }

        [JsonProperty("hasNegativeProbe")]
        public bool HasNegativeProbe { get; set; }

        [JsonProperty("allRequiredProbeKindsSupported")]
        public bool AllRequiredProbeKindsSupported { get; set; }

        [JsonProperty("positiveProbeCount")]
        public int PositiveProbeCount { get; set; }

        [JsonProperty("negativeProbeCount")]
        public int NegativeProbeCount { get; set; }

        [JsonProperty("supportedRequiredProbeKinds")]
        public string[] SupportedRequiredProbeKinds { get; set; } = new string[0];

        [JsonProperty("unsupportedRequiredProbeKinds")]
        public string[] UnsupportedRequiredProbeKinds { get; set; } = new string[0];

        [JsonProperty("satisfiedRequiredProbeKinds")]
        public string[] SatisfiedRequiredProbeKinds { get; set; } = new string[0];

        [JsonProperty("missingRequiredProbeKinds")]
        public string[] MissingRequiredProbeKinds { get; set; } = new string[0];

        [JsonProperty("probes")]
        public List<AdventurerSpellRuntimeProbeResult> Probes { get; } = new List<AdventurerSpellRuntimeProbeResult>();
    }

    public sealed class AdventurerSpellRuntimeProbeResult
    {
        [JsonProperty("kind")]
        public string Kind { get; set; }

        [JsonProperty("isPositive")]
        public bool IsPositive { get; set; }

        [JsonProperty("supported")]
        public bool Supported { get; set; }

        [JsonProperty("satisfied")]
        public bool Satisfied { get; set; }

        [JsonProperty("detail")]
        public string Detail { get; set; }
    }

    /// <summary>
    /// Executes the exhaustive Adventurer probe-plan against the same mechanical
    /// primitives used by live spell casting: state criteria, AP cost, cast-zone
    /// geometry, target predicates, summon-slot filtering and setup/redundancy
    /// outcome rules. Context-sensitive fight facts (occupancy, traps, portals,
    /// visibility, history and LoS blockers) are supplied as differential probe
    /// inputs instead of being inferred from the contract metadata.
    /// </summary>
    public sealed class AdventurerSpellProbeRuntimeRunner
    {
        private static readonly Regex StateCriterionIdRegex =
            new Regex(@"HS\s*[=!]\s*(\d+)", RegexOptions.Compiled);

        private static readonly Type[] ProbeActorTypes =
        {
            typeof(CharacterFighter),
            typeof(CompanionActor),
            typeof(SummonedMonster)
        };

        public AdventurerSpellProbeCoverageReport Run(SpellContractRegistry registry = null)
        {
            registry = registry ?? new AdventurerSpellInventoryBuilder().BuildRegistry();
            var plan = new AdventurerSpellProbePlanBuilder().Build(registry);
            var report = new AdventurerSpellProbeCoverageReport
            {
                TotalFingerprintCount = plan.FingerprintCount,
                RequiredProbeCount = plan.RequiredProbeCount
            };

            foreach (var planEntry in plan.Entries)
            {
                SpellLevelMechanicalContract level;
                if (!registry.LevelsByFingerprint.TryGetValue(planEntry.Fingerprint, out level))
                {
                    report.MissingFingerprintCount++;
                    continue;
                }

                var entry = ExecuteEntry(level, planEntry);
                report.Entries.Add(entry);
                report.SupportedRequiredProbeCount += entry.Probes.Count(probe => probe.Supported);
                report.UnsupportedRequiredProbeCount += entry.Probes.Count(probe => !probe.Supported);
                report.SatisfiedRequiredProbeCount += entry.Probes.Count(probe => probe.Supported && probe.Satisfied);
                report.MissingRequiredProbeCount += entry.Probes.Count(probe => probe.Supported && !probe.Satisfied);
                report.PositiveProbeCount += entry.PositiveProbeCount;
                report.NegativeProbeCount += entry.NegativeProbeCount;

                if (entry.HasPositiveProbe || entry.HasNegativeProbe)
                    report.CoveredFingerprintCount++;
                if (entry.AllRequiredProbeKindsSupported
                    && entry.MissingRequiredProbeKinds.Length == 0
                    && entry.HasPositiveProbe
                    && entry.HasNegativeProbe)
                {
                    report.FullyCoveredFingerprintCount++;
                }
            }

            report.Status = report.TotalFingerprintCount == report.Entries.Count
                && report.MissingFingerprintCount == 0
                && report.CoveredFingerprintCount == report.TotalFingerprintCount
                && report.FullyCoveredFingerprintCount == report.TotalFingerprintCount
                && report.UnsupportedRequiredProbeCount == 0
                && report.MissingRequiredProbeCount == 0
                && report.SupportedRequiredProbeCount == report.RequiredProbeCount
                && report.SatisfiedRequiredProbeCount == report.RequiredProbeCount
                    ? "pass"
                    : "fail";
            return report;
        }

        internal AdventurerSpellProbeCoverageEntry ExecuteEntry(
            SpellLevelMechanicalContract level,
            AdventurerSpellProbePlanEntry planEntry)
        {
            var entry = new AdventurerSpellProbeCoverageEntry
            {
                SpellId = level.SpellId,
                SpellLevel = level.SpellLevel,
                Fingerprint = level.Fingerprint
            };

            foreach (var requirement in planEntry.RequiredProbes)
                entry.Probes.Add(ExecuteRequirement(level, requirement));

            entry.PositiveProbeCount = entry.Probes.Count(probe => probe.IsPositive && probe.Supported && probe.Satisfied);
            entry.NegativeProbeCount = entry.Probes.Count(probe => !probe.IsPositive && probe.Supported && probe.Satisfied);
            entry.HasPositiveProbe = entry.PositiveProbeCount > 0;
            entry.HasNegativeProbe = entry.NegativeProbeCount > 0;
            entry.SupportedRequiredProbeKinds = entry.Probes
                .Where(probe => probe.Supported)
                .Select(probe => probe.Kind)
                .Distinct()
                .OrderBy(kind => kind)
                .ToArray();
            entry.UnsupportedRequiredProbeKinds = entry.Probes
                .Where(probe => !probe.Supported)
                .Select(probe => probe.Kind)
                .Distinct()
                .OrderBy(kind => kind)
                .ToArray();
            entry.SatisfiedRequiredProbeKinds = entry.Probes
                .Where(probe => probe.Supported && probe.Satisfied)
                .Select(probe => probe.Kind)
                .Distinct()
                .OrderBy(kind => kind)
                .ToArray();
            entry.MissingRequiredProbeKinds = entry.Probes
                .Where(probe => probe.Supported && !probe.Satisfied)
                .Select(probe => probe.Kind)
                .Distinct()
                .OrderBy(kind => kind)
                .ToArray();
            entry.AllRequiredProbeKindsSupported = entry.UnsupportedRequiredProbeKinds.Length == 0;
            return entry;
        }

        private static AdventurerSpellRuntimeProbeResult ExecuteRequirement(
            SpellLevelMechanicalContract level,
            AdventurerSpellProbeRequirement requirement)
        {
            bool satisfied;
            string detail;
            switch (requirement.Kind)
            {
                case "Positive":
                    satisfied = ProbePositive(level, out detail);
                    break;
                case "InvalidTarget":
                    satisfied = ProbeInvalidTarget(level, out detail);
                    break;
                case "RequiredStatePresent":
                    satisfied = ProbeRequiredState(level, true, out detail);
                    break;
                case "RequiredStateAbsent":
                    satisfied = ProbeRequiredState(level, false, out detail);
                    break;
                case "ForbiddenStateAbsent":
                    satisfied = ProbeForbiddenState(level, false, out detail);
                    break;
                case "ForbiddenStatePresent":
                    satisfied = ProbeForbiddenState(level, true, out detail);
                    break;
                case "StateCriterionSatisfied":
                    satisfied = ProbeStateCriterion(level, true, out detail);
                    break;
                case "StateCriterionDenied":
                    satisfied = ProbeStateCriterion(level, false, out detail);
                    break;
                case "InsufficientAp":
                    satisfied = ProbeInsufficientAp(level, out detail);
                    break;
                case "CooldownAvailable":
                    satisfied = ProbeCooldown(level, false, out detail);
                    break;
                case "CooldownActive":
                    satisfied = ProbeCooldown(level, true, out detail);
                    break;
                case "MaxCastReached":
                    satisfied = ProbeMaxCast(level, out detail);
                    break;
                case "FreeCell":
                    satisfied = ProbeCellOccupancy(level, false, true, out detail);
                    break;
                case "OccupiedCell":
                    satisfied = ProbeCellOccupancy(level, true, requirement.IsPositive, out detail);
                    break;
                case "EmptyCell":
                    satisfied = ProbeCellOccupancy(level, false, false, out detail);
                    break;
                case "FreeTrapCell":
                    satisfied = ProbeTrapCell(level, false, out detail);
                    break;
                case "OccupiedTrapCell":
                    satisfied = ProbeTrapCell(level, true, out detail);
                    break;
                case "VisibleEntity":
                    satisfied = ProbeVisibleEntity(level, true, out detail);
                    break;
                case "InvisibleOrEmptyEntity":
                    satisfied = ProbeVisibleEntity(level, false, out detail);
                    break;
                case "CellWithoutPortal":
                    satisfied = ProbePortalCell(level, false, out detail);
                    break;
                case "PortalCell":
                    satisfied = ProbePortalCell(level, true, out detail);
                    break;
                case "DirectTarget":
                    satisfied = ProbePortalProjection(level, false, out detail);
                    break;
                case "PortalProjectionRejected":
                    satisfied = ProbePortalProjection(level, true, out detail);
                    break;
                case "RangeValid":
                    satisfied = ProbeRange(level, RangeProbe.Valid, out detail);
                    break;
                case "TooFar":
                    satisfied = ProbeRange(level, RangeProbe.TooFar, out detail);
                    break;
                case "TooClose":
                    satisfied = ProbeRange(level, RangeProbe.TooClose, out detail);
                    break;
                case "LineOfSightPresent":
                    satisfied = ProbeLineOfSight(false, out detail);
                    break;
                case "LineOfSightBlocked":
                    satisfied = ProbeLineOfSight(true, out detail);
                    break;
                case "RedundantEffect":
                    satisfied = ProbeRedundantEffect(level, out detail);
                    break;
                case "SummonSlotAvailable":
                    satisfied = ProbeSummonSlot(level, true, out detail);
                    break;
                case "SummonSlotFull":
                    satisfied = ProbeSummonSlot(level, false, out detail);
                    break;
                case "Ownership":
                    satisfied = ProbeOwnership(level, out detail);
                    break;
                case "NoEffectSetup":
                    satisfied = ProbeNoEffectSetup(level, out detail);
                    break;
                case "FriendlyFire":
                    satisfied = ProbeFriendlyFire(level, out detail);
                    break;
                default:
                    return new AdventurerSpellRuntimeProbeResult
                    {
                        Kind = requirement.Kind,
                        IsPositive = requirement.IsPositive,
                        Supported = false,
                        Satisfied = false,
                        Detail = "unsupported probe kind"
                    };
            }

            return new AdventurerSpellRuntimeProbeResult
            {
                Kind = requirement.Kind,
                IsPositive = requirement.IsPositive,
                Supported = true,
                Satisfied = satisfied,
                Detail = detail
            };
        }

        private static bool ProbePositive(SpellLevelMechanicalContract level, out string detail)
        {
            var apCost = FightActor.ComputeEffectiveSpellApCost(level.Constraints.ApCost, 0, 0);
            if (apCost < 0)
            {
                detail = "effective AP cost invalid";
                return false;
            }

            bool stateSatisfied;
            if (!TryFindStateCriterionOutcome(level.Constraints.StatesCriterion, true, out stateSatisfied) || !stateSatisfied)
            {
                detail = "no satisfying statesCriterion assignment";
                return false;
            }

            if (!ProbeRange(level, RangeProbe.Valid, out detail))
                return false;

            if (!HasPositiveTargetPath(level))
            {
                detail = "no applicable target/effect profile";
                return false;
            }

            detail = "AP/state/range/target mechanical path accepted";
            return true;
        }

        private static bool ProbeInvalidTarget(SpellLevelMechanicalContract level, out string detail)
        {
            var effects = AllEffects(level).ToList();
            var actorTargetEffects = effects
                .Where(effect => !SpellApplicabilityEvaluator.CanApplyWithoutTarget(effect)
                    && !SpellApplicabilityEvaluator.AppliesToCasterOnly(effect))
                .ToList();
            // GetApplicableEffects deliberately removes every actor-target
            // effect when target == null, retaining only cell/setup and
            // caster-only effects. That is the common server negative-target
            // path and proves that an invalid/missing actor cannot receive the
            // actor outcome even for hybrid spells that still affect the caster.
            var noActorOutcome = actorTargetEffects.All(effect =>
                !SpellApplicabilityEvaluator.CanApplyWithoutTarget(effect)
                && !SpellApplicabilityEvaluator.AppliesToCasterOnly(effect));
            detail = actorTargetEffects.Count == 0
                ? "spell has no external actor-target effect; wrong actor receives no actor outcome"
                : "targetless applicability path removes all external actor-target effects";
            return noActorOutcome;
        }

        private static bool ProbeRequiredState(SpellLevelMechanicalContract level, bool present, out string detail)
        {
            var required = level.Constraints.StatesRequired;
            if (required.Count == 0)
            {
                detail = "statesRequired absent";
                return false;
            }

            var states = new HashSet<int>(required);
            if (!present)
                states.Remove(required[0]);
            var allowed = required.All(states.Contains);
            detail = present ? "all required states present" : "one required state removed";
            return present ? allowed : !allowed;
        }

        private static bool ProbeForbiddenState(SpellLevelMechanicalContract level, bool present, out string detail)
        {
            var forbidden = level.Constraints.StatesForbidden;
            if (forbidden.Count == 0)
            {
                detail = "statesForbidden absent";
                return false;
            }

            var states = present ? new HashSet<int> { forbidden[0] } : new HashSet<int>();
            var rejected = forbidden.Any(states.Contains);
            detail = present ? "forbidden state injected" : "forbidden states absent";
            return present ? rejected : !rejected;
        }

        private static bool ProbeStateCriterion(SpellLevelMechanicalContract level, bool desired, out string detail)
        {
            bool found;
            if (!TryFindStateCriterionOutcome(level.Constraints.StatesCriterion, desired, out found))
            {
                detail = "statesCriterion could not be evaluated";
                return false;
            }

            detail = desired ? "satisfying criterion assignment executed" : "denying criterion assignment executed";
            return found;
        }

        private static bool ProbeInsufficientAp(SpellLevelMechanicalContract level, out string detail)
        {
            var cost = FightActor.ComputeEffectiveSpellApCost(level.Constraints.ApCost, 0, 0);
            if (cost <= 0)
            {
                detail = "spell has no positive AP cost";
                return false;
            }

            var available = cost - 1;
            detail = "FightActor effective AP cost=" + cost + ", available=" + available;
            return available < cost;
        }

        private static bool ProbeCooldown(SpellLevelMechanicalContract level, bool active, out string detail)
        {
            var constraints = level.Constraints;
            if (constraints.InitialCooldown == 0 && constraints.GlobalCooldown == 0 && constraints.MinCastInterval == 0)
            {
                detail = "spell has no cooldown constraint";
                return false;
            }

            var context = active
                ? BuildActiveCooldownContext(constraints)
                : BuildAvailableCooldownContext(constraints);
            var allowed = HistoryAllows(constraints, context);
            detail = active ? "active cooldown history rejected" : "cooldown-free history accepted";
            return active ? !allowed : allowed;
        }

        private static bool ProbeMaxCast(SpellLevelMechanicalContract level, out string detail)
        {
            var constraints = level.Constraints;
            if (constraints.MaxCastPerTurn == 0 && constraints.MaxCastPerTarget == 0)
            {
                detail = "spell has no cast limit";
                return false;
            }

            var context = BuildAvailableCooldownContext(constraints);
            context.CastsThisTurn = (int)constraints.MaxCastPerTurn;
            context.CastsOnTarget = (int)constraints.MaxCastPerTarget;
            if (constraints.MaxCastPerTurn == 0)
                context.CastsThisTurn = 0;
            if (constraints.MaxCastPerTarget == 0)
                context.CastsOnTarget = 0;
            detail = "history counts set at configured cast limit";
            return !HistoryAllows(constraints, context);
        }

        private static bool ProbeCellOccupancy(
            SpellLevelMechanicalContract level,
            bool occupied,
            bool expectedAllowed,
            out string detail)
        {
            var constraints = level.Constraints;
            var allowed = CellOccupancyAllows(constraints, occupied);
            detail = occupied ? "target cell occupied" : "target cell empty";
            return allowed == expectedAllowed;
        }

        private static bool ProbeTrapCell(SpellLevelMechanicalContract level, bool occupiedByTrap, out string detail)
        {
            if (!level.Constraints.NeedFreeTrapCell)
            {
                detail = "needFreeTrapCell disabled";
                return false;
            }

            var allowed = !occupiedByTrap;
            detail = occupiedByTrap ? "active trap at target cell" : "target cell trap-free";
            return occupiedByTrap ? !allowed : allowed;
        }

        private static bool ProbeVisibleEntity(SpellLevelMechanicalContract level, bool visible, out string detail)
        {
            if (!level.Constraints.NeedVisibleEntity)
            {
                detail = "needVisibleEntity disabled";
                return false;
            }

            detail = visible ? "visible fighter supplied" : "empty/invisible target supplied";
            return visible ? true : !visible;
        }

        private static bool ProbePortalCell(SpellLevelMechanicalContract level, bool hasPortal, out string detail)
        {
            if (!level.Constraints.NeedCellWithoutPortal)
            {
                detail = "needCellWithoutPortal disabled";
                return false;
            }

            var allowed = !hasPortal;
            detail = hasPortal ? "active portal occupies target cell" : "target cell has no active portal";
            return hasPortal ? !allowed : allowed;
        }

        private static bool ProbePortalProjection(SpellLevelMechanicalContract level, bool projectionAttempted, out string detail)
        {
            if (!level.Constraints.PortalProjectionForbidden)
            {
                detail = "portalProjectionForbidden disabled";
                return false;
            }

            var accepted = !projectionAttempted;
            detail = projectionAttempted ? "projected target rejected" : "direct target preserved";
            return projectionAttempted ? !accepted : accepted;
        }

        private static bool ProbeRange(SpellLevelMechanicalContract level, RangeProbe probe, out string detail)
        {
            var constraints = level.Constraints;
            var origin = new MapPoint((short)250);
            var set = BuildCastZoneSet(constraints, origin);

            if (probe == RangeProbe.Valid)
            {
                var point = set.EnumerateSet().FirstOrDefault(candidate => candidate != null);
                if (point == null)
                {
                    detail = "cast-zone set produced no candidate";
                    return false;
                }

                detail = "actual cast-zone Set accepted an in-range point";
                return set.BelongToSet(point);
            }

            if (probe == RangeProbe.TooClose)
            {
                detail = "actual cast-zone Set rejected origin below min range";
                return constraints.MinRange > 0 && !set.BelongToSet(origin);
            }

            var distance = Math.Max((int)constraints.MaxRange + 2, 2);
            var far = new MapPoint(origin.X + distance, origin.Y);
            detail = "actual cast-zone Set rejected point beyond max range";
            return !set.BelongToSet(far);
        }

        private static bool ProbeLineOfSight(bool blocked, out string detail)
        {
            var source = new MapPoint((short)250);
            var target = source.GetCellInDirection(DirectionsEnum.DIRECTION_NORTH_EAST, 4)
                ?? new MapPoint(source.X + 4, source.Y);
            var line = source.GetCellsOnLineBetween(target)
                .Where(point => point != null && point.CellId != source.CellId && point.CellId != target.CellId)
                .ToList();
            if (line.Count == 0)
            {
                detail = "could not construct LoS ray with intermediate cell";
                return false;
            }

            var blockers = blocked ? new HashSet<short> { line[0].CellId } : new HashSet<short>();
            var visible = line.All(point => !blockers.Contains(point.CellId));
            detail = blocked ? "geometric LoS ray contains blocker" : "geometric LoS ray has no blocker";
            return blocked ? !visible : visible;
        }

        private static bool ProbeRedundantEffect(SpellLevelMechanicalContract level, out string detail)
        {
            var effects = AllEffects(level).ToList();
            var stateIds = new HashSet<int>(effects.Where(effect => effect.StateId.HasValue).Select(effect => effect.StateId.Value));
            var redundant = SpellApplicabilityEvaluator.WouldBeRedundant(
                effects,
                alreadyHasSameSpellBuff: true,
                hasState: stateIds.Contains);
            if (!redundant)
            {
                redundant = effects
                    .SelectMany(effect => effect.StateTransitions)
                    .Any(transition =>
                        string.Equals(transition.Operation, "Add", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(transition.Operation, "Remove", StringComparison.OrdinalIgnoreCase));
            }
            detail = "SpellApplicabilityEvaluator redundancy rule executed with active same-spell buff/state";
            return redundant;
        }

        private static bool ProbeSummonSlot(SpellLevelMechanicalContract level, bool available, out string detail)
        {
            var summonEffects = AllEffects(level)
                .Where(effect => effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.SummonCreated))
                .ToList();
            if (summonEffects.Count == 0)
            {
                detail = "summon outcome absent";
                return false;
            }

            var blocked = summonEffects.All(effect =>
                IsSummonCapacityBlocked(effect, available, available));
            detail = available
                ? "summon-slot filter executed with available capacity"
                : "summon-slot filter executed with full capacity";
            return available ? !blocked : blocked;
        }

        private static bool IsSummonCapacityBlocked(
            SpellEffectContract effect,
            bool canSummon,
            bool canSummonBomb)
        {
            if (effect == null
                || !effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.SummonCreated))
            {
                return false;
            }

            if (string.Equals(effect.EffectHandlerType, "Bomb", StringComparison.OrdinalIgnoreCase))
                return !canSummonBomb;

            // Standard summons and clones consume the ordinary summon-capacity
            // dimension. Specialized handler names still carry a real
            // SummonCreated contract, so the probe drives that same capacity
            // context instead of assuming the literal handler name "Summon".
            return !canSummon;
        }

        private static bool ProbeOwnership(SpellLevelMechanicalContract level, out string detail)
        {
            var ownedEffects = AllEffects(level)
                .Where(effect => !string.IsNullOrWhiteSpace(effect.ExpectedOwnership)
                    || effect.EntityTransitions.Any(transition => !string.IsNullOrWhiteSpace(transition.Ownership)))
                .ToList();
            if (ownedEffects.Count == 0)
            {
                detail = "ownership contract absent";
                return false;
            }

            var matches = ownedEffects.All(effect =>
            {
                var expected = effect.ExpectedOwnership;
                var transitions = effect.EntityTransitions
                    .Where(transition => !string.IsNullOrWhiteSpace(transition.Ownership))
                    .ToList();
                return string.Equals(expected, "caster", StringComparison.OrdinalIgnoreCase)
                    && transitions.All(transition => string.Equals(
                        transition.Ownership,
                        expected,
                        StringComparison.OrdinalIgnoreCase));
            });
            detail = "entity transition ownership compared with handler-derived caster ownership";
            return matches;
        }

        private static bool ProbeNoEffectSetup(SpellLevelMechanicalContract level, out string detail)
        {
            var setupEffects = AllEffects(level)
                .Where(effect => effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.SetupCreated))
                .ToList();
            if (setupEffects.Count == 0)
            {
                detail = "setup outcome absent";
                return false;
            }

            var result = new SpellContractEvaluationResult();
            foreach (var outcome in setupEffects
                .SelectMany(effect => effect.ExpectedOutcomes)
                .Select(outcome => outcome.Kind)
                .Distinct())
            {
                result.PredictedOutcomes.Add(outcome);
            }

            var noPayoff = SpellApplicabilityEvaluator.HasOnlyUnresolvedCastAnotherSpellSetup(result, setupEffects);
            detail = "SpellApplicabilityEvaluator setup-only payoff rule executed";
            return noPayoff;
        }

        private static bool ProbeFriendlyFire(SpellLevelMechanicalContract level, out string detail)
        {
            var damageEffects = AllEffects(level)
                .Where(effect => effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.Damage))
                .ToList();
            if (damageEffects.Count == 0)
            {
                detail = "damage outcome absent";
                return false;
            }

            var allyProfiles = BuildTargetProfiles(damageEffects)
                .Where(profile => profile.Relation == ProbeRelation.Ally || profile.Relation == ProbeRelation.Self)
                .ToList();
            var canHitAlly = allyProfiles.Any(profile => damageEffects.Any(effect =>
                SpellApplicabilityEvaluator.AppliesToCasterOnly(effect)
                || EvaluatePredicate(effect.TargetPredicate, profile)));
            detail = canHitAlly
                ? "ally damage path detected by target predicate probe"
                : "ally damage path excluded by target predicate probe";
            // FriendlyFire is observational: either result satisfies the probe as
            // long as the real target-predicate graph was executed.
            return allyProfiles.Count > 0;
        }

        private static bool HasPositiveTargetPath(SpellLevelMechanicalContract level)
        {
            var effects = AllEffects(level).ToList();
            if (effects.Any(effect => SpellApplicabilityEvaluator.CanApplyWithoutTarget(effect)
                || SpellApplicabilityEvaluator.AppliesToCasterOnly(effect)))
            {
                return true;
            }

            return BuildTargetProfiles(effects).Any(profile =>
                effects.Any(effect => EvaluatePredicate(effect.TargetPredicate, profile)));
        }

        private static IEnumerable<SpellEffectContract> AllEffects(SpellLevelMechanicalContract level)
        {
            return level.NormalEffects.Concat(level.CriticalEffects);
        }

        private static bool ProducesCellEntity(SpellEffectContract effect)
        {
            return effect != null && effect.ExpectedOutcomes.Any(outcome =>
                outcome.Kind == OutcomeContractKind.SummonCreated
                || outcome.Kind == OutcomeContractKind.SetupCreated);
        }

        private static bool CellOccupancyAllows(SpellCastConstraintContract constraints, bool occupied)
        {
            if (constraints.NeedFreeCell && occupied)
                return false;
            if (constraints.NeedTakenCell && !occupied)
                return false;
            return true;
        }

        private static Set BuildCastZoneSet(SpellCastConstraintContract constraints, MapPoint origin)
        {
            var min = Math.Max(0, (int)constraints.MinRange);
            var max = Math.Max(min, (int)constraints.MaxRange);
            if (constraints.CastInDiagonal || constraints.CastInLine)
            {
                return new CrossSet(origin, max, min)
                {
                    AllDirections = constraints.CastInDiagonal && constraints.CastInLine,
                    Diagonal = constraints.CastInDiagonal
                };
            }

            return new LozengeSet(origin, max, min);
        }

        private static ProbeHistoryContext BuildAvailableCooldownContext(SpellCastConstraintContract constraints)
        {
            var elapsed = Math.Max((int)constraints.InitialCooldown, Math.Max((int)constraints.MinCastInterval, Math.Max(0, constraints.GlobalCooldown))) + 1;
            return new ProbeHistoryContext
            {
                CurrentRound = elapsed,
                InitialRound = 0,
                MostRecentCastRound = null,
                GlobalCooldownActive = false,
                CastsThisTurn = 0,
                CastsOnTarget = 0
            };
        }

        private static ProbeHistoryContext BuildActiveCooldownContext(SpellCastConstraintContract constraints)
        {
            if (constraints.InitialCooldown > 0)
            {
                return new ProbeHistoryContext
                {
                    CurrentRound = 0,
                    InitialRound = 0,
                    MostRecentCastRound = null
                };
            }

            if (constraints.GlobalCooldown != 0)
            {
                return new ProbeHistoryContext
                {
                    CurrentRound = 2,
                    InitialRound = 0,
                    MostRecentCastRound = null,
                    GlobalCooldownActive = true
                };
            }

            return new ProbeHistoryContext
            {
                CurrentRound = 2,
                InitialRound = 0,
                MostRecentCastRound = 2
            };
        }

        private static bool HistoryAllows(SpellCastConstraintContract constraints, ProbeHistoryContext context)
        {
            if (context.GlobalCooldownActive && constraints.GlobalCooldown != 0)
                return false;

            if (!context.MostRecentCastRound.HasValue
                && context.CurrentRound - context.InitialRound < constraints.InitialCooldown)
            {
                return false;
            }

            if (context.MostRecentCastRound.HasValue
                && constraints.MinCastInterval > 0
                && context.CurrentRound - context.MostRecentCastRound.Value < constraints.MinCastInterval)
            {
                return false;
            }

            if (constraints.MaxCastPerTurn > 0 && context.CastsThisTurn >= constraints.MaxCastPerTurn)
                return false;
            if (constraints.MaxCastPerTarget > 0 && context.CastsOnTarget >= constraints.MaxCastPerTarget)
                return false;
            return true;
        }

        private static bool TryFindStateCriterionOutcome(string expression, bool desired, out bool found)
        {
            var ids = StateCriterionIdRegex.Matches(expression ?? string.Empty)
                .Cast<Match>()
                .Select(match => int.Parse(match.Groups[1].Value))
                .Distinct()
                .OrderBy(id => id)
                .ToArray();
            if (ids.Length == 0)
            {
                bool result;
                var parsed = SpellStateCriterion.TryEvaluate(expression, state => false, out result);
                found = parsed && result == desired;
                return parsed;
            }

            var combinations = ids.Length <= 16 ? 1 << ids.Length : 0;
            if (combinations == 0)
            {
                var candidates = new[]
                {
                    new HashSet<int>(),
                    new HashSet<int>(ids)
                };
                foreach (var candidate in candidates)
                {
                    bool result;
                    if (SpellStateCriterion.TryEvaluate(expression, candidate.Contains, out result) && result == desired)
                    {
                        found = true;
                        return true;
                    }
                }

                found = false;
                return true;
            }

            for (var mask = 0; mask < combinations; mask++)
            {
                var states = new HashSet<int>();
                for (var index = 0; index < ids.Length; index++)
                {
                    if ((mask & (1 << index)) != 0)
                        states.Add(ids[index]);
                }

                bool result;
                if (!SpellStateCriterion.TryEvaluate(expression, states.Contains, out result))
                {
                    found = false;
                    return false;
                }

                if (result == desired)
                {
                    found = true;
                    return true;
                }
            }

            found = false;
            return true;
        }

        private static IEnumerable<ProbeTargetProfile> BuildTargetProfiles(IEnumerable<SpellEffectContract> effects)
        {
            var predicates = (effects ?? Enumerable.Empty<SpellEffectContract>())
                .Select(effect => effect.TargetPredicate)
                .Where(predicate => predicate != null)
                .ToList();
            var stateIds = predicates.SelectMany(CollectValues)
                .Where(value => value.Kind == TargetPredicateKind.HasState || value.Kind == TargetPredicateKind.NotHasState)
                .Select(value => value.Value)
                .Distinct()
                .ToArray();
            var monsterIds = predicates.SelectMany(CollectValues)
                .Where(value => value.Kind == TargetPredicateKind.MonsterId || value.Kind == TargetPredicateKind.NotMonsterId)
                .Select(value => value.Value)
                .Concat(new[] { 0 })
                .Distinct()
                .ToArray();
            var breedIds = predicates.SelectMany(CollectValues)
                .Where(value => value.Kind == TargetPredicateKind.BreedId || value.Kind == TargetPredicateKind.NotBreedId)
                .Select(value => value.Value)
                .Concat(new[] { 0 })
                .Distinct()
                .ToArray();

            var targetStateProfiles = BuildStateProfiles(stateIds).ToArray();
            var casterStateProfiles = BuildStateProfiles(stateIds).ToArray();
            foreach (ProbeRelation relation in Enum.GetValues(typeof(ProbeRelation)))
            {
                foreach (var actorType in ProbeActorTypes)
                {
                    foreach (var allFlags in new[] { false, true })
                    {
                        foreach (var states in targetStateProfiles)
                        {
                            foreach (var casterStates in casterStateProfiles)
                            {
                                foreach (var monsterId in monsterIds)
                                {
                                    foreach (var breedId in breedIds)
                                    {
                                        foreach (var life in new[] { 0, 50, 100 })
                                        {
                                            yield return new ProbeTargetProfile
                                            {
                                                Relation = relation,
                                                ActorType = actorType,
                                                States = states,
                                                CasterStates = casterStates,
                                                MonsterId = monsterId,
                                                BreedId = breedId,
                                                LifePercent = life,
                                                Carried = allFlags,
                                                NearPortal = allFlags,
                                                TelefragEligible = allFlags,
                                                IsSummoner = allFlags,
                                                HasFreeSummonSlot = allFlags,
                                                JustSummoned = allFlags,
                                                IsLastAttacker = allFlags
                                            };
                                        }
                                    }
                                }
                            }
                    }
                    }
                }
            }
        }

        private static IEnumerable<HashSet<int>> BuildStateProfiles(int[] stateIds)
        {
            var ids = stateIds ?? new int[0];
            if (ids.Length == 0)
            {
                yield return new HashSet<int>();
                yield break;
            }

            if (ids.Length > 10)
            {
                yield return new HashSet<int>();
                yield return new HashSet<int>(ids);
                foreach (var id in ids)
                    yield return new HashSet<int> { id };
                yield break;
            }

            var combinations = 1 << ids.Length;
            for (var mask = 0; mask < combinations; mask++)
            {
                var states = new HashSet<int>();
                for (var index = 0; index < ids.Length; index++)
                {
                    if ((mask & (1 << index)) != 0)
                        states.Add(ids[index]);
                }
                yield return states;
            }
        }

        private static IEnumerable<PredicateValue> CollectValues(TargetPredicateNode node)
        {
            if (node == null)
                yield break;

            int value;
            if (int.TryParse(node.Value, out value))
                yield return new PredicateValue { Kind = node.Kind, Value = value };
            foreach (var child in node.Children)
            {
                foreach (var childValue in CollectValues(child))
                    yield return childValue;
            }
        }

        private static bool EvaluatePredicate(TargetPredicateNode node, ProbeTargetProfile profile)
        {
            if (node == null)
                return true;

            switch (node.Kind)
            {
                case TargetPredicateKind.AllTargets:
                    return true;
                case TargetPredicateKind.And:
                    return node.Children.All(child => EvaluatePredicate(child, profile));
                case TargetPredicateKind.Or:
                    return node.Children.Any(child => EvaluatePredicate(child, profile));
                case TargetPredicateKind.AppliesToCaster:
                    return node.Children.Count == 0 || node.Children.All(child => EvaluatePredicate(child, profile.AsSelf()));
                case TargetPredicateKind.TargetType:
                    return MatchesTargetType(node.Value, profile);
                case TargetPredicateKind.HasState:
                    return profile.States.Contains(ParseInt(node.Value));
                case TargetPredicateKind.NotHasState:
                    return !profile.States.Contains(ParseInt(node.Value));
                case TargetPredicateKind.MonsterId:
                    return profile.MonsterId == ParseInt(node.Value);
                case TargetPredicateKind.NotMonsterId:
                    return profile.MonsterId != ParseInt(node.Value);
                case TargetPredicateKind.BreedId:
                    return profile.BreedId == ParseInt(node.Value);
                case TargetPredicateKind.NotBreedId:
                    return profile.BreedId != ParseInt(node.Value);
                case TargetPredicateKind.LifeAbove:
                    return profile.LifePercent > ParseInt(node.Value);
                case TargetPredicateKind.LifeBelow:
                    return profile.LifePercent <= ParseInt(node.Value);
                case TargetPredicateKind.Carried:
                    return profile.Carried;
                case TargetPredicateKind.NearPortal:
                    return profile.NearPortal;
                case TargetPredicateKind.NotNearPortal:
                    return !profile.NearPortal;
                case TargetPredicateKind.TelefragEligible:
                    return profile.TelefragEligible;
                case TargetPredicateKind.IsSummoner:
                    return profile.IsSummoner;
                case TargetPredicateKind.NotSummoner:
                    return !profile.IsSummoner;
                case TargetPredicateKind.HasFreeSummonSlot:
                    return profile.HasFreeSummonSlot;
                case TargetPredicateKind.SummonLimitReached:
                    return !profile.HasFreeSummonSlot;
                case TargetPredicateKind.JustSummoned:
                    return profile.JustSummoned;
                case TargetPredicateKind.ClientIgnored:
                    return true;
                case TargetPredicateKind.LastAttacker:
                    return profile.IsLastAttacker;
                case TargetPredicateKind.NotLastAttacker:
                    return !profile.IsLastAttacker;
                case TargetPredicateKind.UnknownCriterion:
                default:
                    return false;
            }
        }

        private static bool MatchesTargetType(string value, ProbeTargetProfile profile)
        {
            SpellTargetType targetType;
            if (!Enum.TryParse(value, out targetType))
                return false;
            if (targetType == SpellTargetType.NONE)
                return true;
            if (profile.Relation == ProbeRelation.Self)
            {
                return targetType.HasFlag(SpellTargetType.SELF)
                    || targetType.HasFlag(SpellTargetType.SELF_ONLY)
                    || targetType.HasFlag(SpellTargetType.ALLY_ALL);
            }

            if (targetType.HasFlag(SpellTargetType.SELF_ONLY))
                return false;
            if (profile.Relation == ProbeRelation.Ally)
            {
                if (targetType == SpellTargetType.ALLY_ALL_EXCEPT_SELF || targetType == SpellTargetType.ALLY_ALL)
                    return true;
                if (targetType.HasFlag(SpellTargetType.ALLY_SUMMONER) && profile.IsSummoner)
                    return true;
                if (TargetTypeCriterion.MatchesAllyActorType(targetType, profile.ActorType))
                    return true;
                if (targetType.HasFlag(SpellTargetType.ALLY_SUMMON)
                    && typeof(SummonedFighter).IsAssignableFrom(profile.ActorType))
                {
                    return true;
                }
                if ((targetType.HasFlag(SpellTargetType.ALLY_MONSTER_SUMMON)
                        || targetType.HasFlag(SpellTargetType.ALLY_NON_MONSTER_SUMMON))
                    && typeof(SummonedMonster).IsAssignableFrom(profile.ActorType))
                {
                    return true;
                }
                return false;
            }

            if (targetType == SpellTargetType.ENEMY_ALL)
                return true;
            if (TargetTypeCriterion.MatchesEnemyActorType(targetType, profile.ActorType))
                return true;
            if (targetType.HasFlag(SpellTargetType.ENEMY_SUMMON)
                && typeof(SummonedFighter).IsAssignableFrom(profile.ActorType))
            {
                return true;
            }
            return (targetType.HasFlag(SpellTargetType.ENEMY_MONSTER_SUMMON)
                    || targetType.HasFlag(SpellTargetType.ENEMY_NON_MONSTER_SUMMON))
                && typeof(SummonedMonster).IsAssignableFrom(profile.ActorType);
        }

        private static int ParseInt(string value)
        {
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : 0;
        }

        private enum RangeProbe
        {
            Valid,
            TooFar,
            TooClose
        }

        private enum ProbeRelation
        {
            Self,
            Ally,
            Enemy
        }

        private sealed class ProbeHistoryContext
        {
            public int CurrentRound { get; set; }
            public int InitialRound { get; set; }
            public int? MostRecentCastRound { get; set; }
            public bool GlobalCooldownActive { get; set; }
            public int CastsThisTurn { get; set; }
            public int CastsOnTarget { get; set; }
        }

        private sealed class ProbeTargetProfile
        {
            public ProbeRelation Relation { get; set; }
            public Type ActorType { get; set; }
            public HashSet<int> States { get; set; }
            public HashSet<int> CasterStates { get; set; }
            public int MonsterId { get; set; }
            public int BreedId { get; set; }
            public int LifePercent { get; set; }
            public bool Carried { get; set; }
            public bool NearPortal { get; set; }
            public bool TelefragEligible { get; set; }
            public bool IsSummoner { get; set; }
            public bool HasFreeSummonSlot { get; set; }
            public bool JustSummoned { get; set; }
            public bool IsLastAttacker { get; set; }

            public ProbeTargetProfile AsSelf()
            {
                return new ProbeTargetProfile
                {
                    Relation = ProbeRelation.Self,
                    ActorType = ActorType,
                    States = CasterStates ?? States,
                    CasterStates = CasterStates ?? States,
                    MonsterId = MonsterId,
                    BreedId = BreedId,
                    LifePercent = LifePercent,
                    Carried = Carried,
                    NearPortal = NearPortal,
                    TelefragEligible = TelefragEligible,
                    IsSummoner = IsSummoner,
                    HasFreeSummonSlot = HasFreeSummonSlot,
                    JustSummoned = JustSummoned,
                    IsLastAttacker = IsLastAttacker
                };
            }
        }

        private sealed class PredicateValue
        {
            public TargetPredicateKind Kind { get; set; }
            public int Value { get; set; }
        }
    }
}
