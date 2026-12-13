using System;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public sealed class AdventurerTeamCandidateEvaluator
    {
        public AdventurerTeamSynergyEvaluation Evaluate(
            AdventurerContext context,
            double actorId,
            AdventurerCandidate candidate)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));

            if (context.TeamCoordinator == null || context.TeamSnapshot == null)
                return Apply(candidate, new AdventurerTeamSynergyEvaluation(0d, "no team adjustment"));

            var targetId = candidate.Target != null ? candidate.Target.Id : candidate.TargetId;
            var targetCellId = candidate.Target?.Cell?.Id ?? candidate.CastCell?.Id ?? (short)0;
            AdventurerTeamIntent proposal;
            if (candidate.IsDamage)
            {
                proposal = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.FocusDamage,
                    actorId,
                    actorId,
                    targetId,
                    targetCellId,
                    Math.Max(0d, candidate.EstimatedDamage),
                    "damage candidate");
            }
            else
            {
                var purpose = SupportPurpose(candidate);
                if (string.IsNullOrWhiteSpace(purpose))
                    return Apply(candidate, new AdventurerTeamSynergyEvaluation(0d, "no team adjustment"));

                proposal = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.SupportReservation,
                    actorId,
                    actorId,
                    targetId,
                    targetCellId,
                    candidate.IsHeal
                        ? Math.Max(0d, candidate.EstimatedHeal)
                        : Math.Max(1d, candidate.UtilityPayoffScore),
                    "support candidate",
                    purpose,
                    IsEmergency(candidate));
            }

            return Apply(candidate, context.TeamCoordinator.Evaluate(context.TeamSnapshot, proposal));
        }

        private static string SupportPurpose(AdventurerCandidate candidate)
        {
            if (candidate.IsHeal)
                return "heal";
            if (IsProtection(candidate.Semantic))
                return "protection";
            return candidate.IsBuff ? "buff:" + candidate.SpellId : null;
        }

        private static bool IsEmergency(AdventurerCandidate candidate)
        {
            var life = candidate.Target != null ? candidate.Target.LifePoints : candidate.TargetLifePoints;
            var maximum = candidate.Target != null ? candidate.Target.MaxLifePoints : candidate.TargetMaxLifePoints;
            return maximum > 0 && life / (double)maximum <= 0.35d;
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        private static AdventurerTeamSynergyEvaluation Apply(
            AdventurerCandidate candidate,
            AdventurerTeamSynergyEvaluation evaluation)
        {
            candidate.TeamSynergyScore = evaluation.Score;
            candidate.TeamSynergyReason = evaluation.Reason;
            return evaluation;
        }
    }
}
