using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class EnutrofAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int SacAnime = 13328;
        private const int CoffreRegenerant = 13354;
        private const int SacrificeRadius = 2;

        public EnutrofAdventurerPolicy()
            : base(PlayableBreedEnum.Enutrof, "Enutrof ranged control policy", 5, 8, false, 10d, 18d, 2d)
        {
        }

        internal static bool ShouldPrioritizeSurvivalSummon(double lifeRatio, bool isSummon)
        {
            return isSummon && lifeRatio <= 0.35d;
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (spellId != SacAnime || ctx?.Fighter?.Fight?.Map == null || ctx.Fighter.Cell == null)
                return null;

            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic?.Range > 0 ? semantic.Range : 3, 8));
            var minRange = Math.Max(0, semantic?.MinRange ?? 0);

            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell))
                .Where(cell =>
                {
                    var distance = (int)origin.ManhattanDistanceTo(new MapPoint(cell));
                    return distance >= minRange && distance <= maxRange;
                })
                .OrderByDescending(cell => CountSacrificeAllies(ctx, cell))
                .ThenBy(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToList();
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            var isSurvivalSummon = candidate.IsSummon
                || candidate.SpellId == SacAnime
                || candidate.SpellId == CoffreRegenerant;
            if (isSurvivalSummon && ctx?.Fighter != null)
            {
                var lifeRatio = ctx.Fighter.MaxLifePoints <= 0
                    ? 1d
                    : ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints;
                if (ShouldPrioritizeSurvivalSummon(lifeRatio, isSurvivalSummon))
                {
                    candidate.MechanicPriority = AdventurerCandidatePriority.Emergency;
                    candidate.Priority = AdventurerCandidatePriority.Emergency;
                    return 80d;
                }
            }

            if (candidate.SpellId == SacAnime && candidate.CastCell != null)
            {
                var allyCount = CountSacrificeAllies(ctx, candidate.CastCell);
                var bestAllyCount = MaxSacrificeAllies(ctx, candidate.Semantic);
                if (bestAllyCount > allyCount)
                    return -200d * (bestAllyCount - allyCount);

                return allyCount * 80d + Math.Min(20, DistanceToNearestEnemy(ctx, candidate.CastCell)) * 2d;
            }

            // The Enutrof is a controller, but it must still attack when no useful
            // sacrifice/control is available: give direct damage a competitive
            // fallback score instead of 0 so it does not just spam control spells.
            if (candidate.IsDamage && candidate.EstimatedDamage > 0)
            {
                var targetLife = candidate.TargetLifePoints > 0
                    ? candidate.TargetLifePoints
                    : candidate.EstimatedDamage;
                return Math.Min(candidate.EstimatedDamage, targetLife) * 0.6d + 10d
                    + ScoreWithdrawalStateCombo(ctx, candidate);
            }

            return ScoreDefensiveSpell(ctx, candidate);
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            if (TryRejectCandidate(ctx, candidate, out reason))
                return true;

            if (candidate != null
                && candidate.IsDamage
                && ctx?.Fighter != null
                && candidate.Target != null)
            {
                var stateId = EnutrofTacticalEvaluator.GetStateIdForStateSpell(candidate.SpellId);
                var withdrawalSpellId = EnutrofTacticalEvaluator
                    .GetWithdrawalSpellForStateSpell(candidate.SpellId);
                if (stateId > 0
                    && withdrawalSpellId > 0
                    && candidate.Target.HasState(stateId)
                    && ctx.Fighter.GetSpell(withdrawalSpellId) != null
                    && (actions == null
                        || actions.CanCastOnCellFromCurrentCell(
                            withdrawalSpellId,
                            candidate.Target.Cell)))
                {
                    reason = "enutrof spends the 2.73 state before refreshing it";
                    return true;
                }
            }

            reason = null;
            return false;
        }

        private static bool WaitsForWithdrawalState(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate?.Target == null)
                return false;

            var stateId = EnutrofTacticalEvaluator.GetWithdrawalStateId(candidate.SpellId);
            var stateSpellId = EnutrofTacticalEvaluator.GetStateSpellBeforeWithdrawal(candidate.SpellId);
            return stateId > 0
                && stateSpellId > 0
                && ctx.Fighter.GetSpell(stateSpellId) != null
                && !candidate.Target.HasState(stateId);
        }

        private static double ScoreWithdrawalStateCombo(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate?.Target == null)
                return 0d;

            return EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                candidate.SpellId,
                ctx.Fighter.Spells != null
                    ? ctx.Fighter.Spells.Keys
                    : Enumerable.Empty<int>(),
                candidate.Target.GetStates()
                    .Where(buff => buff?.State != null)
                    .Select(buff => buff.State.Id));
        }

        /// <summary>
        /// The class contract ("contrôle, protection ou soin selon le besoin")
        /// needs a real defensive option: whatever protection or heal spell the
        /// companion kit actually owns is scored against pressure and missing
        /// health instead of falling back to the flat generic value.
        /// </summary>
        private static double ScoreDefensiveSpell(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null || candidate.IsDamage)
                return 0d;

            if (!candidate.IsHeal && !IsProtection(candidate.Semantic))
                return 0d;

            var fighter = ctx?.Fighter;
            if (fighter == null)
                return 0d;

            var target = candidate.Target ?? fighter;
            var missingHp = target.MaxLifePoints > 0
                ? Math.Max(0, target.MaxLifePoints - target.LifePoints)
                : 0;
            var lifeRatio = target.MaxLifePoints <= 0
                ? 1d
                : target.LifePoints / (double)target.MaxLifePoints;

            var score = 0d;
            if (target == fighter)
            {
                score += IsThreatened(ctx, fighter) ? 42d : 6d;
                score += lifeRatio <= 0.50d ? 40d : 0d;
            }
            else
            {
                score += Math.Min(60d, missingHp * 0.15d);
                score += lifeRatio <= 0.50d ? 26d : 0d;
            }

            return score;
        }

        private static bool IsThreatened(AdventurerContext ctx, FightActor fighter)
        {
            if (ctx?.Enemies == null || fighter?.Position == null)
                return false;

            return ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && enemy.Position.Point.ManhattanDistanceTo(fighter.Position.Point)
                    <= Math.Max(0, enemy.MP) + 3);
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx == null || candidate == null || !candidate.IsDamage)
                return false;

            if (WaitsForWithdrawalState(ctx, candidate))
            {
                reason = "enutrof withdrawal waits for its 2.73 state combo";
                return true;
            }

            var dominantSpells = new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(ctx));

            var isOffDominantElement = DominantElementOffensePolicy.IsOffDominantElementDamage(
                ctx,
                candidate,
                dominantSpells);
            if (ctx.DominantElement == AdventurerElement.Air)
            {
                var evaluation = EnutrofTacticalEvaluator.Evaluate(
                    new EnutrofTacticalSnapshot
                    {
                        Level = ctx.Fighter?.Master?.Level ?? 0,
                        DominantElement = ctx.DominantElement,
                        LearnedSpellIds = ctx.Fighter?.Spells?.Keys.ToArray() ?? new int[0]
                    },
                    new EnutrofTacticalProposal
                    {
                        SpellId = candidate.SpellId,
                        IsDominantElementDamage = !isOffDominantElement,
                        IsLethal = candidate.MechanicLethal
                            || candidate.TargetLifePoints > 0
                            && candidate.EstimatedDamage >= candidate.TargetLifePoints
                    });
                if (evaluation.AllowOffElementFallback)
                    candidate.AllowOffDominantElement = true;

                if (!evaluation.Accepted)
                {
                    reason = evaluation.Reason;
                    return true;
                }

                return false;
            }

            // Hybrid damage/control spells such as Pelle Fantomatique can look
            // like setup to the planner. Reject them here before they displace
            // the real Water or Earth attack and fail later at execution time.
            if (!isOffDominantElement)
            {
                return false;
            }

            reason = "enutrof off-element damage rejected";
            return true;
        }

        private static int CountSacrificeAllies(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return 0;

            var point = new MapPoint(cell);
            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Count(ally => point.ManhattanDistanceTo(ally.Position.Point) <= SacrificeRadius);
        }

        private static int MaxSacrificeAllies(AdventurerContext ctx, SpellSemantic semantic)
        {
            if (ctx?.Fighter?.Fight?.Map == null || ctx.Fighter.Cell == null)
                return 0;

            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic?.Range > 0 ? semantic.Range : 3, 8));
            var minRange = Math.Max(0, semantic?.MinRange ?? 0);

            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell))
                .Where(cell =>
                {
                    var distance = (int)origin.ManhattanDistanceTo(new MapPoint(cell));
                    return distance >= minRange && distance <= maxRange;
                })
                .Select(cell => CountSacrificeAllies(ctx, cell))
                .DefaultIfEmpty(0)
                .Max();
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToList();

            return distances.Count == 0 ? int.MaxValue : distances.Min();
        }
    }
}
