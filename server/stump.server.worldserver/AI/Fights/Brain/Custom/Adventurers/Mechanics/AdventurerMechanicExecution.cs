using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class AdventurerMechanicExecution
    {
        public static bool TryExecuteSpell(
            AdventurerActions actions,
            int spellId,
            FightActor target,
            string reason,
            bool isDamage = false,
            bool allowOffDominantElement = false)
        {
            var plan = actions.FindCastPlan(spellId, target);
            if (plan == null)
                return false;

            return actions.Execute(ToCandidate(actions, plan, target, reason, isDamage, allowOffDominantElement));
        }

        public static bool TryExecuteSelf(
            AdventurerActions actions,
            AdventurerContext ctx,
            int spellId,
            string reason,
            double followUpScore = 0d,
            bool isDamage = false)
        {
            var plan = actions.FindCastPlan(spellId, ctx?.Fighter);
            if (plan == null)
                return false;

            var candidate = ToCandidate(actions, plan, ctx?.Fighter, reason, isDamage);
            candidate.FollowUpScore = followUpScore;
            return actions.Execute(candidate);
        }

        public static bool TryExecuteOnCell(
            AdventurerActions actions,
            int spellId,
            Cell cell,
            string reason,
            bool isDamage = false,
            bool allowOffDominantElement = false)
        {
            var plan = actions.FindCastPlanOnCell(spellId, cell);
            if (plan == null)
                return false;

            return actions.Execute(ToCandidate(actions, plan, null, reason, isDamage, allowOffDominantElement));
        }

        public static AdventurerCandidate ToCandidate(
            AdventurerActions actions,
            AdventurerCastPlan plan,
            FightActor target,
            string reason,
            bool isDamage = false,
            bool allowOffDominantElement = false)
        {
            var candidate = ToCandidate(plan, target, reason, isDamage, allowOffDominantElement);
            actions?.PopulateCandidateFacts(candidate);
            candidate.IsSummon |= candidate.Semantic != null
                && (candidate.Semantic.IsSummon
                    || candidate.Semantic.HasCapability(SpellCapability.SummonsCreature));
            return candidate;
        }

        public static AdventurerCandidate ToCandidate(
            AdventurerCastPlan plan,
            FightActor target,
            string reason,
            bool isDamage = false,
            bool allowOffDominantElement = false)
        {
            return new AdventurerCandidate
            {
                SpellId = plan.SpellId,
                Target = target,
                CastCell = plan.CastCell,
                MoveCell = plan.MoveCell,
                MovementCost = plan.MovementCost,
                IsDamage = isDamage,
                AllowOffDominantElement = allowOffDominantElement,
                Reason = reason
            };
        }
    }
}
