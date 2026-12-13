using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class ZobalAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int MasqueDeLIntrepide = 13386;
        private const int MasqueDeLInfatigable = 13409;
        private const int MasqueDuPleutre = 13387;
        private const int MasqueDuCouard = 13406;
        private const int MasqueDuPsychopathe = 13388;
        private const int MasqueDeLHysterique = 13414;
        // Grimace (13424) is the base profile of the Diffraction pair; 13385
        // is the alternate variant, never learned by a companion.
        private const int Diffraction = 13424;
        private const int Transe = 13399;
        // Appui (13403) is the base profile of the Pivot pair.
        private const int Pivot = 13403;
        private const int Carnavalo = 18651;
        private const int Transfiguration = 18650;

        public ZobalAdventurerPolicy()
            : base(PlayableBreedEnum.Zobal, "Zobal shield pressure policy", 3, 5, true, 12d, 10d, 5d)
        {
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (spellId != Pivot)
                return null;

            return ctx?.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderBy(enemy => ctx.Fighter != null
                    ? enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point)
                    : 0);
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return candidate != null && candidate.SpellId == Pivot;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            if (candidate.SpellId == Diffraction)
            {
                if (HasProtectionProof(candidate))
                    return false;

                reason = "diffraction needs proven net value above the best simple action";
                return true;
            }

            if (candidate.SpellId == Transe)
            {
                if (!HasProtectionProof(candidate))
                {
                    reason = "transe needs proven last-resort ally protection";
                    return true;
                }

                var evaluation = ZobalAdventurerController.EvaluateTranseProtection(
                    ctx,
                    candidate.Target,
                    hasActuallyCastableAlternative: false);
                if (!evaluation.Accepted)
                {
                    reason = evaluation.Reason;
                    return true;
                }

                return false;
            }

            if (!ZobalTacticalRules.IsAutomaticUtilityAllowed(candidate.SpellId))
            {
                reason = "zobal utility needs an explicit tactical payoff";
                return true;
            }

            if (!IsMaskSpell(candidate.SpellId))
                return false;

            if (!ctx.Fighter.HasState(98) && !ctx.Fighter.HasState(99) && !ctx.Fighter.HasState(100))
                return false;

            // The generic pool must not rotate masks by itself, but the
            // Zobal module is allowed to switch once when it proved that the
            // new mask unlocks the dominant attack.  Without this exception
            // the module proposal is rejected with the same reason as the
            // blind generated candidates and the fighter stays in a dead mask.
            if (!string.IsNullOrWhiteSpace(candidate.IntentSource)
                && candidate.MechanicPayoffScore >= 60d)
            {
                return false;
            }

            reason = "a mask is already active";
            return true;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return 0d;

            if (candidate.SpellId == MasqueDeLIntrepide)
                return ScoreMask(ctx, candidate.SpellId, NeedsLock(ctx), 72d);

            if (candidate.SpellId == MasqueDeLInfatigable)
                return ScoreMask(ctx, candidate.SpellId, TeamUnderPressure(ctx), 66d);

            if (candidate.SpellId == MasqueDuPleutre)
                return ScoreMask(ctx, candidate.SpellId, NeedsMobility(ctx), 68d);

            if (candidate.SpellId == MasqueDuCouard)
                return ScoreMask(ctx, candidate.SpellId, NearestEnemyDistance(ctx) >= 4, 68d);

            if (candidate.SpellId == MasqueDuPsychopathe)
                return ScoreMask(ctx, candidate.SpellId, NeedsBurst(ctx), 70d);

            if (candidate.SpellId == MasqueDeLHysterique)
                return ScoreMask(ctx, candidate.SpellId, NeedsBurst(ctx), 70d);

            if (candidate.SpellId == Diffraction || candidate.SpellId == Transe)
                return HasProtectionProof(candidate)
                    ? candidate.MechanicPayoffScore
                    : 0d;

            if (candidate.SpellId == Pivot)
                return AdventurerPlanner.NeedsEnemyEngagement(ctx) ? 36d : 8d;

            if (candidate.SpellId == Carnavalo)
                return HasActiveMask(ctx) ? 58d : 20d;

            if (candidate.SpellId == Transfiguration)
                return HasActiveMask(ctx) ? 42d : 0d;

            if (candidate.Semantic != null && candidate.Semantic.HasCapability(SpellCapability.BuffsShield))
                return TeamUnderPressure(ctx) ? 48d : 12d;

            return 0d;
        }

        private static bool TeamUnderPressure(AdventurerContext ctx)
        {
            return ctx?.Allies != null
                && ctx.Allies.Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0
                    && ally.LifePoints / (double)ally.MaxLifePoints <= 0.70d);
        }

        private static double ScoreMask(AdventurerContext ctx, int spellId, bool clearGain, double score)
        {
            if (ctx?.Fighter == null)
                return 0d;

            if (ctx.Fighter.HasState(98) || ctx.Fighter.HasState(99) || ctx.Fighter.HasState(100))
                return 0d;

            return clearGain ? score : 4d;
        }

        private static bool HasProtectionProof(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore > 0d
                && candidate.IntentPurpose == "zobal protection proof";
        }

        private static bool HasActiveMask(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && (ctx.Fighter.HasState(98)
                    || ctx.Fighter.HasState(99)
                    || ctx.Fighter.HasState(100));
        }

        internal static bool IsMaskSpell(int spellId)
        {
            return spellId == MasqueDeLIntrepide
                || spellId == MasqueDeLInfatigable
                || spellId == MasqueDuPleutre
                || spellId == MasqueDuCouard
                || spellId == MasqueDuPsychopathe
                || spellId == MasqueDeLHysterique;
        }

        private static bool NeedsLock(AdventurerContext ctx)
        {
            if (TeamUnderPressure(ctx))
                return true;

            return NearestEnemyDistance(ctx) <= 1;
        }

        private static bool NeedsMobility(AdventurerContext ctx)
        {
            if (ctx?.Fighter != null
                && ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.45d)
            {
                return true;
            }

            return NearestEnemyDistance(ctx) >= 4;
        }

        private static bool NeedsBurst(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints > 0.45d
                && NearestEnemyDistance(ctx) <= 2
                && !TeamUnderPressure(ctx);
        }

        private static int NearestEnemyDistance(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null || ctx.Enemies == null)
                return int.MaxValue;

            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Select(enemy => (int)enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ToArray();

            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }
    }
}
