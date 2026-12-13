using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class IopAdventurerPolicy : AdventurerBreedPolicy
    {
        private const double EmergencyMeleeEscapeLifeRatio = 0.30d;
        private const int Pression = 13106;
        private const int Bond = 13107;
        private const int Intimidation = 13108;
        private const int EpeeDivine = 13110;
        // Emprise (13141) is the base profile of the Duel pair (13109 is the
        // alternate variant, which BotCharacter never learns). The policy
        // branches below are reachable only with the base id.
        private const int Duel = 13141;
        private const int Precipitation = 13114;
        private const int Puissance = 13118;
        private const int Vitalite = 13120;
        // Fureur (13156) is the base profile of the Colère de Iop pair.
        private const int Colere = 13156;
        private const int Vertu = 13142;

        private static readonly HashSet<int> SelfBuffs = new HashSet<int>
        {
            Precipitation,
            Puissance,
            Vitalite,
            Vertu
        };

        public IopAdventurerPolicy()
            : base(PlayableBreedEnum.Iop, "Iop engage trade policy", 2, 5, true, 18d, 8d, 0d)
        {
        }

        public override bool ShouldHoldMeleeContact(AdventurerContext ctx, bool actionSucceeded)
        {
            if (ctx?.Fighter == null || ctx.Enemies == null)
                return false;

            var hasLivingEnemy = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Any();

            return ShouldHoldMeleeContact(
                actionSucceeded,
                hasLivingEnemy,
                LifeRatio(ctx.Fighter));
        }

        internal static bool ShouldHoldMeleeContact(
            bool actionSucceeded,
            bool hasLivingEnemy,
            double lifeRatio)
        {
            return actionSucceeded
                && hasLivingEnemy
                && lifeRatio > EmergencyMeleeEscapeLifeRatio;
        }

        public override IEnumerable<FightActor> SelectActorTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            if (ctx?.Fighter != null && SelfBuffs.Contains(spellId))
                return new[] { ctx.Fighter };

            if (ctx?.Enemies == null || semantic == null)
                return null;

            if (!semantic.IsOffensive
                && !semantic.IsControl
                && !semantic.IsDebuff
                && spellId != Duel
                && spellId != Intimidation)
            {
                return null;
            }

            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderByDescending(enemy => ScoreTarget(ctx, enemy))
                .ThenBy(enemy => enemy.Id)
                .ToList();
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            var lifeRatio = LifeRatio(ctx.Fighter);
            if (candidate.SpellId == Vitalite && lifeRatio > 0.45d)
            {
                reason = "vitality reserved for low health";
                return true;
            }

            if (candidate.SpellId == Puissance || candidate.SpellId == Precipitation)
            {
                var decision = IopBurstRuntimeAdapter.Evaluate(ctx);
                var evaluation = decision?.Evaluation;
                if (evaluation == null || evaluation.SetupSpellId != candidate.SpellId)
                {
                    reason = evaluation?.Reason ?? "iop burst evaluation missing";
                    return true;
                }

                candidate.TargetsCaster = candidate.Target == ctx.Fighter;
                IopBurstSetupCandidateAdapter.Apply(candidate, evaluation);
                if (!IopBurstSetupCandidateAdapter.IsVerified(ctx, candidate))
                {
                    reason = "iop boost has no proven burst advantage";
                    return true;
                }
            }

            if (candidate.SpellId == Duel
                && (lifeRatio <= 0.80d
                    || lifeRatio > 0.95d
                    || candidate.Target == null
                    || candidate.Target.AP + candidate.Target.MP < 8
                    || Distance(ctx.Fighter, candidate.Target) != 1))
            {
                reason = "duel needs an adjacent dangerous target and a safe health window";
                return true;
            }

            if (candidate.SpellId == Bond && candidate.IsDamage)
            {
                reason = "bond is positioning, not direct damage";
                return true;
            }

            return false;
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Iop
                && candidate?.Target != null
                && candidate.Target.IsAlive();
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return 0d;

            var lifeRatio = LifeRatio(ctx.Fighter);
            var distance = candidate.Target != null ? Distance(ctx.Fighter, candidate.Target) : int.MaxValue;
            var score = 0d;

            if (candidate.SpellId == Vitalite)
                score += lifeRatio <= 0.45d ? 220d : -200d;

            if (candidate.SpellId == Duel)
                score += distance == 1 && candidate.Target.AP + candidate.Target.MP >= 8 ? 115d : -120d;

            if (candidate.SpellId == Intimidation)
            {
                if (distance == 1 && lifeRatio <= 0.80d)
                    score += 130d;
                else if (distance == 1)
                    score += 24d;
            }

            if (candidate.SpellId == EpeeDivine)
                score += 110d;

            if (candidate.SpellId == Pression)
                score += candidate.TargetMaxLifePoints >= 1000 ? 34d : 12d;

            if (candidate.SpellId == Colere)
                score += candidate.TargetLifePoints >= Math.Max(1, candidate.EstimatedDamage) ? 95d : 30d;

            if (candidate.SpellId == Bond)
                score += AdventurerPlanner.NeedsEnemyEngagement(ctx) ? 85d : 22d;

            candidate.UtilityPayoffReason = Reason(candidate, lifeRatio, distance);
            return score;
        }

        private static string Reason(AdventurerCandidate candidate, double lifeRatio, int distance)
        {
            switch (candidate.SpellId)
            {
                case Vitalite:
                    return lifeRatio <= 0.45d ? "survival" : "unused_survival";
                case Puissance:
                    return "boost";
                case Precipitation:
                    return "burst_setup";
                case Duel:
                    return "pm_control";
                case Intimidation:
                    return distance == 1 ? "push" : "fallback_damage";
                case EpeeDivine:
                    return "divine_damage_buff";
                case Pression:
                    return "erosion";
                case Colere:
                    return "charge_spell";
                case Bond:
                    return "engage";
                default:
                    return candidate.IsDamage ? "fallback_damage" : "iop_utility";
            }
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : actor.LifePoints / (double)actor.MaxLifePoints;
        }

        private static int Distance(FightActor first, FightActor second)
        {
            return first?.Position == null || second?.Position == null
                ? int.MaxValue
                : (int)first.Position.Point.ManhattanDistanceTo(second.Position.Point);
        }

        private static double ScoreTarget(AdventurerContext ctx, FightActor enemy)
        {
            if (ctx?.Fighter == null || enemy == null)
                return 0d;

            var score = (double)(Math.Max(0, enemy.AP) + Math.Max(0, enemy.MP) + enemy.Level);
            score += Math.Max(0, 8 - Distance(ctx.Fighter, enemy)) * 4d;
            if (enemy.MaxLifePoints > 0)
                score += (1d - enemy.LifePoints / (double)enemy.MaxLifePoints) * 30d;
            return score;
        }
    }
}
