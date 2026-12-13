using System;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public sealed class AdventurerTeamOutcomePublisher
    {
        public void PublishSuccessfulCandidate(
            AdventurerContext context,
            double actorId,
            AdventurerCandidate candidate)
        {
            if (context?.TeamCoordinator == null || candidate == null)
                return;

            var targetId = candidate.Target != null ? candidate.Target.Id : candidate.TargetId;
            var targetCellId = candidate.Target?.Cell?.Id ?? candidate.CastCell?.Id ?? (short)0;

            AdventurerTeamIntent intent = null;
            if (candidate.IsHeal)
            {
                intent = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.SupportReservation,
                    actorId,
                    0d,
                    targetId,
                    targetCellId,
                    Math.Max(0d, candidate.EstimatedHeal),
                    "successful heal reserved for team",
                    "heal");
            }
            else if (IsProtection(candidate.Semantic))
            {
                intent = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.SupportReservation,
                    actorId,
                    0d,
                    targetId,
                    targetCellId,
                    Math.Max(1d, candidate.UtilityPayoffScore),
                    "successful protection reserved for team",
                    "protection");
            }
            else if (candidate.IsBuff)
            {
                intent = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.SupportReservation,
                    actorId,
                    0d,
                    targetId,
                    targetCellId,
                    Math.Max(1d, candidate.UtilityPayoffScore),
                    "successful buff reserved for team",
                    "buff:" + candidate.SpellId);
            }
            else if (candidate.IsDamage && Math.Abs(targetId) > double.Epsilon)
            {
                // Adversary actor ids are negative (summons included): the
                // old "targetId > 0" check silently disabled the focus
                // consensus for every real enemy target.
                intent = new AdventurerTeamIntent(
                    AdventurerTeamIntentKind.FocusDamage,
                    actorId,
                    0d,
                    targetId,
                    targetCellId,
                    Math.Max(0d, candidate.EstimatedDamage),
                    "continue damage on shared target");
            }

            if (intent == null)
                return;

            context.TeamCoordinator.Publish(intent);
            context.Trace?.Info(
                "TeamSynergy",
                $"published kind={intent.Kind} target={intent.TargetId} value={intent.ExpectedValue:0.0} reason={intent.Reason}");
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }
    }
}
