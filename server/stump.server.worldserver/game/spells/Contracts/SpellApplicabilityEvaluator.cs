using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Contracts.Tactics;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellApplicabilityEvaluator
    {
        private static readonly OutcomeContractKind[] MeaningfulOutcomes =
        {
            OutcomeContractKind.Damage,
            OutcomeContractKind.EffectiveHeal,
            OutcomeContractKind.Shield,
            OutcomeContractKind.EffectiveBuff,
            OutcomeContractKind.EffectiveDebuff,
            OutcomeContractKind.Removal,
            OutcomeContractKind.Movement,
            OutcomeContractKind.SummonCreated,
            OutcomeContractKind.SetupCreated,
            OutcomeContractKind.AllyDanger
        };
        private readonly Dictionary<int, AdventurerTacticalOverlayEntry> m_tacticalOverlays;
        private readonly bool m_applyTacticalOverlay;
        private readonly bool m_applyRuntimeCastConstraints;
        private readonly SpellContractSuspectJournal m_suspectJournal;

        public SpellApplicabilityEvaluator()
            : this(AdventurerTacticalOverlayManifest.CreateDefault())
        {
        }

        public SpellApplicabilityEvaluator(bool applyRuntimeCastConstraints)
            : this(AdventurerTacticalOverlayManifest.CreateDefault(), true, applyRuntimeCastConstraints)
        {
        }

        public SpellApplicabilityEvaluator(AdventurerTacticalOverlayManifest tacticalOverlay)
            : this(tacticalOverlay, true)
        {
        }

        public SpellApplicabilityEvaluator(AdventurerTacticalOverlayManifest tacticalOverlay, bool applyTacticalOverlay)
            : this(tacticalOverlay, applyTacticalOverlay, true)
        {
        }

        public SpellApplicabilityEvaluator(
            AdventurerTacticalOverlayManifest tacticalOverlay,
            bool applyTacticalOverlay,
            bool applyRuntimeCastConstraints)
            : this(tacticalOverlay, applyTacticalOverlay, applyRuntimeCastConstraints, null)
        {
        }

        public SpellApplicabilityEvaluator(
            AdventurerTacticalOverlayManifest tacticalOverlay,
            bool applyTacticalOverlay,
            bool applyRuntimeCastConstraints,
            SpellContractSuspectJournal suspectJournal)
        {
            m_tacticalOverlays = (tacticalOverlay ?? new AdventurerTacticalOverlayManifest())
                .Entries
                .GroupBy(entry => entry.SpellId)
                .ToDictionary(group => group.Key, group => group.First());
            m_applyTacticalOverlay = applyTacticalOverlay;
            m_applyRuntimeCastConstraints = applyRuntimeCastConstraints;
            m_suspectJournal = suspectJournal;
        }

        public SpellApplicabilityEvaluator(
            bool applyRuntimeCastConstraints,
            SpellContractSuspectJournal suspectJournal)
            : this(AdventurerTacticalOverlayManifest.CreateDefault(), true, applyRuntimeCastConstraints, suspectJournal)
        {
        }

        public SpellContractSuspectJournal SuspectJournal => m_suspectJournal;

        public SpellContractEvaluationResult EvaluateApplicability(
            SpellLevelMechanicalContract level,
            FightActor caster,
            FightActor target,
            Cell cell)
        {
            return EvaluateApplicability(level, caster, target, cell, false);
        }

        internal SpellContractEvaluationResult EvaluateApplicability(
            SpellLevelMechanicalContract level,
            FightActor caster,
            FightActor target,
            Cell cell,
            bool allowVerifiedOffensiveRisk)
        {
            if (level == null)
                return SpellContractEvaluationResult.Reject("contract.missing_level");
            if (caster == null)
                return SpellContractEvaluationResult.Reject("caster.missing");
            if (caster.IsDead())
                return SpellContractEvaluationResult.Reject("caster.dead");
            if (cell == null)
                return SpellContractEvaluationResult.Reject("cell.missing");

            var offensive = target != null && caster.IsEnnemyWith(target);
            var risk = SpellContractRiskAnalyzer.Analyze(
                level,
                offensive,
                new SpellContractEvaluationContext
                {
                    CasterId = caster.Id,
                    TargetId = target?.Id,
                    CellId = cell.Id,
                    Context = "spell-applicability"
                });
            // Unknown raw effects are useful diagnostics even for support and
            // cell casts. Keep the support exception (an unresolved handler is
            // not automatically dangerous), but never lose the suspect line.
            if (m_suspectJournal != null)
                m_suspectJournal.Append(risk.Suspects);

            if (!offensive && risk.HasDangerousUnknownEffect)
            {
                var rejected = SpellContractEvaluationResult.Reject("contract.support_risk");
                rejected.PredictedOutcomes.Add(OutcomeContractKind.Unsupported);
                rejected.RejectionReasons.AddRange(risk.Suspects
                    .Where(suspect => !string.IsNullOrWhiteSpace(suspect.Reason))
                    .Select(suspect => "contract.risk:" + suspect.Reason)
                    .Distinct());
                return rejected;
            }

            if (offensive)
            {
                if (!risk.IsSafeForOffense && !allowVerifiedOffensiveRisk)
                {
                    var rejected = SpellContractEvaluationResult.Reject("contract.offensive_risk");
                    rejected.PredictedOutcomes.Add(OutcomeContractKind.Unsupported);
                    rejected.RejectionReasons.AddRange(risk.Suspects
                        .Where(suspect => !string.IsNullOrWhiteSpace(suspect.Reason))
                        .Select(suspect => "contract.risk:" + suspect.Reason)
                        .Distinct());
                    rejected.ActorOutcomes.Add(new SpellActorOutcome
                    {
                        ActorId = target.Id,
                        IsCaster = target == caster,
                        IsAlly = caster.IsFriendlyWith(target),
                        IsEnemy = offensive,
                        EffectId = 0,
                        Kind = OutcomeContractKind.Unsupported,
                        Detail = "contract.offensive_risk"
                    });
                    return rejected;
                }
            }

            var constraints = level.Constraints ?? new SpellCastConstraintContract();
            var result = new SpellContractEvaluationResult { IsLegal = true };

            if (caster.AP < (int)constraints.ApCost)
                AddRejection(result, "resource.ap");

            foreach (var state in constraints.StatesRequired.Where(state => !caster.HasState(state)))
                AddRejection(result, "state.required:" + state);
            foreach (var state in constraints.StatesForbidden.Where(caster.HasState))
                AddRejection(result, "state.forbidden:" + state);
            bool criterionSatisfied;
            if (!SpellStateCriterion.TryEvaluate(constraints.StatesCriterion, caster.HasState, out criterionSatisfied))
                AddRejection(result, "state.criterion.invalid");
            else if (!criterionSatisfied)
                AddRejection(result, "state.criterion");
            if (constraints.StatesAuthorized.Count > 0
                && !constraints.StatesAuthorized.Any(caster.HasState))
            {
                AddRejection(result, "state.authorized_absent");
            }

            if (constraints.NeedTakenCell && target == null)
                AddRejection(result, "cell.needs_taken");

            if (!result.IsLegal)
            {
                ApplyTacticalOverlay(level, result, caster, target, cell);
                return result;
            }

            if (m_applyRuntimeCastConstraints)
            {
                ApplyRuntimeCastConstraints(level, caster, cell, result);
                if (!result.IsLegal)
                {
                    ApplyTacticalOverlay(level, result, caster, target, cell);
                    return result;
                }
            }

            var applicableEffects = GetApplicableEffects(level, caster, target, cell).ToList();
            if (!applicableEffects.Any())
            {
                result.PredictedOutcomes.Add(target == null
                    ? OutcomeContractKind.EmptyTarget
                    : OutcomeContractKind.WrongTarget);
                if (target != null)
                {
                    result.ActorOutcomes.Add(new SpellActorOutcome
                    {
                        ActorId = target.Id,
                        IsCaster = target == caster,
                        IsAlly = caster.IsFriendlyWith(target),
                        IsEnemy = caster.IsEnnemyWith(target),
                        Kind = OutcomeContractKind.NullOutcome,
                        Detail = "effect.wrong_target"
                    });
                }
                result.RejectionReasons.Add(target == null ? "effect.empty_target" : "effect.wrong_target");
                result.WouldHaveMeaningfulOutcome = false;
                result.UtilityFloor = 0;
                ApplyTacticalOverlay(level, result, caster, target, cell);
                return result;
            }

            foreach (var outcome in applicableEffects
                .SelectMany(effect => effect.ExpectedOutcomes.Select(outcome => new { Effect = effect, Outcome = outcome }))
                .Select(item => NormalizeOutcomeForEffect(item.Effect, item.Outcome.Kind, caster, target))
                .Distinct())
            {
                result.PredictedOutcomes.Add(outcome);
            }

            AddActorOutcomes(result, applicableEffects, caster, target);

            if (!result.PredictedOutcomes.Any())
            {
                result.PredictedOutcomes.Add(OutcomeContractKind.NoEffect);
                result.RejectionReasons.Add("effect.no_predicted_outcome");
            }

            MarkRedundantBuffs(result, applicableEffects, caster, target, level.SpellId);

            result.WouldHaveMeaningfulOutcome = result.PredictedOutcomes.Any(IsMeaningfulOutcome)
                && !AllMeaningfulOutcomesAreRedundantEffects(result)
                && !HasOnlyUnresolvedCastAnotherSpellSetup(result, applicableEffects);
            result.UtilityFloor = EstimateUtilityFloor(result.PredictedOutcomes, result.WouldHaveMeaningfulOutcome);
            ApplyTacticalOverlay(level, result, caster, target, cell);
            return result;
        }

        public SpellContractEvaluationResult EvaluateApplicabilityForTargets(
            SpellLevelMechanicalContract level,
            FightActor caster,
            IEnumerable<FightActor> targets,
            Cell cell)
        {
            var targetList = (targets ?? Enumerable.Empty<FightActor>())
                .Where(target => target != null)
                .Distinct()
                .ToList();
            if (targetList.Count == 0)
                return EvaluateApplicability(level, caster, (FightActor)null, cell);

            var aggregate = EvaluateApplicability(level, caster, targetList[0], cell);
            foreach (var target in targetList.Skip(1))
                MergeResults(aggregate, EvaluateApplicability(level, caster, target, cell));

            return aggregate;
        }

        private static void MergeResults(
            SpellContractEvaluationResult aggregate,
            SpellContractEvaluationResult current)
        {
            aggregate.IsLegal &= current.IsLegal;
            aggregate.WouldHaveMeaningfulOutcome |= current.WouldHaveMeaningfulOutcome;
            aggregate.WouldBeRedundant |= current.WouldBeRedundant;
            aggregate.UtilityFloor = Math.Max(aggregate.UtilityFloor, current.UtilityFloor);

            foreach (var outcome in current.PredictedOutcomes)
            {
                if (!aggregate.PredictedOutcomes.Contains(outcome))
                    aggregate.PredictedOutcomes.Add(outcome);
            }
            foreach (var outcome in current.ActorOutcomes)
            {
                if (!aggregate.ActorOutcomes.Any(existing => existing.ActorId == outcome.ActorId
                    && existing.EffectId == outcome.EffectId
                    && existing.Kind == outcome.Kind))
                {
                    aggregate.ActorOutcomes.Add(outcome);
                }
            }
            foreach (var reason in current.RejectionReasons)
            {
                if (!aggregate.RejectionReasons.Contains(reason))
                    aggregate.RejectionReasons.Add(reason);
            }
            foreach (var key in current.RedundancyKeys)
            {
                if (!aggregate.RedundancyKeys.Contains(key))
                    aggregate.RedundancyKeys.Add(key);
            }
        }

        private static void AddActorOutcomes(
            SpellContractEvaluationResult result,
            IEnumerable<SpellEffectContract> effects,
            FightActor caster,
            FightActor target)
        {
            foreach (var effect in effects)
            {
                var actor = AppliesToCasterOnly(effect) ? caster : target;
                if (actor == null)
                    continue;

                var outcomes = effect.ExpectedOutcomes ?? new List<OutcomeContract>();
                if (outcomes.Count == 0)
                {
                    result.ActorOutcomes.Add(new SpellActorOutcome
                    {
                        ActorId = actor.Id,
                        IsCaster = actor == caster,
                        IsAlly = actor == caster || caster.IsFriendlyWith(actor),
                        IsEnemy = actor != caster && caster.IsEnnemyWith(actor),
                        EffectId = effect.RawEffectId,
                        Kind = OutcomeContractKind.NullOutcome,
                        EffectElement = effect.EffectElement,
                        Detail = "effect.no_predicted_outcome"
                    });
                    continue;
                }

                foreach (var outcome in outcomes)
                {
                    var kind = NormalizeOutcomeForEffect(effect, outcome.Kind, caster, target);
                    var isAlly = actor == caster || caster.IsFriendlyWith(actor);
                    var isEnemy = actor != caster && caster.IsEnnemyWith(actor);
                    var allyDanger = isAlly && (kind == OutcomeContractKind.Damage
                        || kind == OutcomeContractKind.EffectiveDebuff
                        || kind == OutcomeContractKind.Removal);
                    var actorOutcome = new SpellActorOutcome
                    {
                        ActorId = actor.Id,
                        IsCaster = actor == caster,
                        IsAlly = isAlly,
                        IsEnemy = isEnemy,
                        IsAllyDanger = allyDanger,
                        EffectId = effect.RawEffectId,
                        Kind = kind,
                        EffectElement = effect.EffectElement,
                        AmountMin = EffectAmountMin(effect),
                        AmountMax = EffectAmountMax(effect),
                        Detail = outcome.Detail
                    };
                    result.ActorOutcomes.Add(actorOutcome);

                    if (allyDanger && !result.PredictedOutcomes.Contains(OutcomeContractKind.AllyDanger))
                        result.PredictedOutcomes.Add(OutcomeContractKind.AllyDanger);
                }
            }
        }

        private static int EffectAmountMin(SpellEffectContract effect)
        {
            if (effect == null)
                return 0;
            if (effect.DiceNum == 0 && effect.DiceFace == 0)
                return effect.Value;
            return Math.Min(effect.DiceNum == 0 ? effect.Value : effect.DiceNum,
                effect.DiceFace == 0 ? effect.Value : effect.DiceFace);
        }

        private static int EffectAmountMax(SpellEffectContract effect)
        {
            if (effect == null)
                return 0;
            if (effect.DiceNum == 0 && effect.DiceFace == 0)
                return effect.Value;
            return Math.Max(effect.DiceNum, effect.DiceFace);
        }

        public bool AppliesTo(SpellEffectContract effect, FightActor caster, FightActor target, Cell targetCell = null)
        {
            if (effect == null || caster == null || target == null)
                return false;

            return AppliesTo(effect.TargetPredicate, caster, target, targetCell);
        }

        public bool AppliesTo(TargetPredicateNode node, FightActor caster, FightActor target, Cell targetCell = null)
        {
            if (node == null || caster == null || target == null)
                return false;

            switch (node.Kind)
            {
                case TargetPredicateKind.AllTargets:
                    return true;
                case TargetPredicateKind.And:
                    return node.Children.All(child => AppliesTo(child, caster, target, targetCell));
                case TargetPredicateKind.Or:
                    return node.Children.Any(child => AppliesTo(child, caster, target, targetCell));
                case TargetPredicateKind.AppliesToCaster:
                    return node.Children.Count == 0 || node.Children.All(child => AppliesTo(child, caster, caster, targetCell));
                case TargetPredicateKind.TargetType:
                    return MatchesTargetType(node.Value, caster, target);
                case TargetPredicateKind.HasState:
                    return target.HasState(ParseInt(node.Value));
                case TargetPredicateKind.NotHasState:
                    return !target.HasState(ParseInt(node.Value));
                case TargetPredicateKind.MonsterId:
                    return IsMonster(target, ParseInt(node.Value));
                case TargetPredicateKind.NotMonsterId:
                    return !IsMonster(target, ParseInt(node.Value));
                case TargetPredicateKind.BreedId:
                    return IsBreed(target, ParseInt(node.Value));
                case TargetPredicateKind.NotBreedId:
                    return !IsBreed(target, ParseInt(node.Value));
                case TargetPredicateKind.LifeAbove:
                    return LifePercent(target) > ParseInt(node.Value);
                case TargetPredicateKind.LifeBelow:
                    return LifePercent(target) <= ParseInt(node.Value);
                case TargetPredicateKind.Carried:
                    return target.IsCarried();
                case TargetPredicateKind.IsSummoner:
                    return IsSummonerRelation(caster, target);
                case TargetPredicateKind.NotSummoner:
                    return !IsSummonerRelation(caster, target);
                case TargetPredicateKind.HasFreeSummonSlot:
                    return target.CanSummon();
                case TargetPredicateKind.SummonLimitReached:
                    return !target.CanSummon();
                case TargetPredicateKind.ClientIgnored:
                    return true;
                case TargetPredicateKind.LastAttacker:
                    return caster.LastAttacker == target;
                case TargetPredicateKind.NotLastAttacker:
                    return caster.LastAttacker != target;
                case TargetPredicateKind.NearPortal:
                    return IsNearOwnedActivePortal(caster, targetCell);
                case TargetPredicateKind.NotNearPortal:
                    return !IsNearOwnedActivePortal(caster, targetCell);
                case TargetPredicateKind.TelefragEligible:
                    return IsTelefragEligible(target);
                case TargetPredicateKind.JustSummoned:
                case TargetPredicateKind.UnknownCriterion:
                default:
                    return false;
            }
        }

        private IEnumerable<SpellEffectContract> GetApplicableEffects(
            SpellLevelMechanicalContract level,
            FightActor caster,
            FightActor target,
            Cell targetCell)
        {
            var effects = level.NormalEffects.Concat(level.CriticalEffects);
            if (target == null)
            {
                return effects.Where(effect => !IsBlockedByFullSummonSlot(effect, caster)
                    && (CanApplyWithoutTarget(effect)
                    || AppliesToCasterOnly(effect)));
            }

            if ((level.Constraints?.NeedFreeCell ?? false) && target != null)
            {
                return effects.Where(effect =>
                    !IsBlockedByFullSummonSlot(effect, caster)
                    && !ProducesCellEntity(effect)
                    && (AppliesTo(effect, caster, target, targetCell) || AppliesToCasterOnly(effect)));
            }

            return effects.Where(effect =>
                !IsBlockedByFullSummonSlot(effect, caster)
                && (AppliesTo(effect, caster, target, targetCell)
                    || AppliesToCasterOnly(effect)
                    || AppliesDespiteSentinelTargetPredicate(effect, target)));
        }

        internal static bool CanApplyWithoutTarget(SpellEffectContract effect)
        {
            if (effect == null)
                return false;

            return effect.ExpectedOutcomes.Any(outcome =>
                outcome.Kind == OutcomeContractKind.SummonCreated
                || outcome.Kind == OutcomeContractKind.SetupCreated);
        }

        private static bool AppliesDespiteSentinelTargetPredicate(SpellEffectContract effect, FightActor target)
        {
            return effect != null
                && target != null
                && effect.RawEffectId == 1100
                && (effect.TargetMask ?? string.Empty).Contains("F99999");
        }

        private static void MarkRedundantBuffs(
            SpellContractEvaluationResult result,
            IEnumerable<SpellEffectContract> applicableEffects,
            FightActor caster,
            FightActor target,
            int spellId)
        {
            if (target == null)
                return;

            var buffEffects = applicableEffects
                .Where(effect => effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.EffectiveBuff))
                .ToList();
            if (!buffEffects.Any())
                return;

            foreach (var effect in buffEffects)
            {
                var key = BuildRedundancyKey(effect, caster, target, spellId);
                result.RedundancyKeys.Add(key);
            }

            var alreadyHasSameSpellBuff = AlreadyHasSameSpellBuff(target, spellId);
            var alreadyHasState = buffEffects
                .Where(effect => effect.StateId.HasValue)
                .Any(effect => target.HasState(effect.StateId.Value));

            if (!WouldBeRedundant(buffEffects, alreadyHasSameSpellBuff, target.HasState))
                return;

            result.WouldBeRedundant = true;
            if (!result.PredictedOutcomes.Contains(OutcomeContractKind.RedundantBuff))
                result.PredictedOutcomes.Add(OutcomeContractKind.RedundantBuff);
            result.RejectionReasons.Add(alreadyHasState ? "state.redundant" : "buff.redundant");
        }

        internal static bool WouldBeRedundant(
            IEnumerable<SpellEffectContract> effects,
            bool alreadyHasSameSpellBuff,
            Func<int, bool> hasState)
        {
            var buffEffects = (effects ?? Enumerable.Empty<SpellEffectContract>())
                .Where(effect => effect != null
                    && effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.EffectiveBuff))
                .ToList();
            if (buffEffects.Count == 0)
                return false;

            if (alreadyHasSameSpellBuff)
                return true;

            return hasState != null
                && buffEffects
                    .Where(effect => effect.StateId.HasValue)
                    .Any(effect => hasState(effect.StateId.Value));
        }

        private static string BuildRedundancyKey(
            SpellEffectContract effect,
            FightActor caster,
            FightActor target,
            int spellId)
        {
            var stateOrCharacteristic = effect.StateId.HasValue
                ? "state:" + effect.StateId.Value
                : "effect:" + effect.RawEffectId;
            return string.Format(
                "spell:{0}|{1}|target:{2}|source:{3}",
                spellId,
                stateOrCharacteristic,
                target?.Id ?? 0,
                caster?.Id ?? 0);
        }

        private static bool AlreadyHasSameSpellBuff(FightActor target, int spellId)
        {
            return target.GetBuffs(buff => buff != null
                && buff.Spell != null
                && buff.Spell.Id == spellId
                && buff.Delay == 0
                && buff.Duration != 0)
                .Any();
        }

        private static bool AllMeaningfulOutcomesAreRedundantEffects(SpellContractEvaluationResult result)
        {
            var meaningful = result.PredictedOutcomes.Where(IsMeaningfulOutcome).Distinct().ToList();
            return result.WouldBeRedundant
                && meaningful.All(outcome => outcome == OutcomeContractKind.EffectiveBuff
                    || outcome == OutcomeContractKind.EffectiveDebuff
                    || outcome == OutcomeContractKind.Shield
                    || outcome == OutcomeContractKind.SetupCreated);
        }

        internal static bool HasOnlyUnresolvedCastAnotherSpellSetup(
            SpellContractEvaluationResult result,
            IEnumerable<SpellEffectContract> applicableEffects)
        {
            var meaningful = result.PredictedOutcomes.Where(IsMeaningfulOutcome).Distinct().ToList();
            if (meaningful.Count != 1 || meaningful[0] != OutcomeContractKind.SetupCreated)
                return false;

            var effects = applicableEffects.ToList();
            return effects.Any(effect => effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.SetupCreated))
                && effects
                    .SelectMany(effect => effect.ExpectedOutcomes)
                    .Select(outcome => outcome.Kind)
                    .Where(IsMeaningfulOutcome)
                    .All(kind => kind == OutcomeContractKind.SetupCreated);
        }

        private static bool IsMeaningfulOutcome(OutcomeContractKind kind)
        {
            return MeaningfulOutcomes.Contains(kind);
        }

        private static OutcomeContractKind NormalizeOutcomeForEffect(
            SpellEffectContract effect,
            OutcomeContractKind kind,
            FightActor caster,
            FightActor target)
        {
            return AppliesToCasterOnly(effect)
                ? kind
                : NormalizeOutcomeForTarget(kind, caster, target);
        }

        private static OutcomeContractKind NormalizeOutcomeForTarget(
            OutcomeContractKind kind,
            FightActor caster,
            FightActor target)
        {
            if (kind == OutcomeContractKind.EffectiveBuff
                && caster != null
                && target != null
                && caster.IsEnnemyWith(target))
            {
                return OutcomeContractKind.EffectiveDebuff;
            }

            return kind;
        }

        private static int EstimateUtilityFloor(
            IEnumerable<OutcomeContractKind> outcomes,
            bool meaningful)
        {
            if (!meaningful)
                return 0;

            var list = outcomes.Distinct().ToList();
            if (list.Contains(OutcomeContractKind.AllyDanger))
                return 0;
            if (list.Contains(OutcomeContractKind.Damage))
                return 1;
            if (list.Contains(OutcomeContractKind.SummonCreated))
                return 6;
            if (list.Contains(OutcomeContractKind.SetupCreated))
                return 4;
            if (list.Contains(OutcomeContractKind.EffectiveHeal))
                return 1;
            if (list.Contains(OutcomeContractKind.Shield))
                return 4;
            if (list.Contains(OutcomeContractKind.EffectiveBuff))
                return 4;
            if (list.Contains(OutcomeContractKind.EffectiveDebuff))
                return 5;
            if (list.Contains(OutcomeContractKind.Removal))
                return 3;
            if (list.Contains(OutcomeContractKind.Movement))
                return 2;

            return 0;
        }

        private void ApplyTacticalOverlay(
            SpellLevelMechanicalContract level,
            SpellContractEvaluationResult result,
            FightActor caster,
            FightActor target,
            Cell cell)
        {
            if (!m_applyTacticalOverlay)
                return;

            AdventurerTacticalOverlayEntry overlay;
            if (!m_tacticalOverlays.TryGetValue(level.SpellId, out overlay))
                return;

            if (overlay.TargetPolicy == "OwnedSummonOnly" && !IsOwnedSummon(caster, target))
                AddTacticalRejection(result, "tactic.owned_summon_required");

            if (overlay.TargetPolicy == "FreeCellWithSummonSlot")
            {
                if (target != null)
                    AddTacticalRejection(result, "tactic.free_cell_required");
                if (caster != null && !caster.CanSummon())
                    AddTacticalRejection(result, "tactic.summon_slot_required");
                if (cell == null)
                    AddTacticalRejection(result, "tactic.cell_required");
            }

            if (overlay.Requirements.Contains("RequireWouldHaveMeaningfulOutcome")
                && !result.WouldHaveMeaningfulOutcome)
                AddTacticalRejection(result, "tactic.meaningful_outcome_required");

            if ((overlay.Requirements.Contains("DenyWouldBeRedundant")
                    || overlay.RepeatPolicy == "DenyIfWouldBeRedundant")
                && result.WouldBeRedundant)
            {
                AddTacticalRejection(result, "tactic.redundant_denied");
            }

            if (overlay.Requirements.Contains("RequireMeaningfulFollowUp")
                && !result.WouldHaveMeaningfulOutcome)
                AddTacticalRejection(result, "tactic.followup_required");

            if (result.WouldHaveMeaningfulOutcome && overlay.MinimumUtility > 0)
                result.UtilityFloor = Math.Max(result.UtilityFloor, overlay.MinimumUtility);
        }

        private static bool ProducesCellEntity(SpellEffectContract effect)
        {
            return effect != null
                && effect.ExpectedOutcomes.Any(outcome =>
                    outcome.Kind == OutcomeContractKind.SummonCreated
                    || outcome.Kind == OutcomeContractKind.SetupCreated);
        }

        private static bool IsBlockedByFullSummonSlot(SpellEffectContract effect, FightActor caster)
        {
            return IsBlockedByFullSummonSlot(effect, caster == null || caster.CanSummon());
        }

        internal static bool IsBlockedByFullSummonSlot(SpellEffectContract effect, bool canSummon)
        {
            if (effect == null || canSummon)
                return false;

            return effect.EffectHandlerType == "Summon"
                && effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.SummonCreated);
        }

        internal static bool AppliesToCasterOnly(SpellEffectContract effect)
        {
            return effect != null && IsCasterOnlyPredicate(effect.TargetPredicate);
        }

        internal static bool IsCasterOnlyPredicate(TargetPredicateNode node)
        {
            if (node == null)
                return false;

            switch (node.Kind)
            {
                case TargetPredicateKind.AppliesToCaster:
                    return true;
                case TargetPredicateKind.TargetType:
                    return node.Value == SpellTargetType.SELF.ToString()
                        || node.Value == SpellTargetType.SELF_ONLY.ToString();
                case TargetPredicateKind.And:
                    return node.Children.Count > 0 && node.Children.All(IsCasterOnlyPredicate);
                case TargetPredicateKind.Or:
                    return node.Children.Count > 0 && node.Children.Any(IsCasterOnlyPredicate);
                default:
                    return false;
            }
        }

        private static void AddTacticalRejection(SpellContractEvaluationResult result, string reason)
        {
            if (!result.RejectionReasons.Contains(reason))
                result.RejectionReasons.Add(reason);
            result.WouldHaveMeaningfulOutcome = false;
            result.UtilityFloor = 0;
        }

        private static bool IsOwnedSummon(FightActor caster, FightActor target)
        {
            var summoned = target as SummonedFighter;
            return caster != null
                && summoned != null
                && summoned.Summoner == caster
                && summoned.Team == caster.Team
                && summoned.IsAlive();
        }

        private static void AddRejection(SpellContractEvaluationResult result, string reason)
        {
            result.IsLegal = false;
            result.RejectionReasons.Add(reason);
        }

        private static void ApplyRuntimeCastConstraints(
            SpellLevelMechanicalContract level,
            FightActor caster,
            Cell cell,
            SpellContractEvaluationResult result)
        {
            var spell = caster.GetSpell(level.SpellId);
            if (spell == null)
            {
                AddRejection(result, "spell.missing:" + level.SpellId);
                return;
            }

            var cast = new SpellCastInformations(caster, spell, cell)
            {
                CastCell = caster.Cell,
                BypassedConditions = new[] { SpellCastResult.CANNOT_PLAY },
                Silent = true
            };
            var castResult = caster.CanCastSpell(cast);
            if (castResult == SpellCastResult.OK)
                return;

            AddRejection(result, ToRejectionReason(castResult));
        }

        private static string ToRejectionReason(SpellCastResult castResult)
        {
            switch (castResult)
            {
                case SpellCastResult.NOT_ENOUGH_AP:
                    return "resource.ap";
                case SpellCastResult.CELL_NOT_FREE:
                    return "cell.occupancy";
                case SpellCastResult.STATE_FORBIDDEN:
                    return "state.forbidden";
                case SpellCastResult.STATE_REQUIRED:
                    return "state.required";
                case SpellCastResult.NOT_IN_ZONE:
                    return "range.zone";
                case SpellCastResult.NO_LOS:
                    return "line_of_sight.blocked";
                case SpellCastResult.HISTORY_ERROR:
                    return "cast.history";
                case SpellCastResult.UNWALKABLE_CELL:
                    return "cell.unwalkable";
                case SpellCastResult.HAS_NOT_SPELL:
                    return "spell.missing";
                case SpellCastResult.CANNOT_PLAY:
                    return "caster.cannot_play";
                default:
                    return "cast." + castResult.ToString().ToLowerInvariant();
            }
        }

        private static bool MatchesTargetType(string value, FightActor caster, FightActor target)
        {
            SpellTargetType targetType;
            if (!Enum.TryParse(value, out targetType))
                return false;

            if (targetType == SpellTargetType.NONE)
                return true;

            if (caster == target && (targetType.HasFlag(SpellTargetType.SELF)
                || targetType.HasFlag(SpellTargetType.SELF_ONLY)
                || targetType.HasFlag(SpellTargetType.ALLY_ALL)))
            {
                return true;
            }

            if (targetType.HasFlag(SpellTargetType.SELF_ONLY) && target != caster)
                return false;

            if (caster.IsFriendlyWith(target))
            {
                if (targetType == SpellTargetType.ALLY_ALL_EXCEPT_SELF && target != caster)
                    return true;
                if (targetType == SpellTargetType.ALLY_ALL)
                    return true;
                if (TargetTypeCriterion.MatchesAllyActorType(targetType, target.GetType()))
                    return true;
                if (targetType.HasFlag(SpellTargetType.ALLY_SUMMON) && target is SummonedFighter)
                    return true;
                if (targetType.HasFlag(SpellTargetType.ALLY_SUMMONER)
                    && caster is SummonedFighter
                    && ((SummonedFighter)caster).Summoner == target)
                {
                    return true;
                }
                if ((targetType.HasFlag(SpellTargetType.ALLY_MONSTER_SUMMON)
                        || targetType.HasFlag(SpellTargetType.ALLY_NON_MONSTER_SUMMON))
                    && target is SummonedMonster)
                {
                    return true;
                }
            }

            if (!caster.IsEnnemyWith(target))
                return false;

            if (targetType == SpellTargetType.ENEMY_ALL)
                return true;
            if (TargetTypeCriterion.MatchesEnemyActorType(targetType, target.GetType()))
                return true;
            if (targetType.HasFlag(SpellTargetType.ENEMY_SUMMON) && target is SummonedFighter)
                return true;
            if ((targetType.HasFlag(SpellTargetType.ENEMY_MONSTER_SUMMON)
                    || targetType.HasFlag(SpellTargetType.ENEMY_NON_MONSTER_SUMMON))
                && target is SummonedMonster)
            {
                return true;
            }

            return false;
        }

        private static bool IsMonster(FightActor target, int monsterId)
        {
            var creature = target as ICreature;
            return creature?.MonsterGrade != null && creature.MonsterGrade.MonsterId == monsterId;
        }

        private static bool IsBreed(FightActor target, int breedId)
        {
            var character = target as CharacterFighter;
            if (character != null)
                return (int)character.Character.BreedId == breedId;

            return (int)BreedEnum.MONSTER == breedId;
        }

        private static bool IsSummonerRelation(FightActor caster, FightActor target)
        {
            return target == caster
                || (target.Summoner != null && (target.Summoner == caster || target.Summoner == caster.Summoner))
                || (caster.Summoner != null && caster.Summoner == target);
        }

        private static double LifePercent(FightActor target)
        {
            return target.MaxLifePoints <= 0 ? 0 : target.LifePoints / (double)target.MaxLifePoints * 100d;
        }

        private static int ParseInt(string value)
        {
            int result;
            return int.TryParse(value, out result) ? result : 0;
        }

        private static bool IsTelefragEligible(FightActor target)
        {
            return target != null && target.NeedTelefragState;
        }

        private static bool IsNearOwnedActivePortal(FightActor caster, Cell targetCell)
        {
            if (caster?.Fight == null || targetCell == null)
                return false;

            var activeTeamPortals = caster.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster != null
                    && portal.Caster.Team == caster.Team
                    && portal.IsActive
                    && portal.CenterCell != null)
                .ToList();

            if (activeTeamPortals.Count < 2)
                return false;

            return activeTeamPortals.Any(portal => portal.CenterCell.Id == targetCell.Id);
        }
    }
}
