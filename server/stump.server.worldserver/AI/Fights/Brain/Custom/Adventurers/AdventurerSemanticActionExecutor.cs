using System;
using System.Collections.Generic;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public static class AdventurerSemanticActionExecutor
    {
        public static bool TryExecute(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            string reason,
            Func<AdventurerCandidate, bool> filter = null)
        {
            if (ctx?.Fighter == null || actions == null || ctx.Fighter.AP <= 0)
                return false;

            var policy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var dominantSpells = new HashSet<int>(
                Mechanics.BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var candidate = new AdventurerPlanner().ChooseResidualSemanticAction(
                ctx,
                actions,
                role,
                entry => IsElementallySafe(
                        entry,
                        ctx,
                        dominantSpells)
                    && (filter == null || filter(entry)),
                policy);
            if (candidate == null)
                return false;

            candidate.Reason = reason ?? "semantic residual action";
            ctx.Trace.Info(
                "Semantic",
                $"spell#{candidate.SpellId} damage={candidate.IsDamage} heal={candidate.IsHeal} "
                + $"buff={candidate.IsBuff} debuff={candidate.IsDebuff} control={candidate.IsControl} "
                + $"summon={candidate.IsSummon} movement={candidate.IsMovement} setup={candidate.IsSetup}");
            return actions.Execute(candidate);
        }

        internal static bool IsElementallySafe(
            AdventurerCandidate candidate,
            AdventurerContext context,
            ICollection<int> dominantSpellIds)
        {
            if (candidate == null || !candidate.IsDamage)
                return true;

            if (!DominantElementOffensePolicy.IsOffDominantElementDamage(
                context,
                candidate,
                dominantSpellIds))
            {
                return true;
            }

            return false;
        }

        internal static bool IsElementallySafe(
            AdventurerCandidate candidate,
            AdventurerElement dominantElement,
            ICollection<int> dominantSpellIds)
        {
            if (candidate == null || !candidate.IsDamage)
                return true;

            if (!DominantElementOffensePolicy.IsOffDominantElementDamage(
                dominantElement,
                dominantSpellIds,
                candidate.SpellId,
                candidate.Semantic))
            {
                return true;
            }

            return false;
        }
    }
}
