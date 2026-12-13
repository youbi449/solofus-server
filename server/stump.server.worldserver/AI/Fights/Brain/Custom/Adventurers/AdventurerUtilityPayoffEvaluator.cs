using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerUtilityPayoffEvaluator
    {
        public static readonly AdventurerUtilityPayoffEvaluator Instance = new AdventurerUtilityPayoffEvaluator();

        private const double MinimumSetupPayoff = 1d;

        public static int GetEffectiveApRemovalAmount(
            SpellLevelMechanicalContract contract,
            System.Collections.Generic.IEnumerable<int> projectedTargetStates)
        {
            if (contract == null)
                return 0;

            var states = new System.Collections.Generic.HashSet<int>(
                projectedTargetStates ?? Enumerable.Empty<int>());
            return contract.NormalEffects
                .Where(effect => effect != null
                    && IsApRemovalEffect(effect)
                    && MatchesProjectedStates(effect.TargetPredicate, states))
                .Sum(GetEffectAmount);
        }

        public static double GetEffectiveApRemovalValue(
            SpellLevelMechanicalContract contract,
            System.Collections.Generic.IEnumerable<int> projectedTargetStates,
            double targetDamagePerAp)
        {
            return GetEffectiveApRemovalAmount(contract, projectedTargetStates)
                * Math.Max(0d, targetDamagePerAp);
        }

        public static double GetEffectiveApRemovalValue(
            SpellLevelMechanicalContract contract,
            System.Collections.Generic.IEnumerable<int> projectedTargetStates,
            FightActor target)
        {
            if (target == null)
                return 0d;

            return GetEffectiveApRemovalValue(
                contract,
                projectedTargetStates,
                Math.Max(0d, target.Level * 0.5d));
        }

        public static double CombineDamageAndUtility(
            double estimatedDamage,
            double concreteUtility)
        {
            return Math.Max(0d, estimatedDamage) + Math.Max(0d, concreteUtility);
        }

        public AdventurerUtilityPayoffResult Evaluate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (candidate == null)
                return AdventurerUtilityPayoffResult.Reject("missing utility candidate");

            if (!IsUtility(candidate))
                return AdventurerUtilityPayoffResult.Allow(0d, null);

            if (candidate.MechanicPayoffEvaluated)
                return AdventurerUtilityPayoffResult.Allow(0d, candidate.MechanicPayoffReason);

            if (candidate.IsHeal)
                return EvaluateHeal(candidate);

            if (IsProtection(candidate.Semantic))
                return EvaluateProtection(ctx, candidate);

            if (candidate.IsSetup && !candidate.IsSummon)
                return EvaluateSetup(ctx, candidate);

            if (candidate.IsSummon)
                return EvaluateSummon(ctx, candidate);

            if (candidate.IsControl || candidate.IsDebuff)
                return EvaluateControl(ctx, candidate);

            if (candidate.IsMovement)
                return EvaluateMovement(ctx, actions, candidate);

            if (candidate.IsBuff)
                return EvaluateBuff(ctx, candidate);

            return AdventurerUtilityPayoffResult.Reject("utility has no concrete payoff");
        }

        private static bool IsApRemovalEffect(SpellEffectContract effect)
        {
            var category = EffectCategoryMapper.GetCategory((EffectsEnum)effect.RawEffectId);
            return category == EffectCategory.DebuffAP
                || category == EffectCategory.StealAP;
        }

        private static int GetEffectAmount(SpellEffectContract effect)
        {
            if (effect == null)
                return 0;

            var minimum = effect.DiceNum > 0 ? effect.DiceNum : effect.Value;
            var maximum = effect.DiceFace > 0 ? effect.DiceFace : minimum;
            return Math.Max(0, (int)Math.Round((minimum + maximum) / 2d));
        }

        private static bool MatchesProjectedStates(
            TargetPredicateNode predicate,
            System.Collections.Generic.ISet<int> states)
        {
            if (predicate == null || predicate.Kind == TargetPredicateKind.AllTargets)
                return true;

            switch (predicate.Kind)
            {
                case TargetPredicateKind.And:
                    return predicate.Children.All(child => MatchesProjectedStates(child, states));
                case TargetPredicateKind.Or:
                    return predicate.Children.Any(child => MatchesProjectedStates(child, states));
                case TargetPredicateKind.HasState:
                    return states.Contains(ParseStateId(predicate.Value));
                case TargetPredicateKind.NotHasState:
                    return !states.Contains(ParseStateId(predicate.Value));
                default:
                    // The candidate already passed normal target legality. This
                    // helper only chooses the state-dependent branch of a real effect.
                    return true;
            }
        }

        private static int ParseStateId(string value)
        {
            int stateId;
            return int.TryParse(value, out stateId) ? stateId : 0;
        }

        public static bool IsUtility(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.IsDamage && candidate.EstimatedDamage > 0)
                return false;

            return candidate.IsHeal
                || candidate.IsBuff
                || candidate.IsDebuff
                || candidate.IsControl
                || candidate.IsSummon
                || candidate.IsMovement
                || candidate.IsSetup;
        }

        private static AdventurerUtilityPayoffResult EvaluateHeal(AdventurerCandidate candidate)
        {
            var missingHp = MissingHp(candidate);
            if (missingHp <= 0)
                return AdventurerUtilityPayoffResult.Reject("heal target is full hp");

            var score = Math.Min(candidate.EstimatedHeal, missingHp) * 1.2d;
            return AdventurerUtilityPayoffResult.Allow(Math.Max(8d, score), "heal has missing hp payoff");
        }

        private static AdventurerUtilityPayoffResult EvaluateProtection(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var missingHp = MissingHp(candidate);
            var threatened = IsThreatened(ctx, candidate.Target);
            var lowLife = LifeRatio(candidate) <= 0.85d;
            if (missingHp <= 0 && !threatened && !lowLife)
                return AdventurerUtilityPayoffResult.Reject("protection target has no threat");

            var score = (lowLife ? 18d : 8d) + (threatened ? 10d : 0d) + Math.Min(12d, missingHp / 10d);
            return AdventurerUtilityPayoffResult.Allow(score, "protection has threat payoff");
        }

        private static AdventurerUtilityPayoffResult EvaluateSetup(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var boardPayoff = HasBoardPayoff(ctx, candidate);
            if (candidate.FollowUpScore < MinimumSetupPayoff && !boardPayoff)
                return AdventurerUtilityPayoffResult.Reject("setup has no concrete follow-up");

            var score = Math.Max(candidate.FollowUpScore, boardPayoff ? 16d : 0d);
            return AdventurerUtilityPayoffResult.Allow(score, "setup has concrete payoff");
        }

        private static AdventurerUtilityPayoffResult EvaluateSummon(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate.CastCell == null || ctx?.Fighter?.Fight == null)
                return AdventurerUtilityPayoffResult.Allow(12d, "summon payoff estimated");

            var distance = DistanceToNearestEnemy(ctx, candidate.CastCell);
            if (distance < 0)
                return AdventurerUtilityPayoffResult.Reject("summon has no enemy pressure");

            // The Osamodas has to establish its summon before the enemy reaches it.
            // Other breeds still require immediate pressure.
            if (distance > 8)
            {
                return ctx.Breed == PlayableBreedEnum.Osamodas
                    ? AdventurerUtilityPayoffResult.Allow(8d, "osamodas starts distant summon pressure")
                    : AdventurerUtilityPayoffResult.Reject("summon has no enemy pressure");
            }

            var score = 14d + Math.Max(0, 6 - distance) * 3d;
            return AdventurerUtilityPayoffResult.Allow(score, "summon creates pressure");
        }

        private static AdventurerUtilityPayoffResult EvaluateControl(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (!TargetsEnemy(ctx, candidate))
                return AdventurerUtilityPayoffResult.Reject("control needs enemy target");

            var score = 8d;
            if (candidate.TargetAP > 0)
                score += Math.Min(12d, candidate.TargetAP * 1.5d);
            if (candidate.TargetMP > 0)
                score += Math.Min(12d, candidate.TargetMP * 2d);
            if (candidate.Semantic != null && HasEnemyDebuffCapability(candidate.Semantic))
                score += 8d;

            return AdventurerUtilityPayoffResult.Allow(score, "control changes enemy turn");
        }

        private static AdventurerUtilityPayoffResult EvaluateMovement(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (candidate.FollowUpScore > 0d)
                return AdventurerUtilityPayoffResult.Allow(candidate.FollowUpScore, "movement enables follow-up");

            if (TargetsEnemy(ctx, candidate) && (actions == null || !actions.HasCurrentCellDirectDamage()))
                return AdventurerUtilityPayoffResult.Allow(16d, "movement improves enemy position");

            if (candidate.MoveCell != null && candidate.MovementCost > 0)
                return AdventurerUtilityPayoffResult.Allow(8d, "movement enables cast");

            return AdventurerUtilityPayoffResult.Reject("movement has no tactical payoff");
        }

        private static AdventurerUtilityPayoffResult EvaluateBuff(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate.Semantic == null)
                return AdventurerUtilityPayoffResult.Reject("buff has no known effect");

            if (!HasUsefulBuffCapability(candidate.Semantic))
                return AdventurerUtilityPayoffResult.Reject("buff has no useful target");

            if (candidate.Target != null && !IsFriendly(ctx, candidate.Target))
                return AdventurerUtilityPayoffResult.Reject("buff target is not an ally");

            var canUseBuff = candidate.Target == null
                || candidate.Target.AP > 0
                || candidate.Target.MP > 0
                || candidate.TargetLifePoints > 0;
            if (!canUseBuff)
                return AdventurerUtilityPayoffResult.Reject("buff target cannot use it");

            return AdventurerUtilityPayoffResult.Allow(14d, "buff target can use payoff");
        }

        private static bool HasBoardPayoff(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate?.Semantic == null)
                return false;

            if (!candidate.Semantic.HasCapability(SpellCapability.PlacesTrap)
                && !candidate.Semantic.HasCapability(SpellCapability.PlacesGlyph)
                && !candidate.Semantic.HasCapability(SpellCapability.SummonsCreature)
                && !candidate.Semantic.HasCapability(SpellCapability.CreatesDouble))
            {
                return false;
            }

            var nearestEnemy = DistanceToNearestEnemy(ctx, candidate.CastCell);
            if (nearestEnemy >= 0 && nearestEnemy <= 2)
                return true;

            // An enemy able to step into the zone before its turn ends is
            // still a concrete board payoff, not just a guess.
            return candidate.CastCell != null
                && AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, new MapPoint(candidate.CastCell), 2) > 0;
        }

        private static bool HasUsefulBuffCapability(SpellSemantic semantic)
        {
            return semantic.HasCapability(SpellCapability.BuffsAp)
                || semantic.HasCapability(SpellCapability.BuffsMp)
                || semantic.HasCapability(SpellCapability.BuffsRange)
                || semantic.HasCapability(SpellCapability.BuffsDamage)
                || semantic.HasCapability(SpellCapability.BuffsCritical)
                || semantic.HasCapability(SpellCapability.BuffsStrength)
                || semantic.HasCapability(SpellCapability.BuffsAgility)
                || semantic.HasCapability(SpellCapability.BuffsIntelligence)
                || semantic.HasCapability(SpellCapability.BuffsChance)
                || semantic.HasCapability(SpellCapability.BuffsWisdom)
                || semantic.HasCapability(SpellCapability.Invisibility)
                || semantic.HasCapability(SpellCapability.AppliesState);
        }

        private static bool HasEnemyDebuffCapability(SpellSemantic semantic)
        {
            return semantic.HasCapability(SpellCapability.DebuffsAp)
                || semantic.HasCapability(SpellCapability.DebuffsMp)
                || semantic.HasCapability(SpellCapability.DebuffsRange)
                || semantic.HasCapability(SpellCapability.DebuffsDamage)
                || semantic.HasCapability(SpellCapability.DebuffsResistance)
                || semantic.HasCapability(SpellCapability.StealsAp)
                || semantic.HasCapability(SpellCapability.StealsMp)
                || semantic.HasCapability(SpellCapability.Dispels)
                || semantic.HasCapability(SpellCapability.AppliesState)
                || semantic.HasCapability(SpellCapability.Pushes)
                || semantic.HasCapability(SpellCapability.Pulls)
                || semantic.HasCapability(SpellCapability.Attracts)
                || semantic.HasCapability(SpellCapability.Repels)
                || semantic.HasCapability(SpellCapability.SwitchesPosition);
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        private static bool TargetsEnemy(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.Target != null && ctx?.Fighter != null)
                return candidate.Target.Team != ctx.Fighter.Team;

            return candidate.Semantic != null && candidate.Semantic.TargetsEnemies;
        }

        private static bool IsFriendly(AdventurerContext ctx, FightActor target)
        {
            if (target == null || ctx?.Fighter == null)
                return true;

            return target.Team == ctx.Fighter.Team || !target.IsEnnemyWith(ctx.Fighter);
        }

        private static bool IsThreatened(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Enemies == null || target?.Cell == null)
                return false;

            return ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && enemy.Position.Point.ManhattanDistanceTo(target.Position.Point) <= 3);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return -1;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? -1 : distances.Min();
        }

        private static int MissingHp(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0;

            if (candidate.Target != null)
                return Math.Max(0, candidate.Target.MaxLifePoints - candidate.Target.LifePoints);

            return Math.Max(0, candidate.TargetMaxLifePoints - candidate.TargetLifePoints);
        }

        private static double LifeRatio(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 1d;

            if (candidate.Target != null)
                return candidate.Target.MaxLifePoints <= 0
                    ? 1d
                    : Math.Max(0d, Math.Min(1d, candidate.Target.LifePoints / (double)candidate.Target.MaxLifePoints));

            return candidate.TargetMaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, candidate.TargetLifePoints / (double)candidate.TargetMaxLifePoints));
        }
    }

    public sealed class AdventurerUtilityPayoffResult
    {
        private AdventurerUtilityPayoffResult(bool allowed, double score, string reason)
        {
            Allowed = allowed;
            Score = score;
            Reason = reason;
        }

        public bool Allowed { get; private set; }

        public double Score { get; private set; }

        public string Reason { get; private set; }

        public static AdventurerUtilityPayoffResult Allow(double score, string reason)
        {
            return new AdventurerUtilityPayoffResult(true, Math.Max(0d, score), reason);
        }

        public static AdventurerUtilityPayoffResult Reject(string reason)
        {
            return new AdventurerUtilityPayoffResult(false, 0d, reason);
        }
    }
}
