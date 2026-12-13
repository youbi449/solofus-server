using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class IopBoostAdvisor : IBreedMechanicAdvisor
    {
        // Fureur (13156) is the base profile of the Colère de Iop pair; the
        // alternate variant 13124 is never learned by a companion.
        private const int Colere = 13156;

        public PlayableBreedEnum Breed => PlayableBreedEnum.Iop;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            var decision = IopBurstRuntimeAdapter.Evaluate(ctx, actions);
            var evaluation = decision?.Evaluation;
            if (evaluation == null)
                return false;

            if (evaluation.Kind == IopBurstPlanKind.ChargedColere
                && decision.Target != null
                && AdventurerMechanicExecution.TryExecuteSpell(
                    actions,
                    Colere,
                    decision.Target,
                    "advisor: iop reason=charged_spell consume delayed colere boost",
                    isDamage: true))
            {
                return true;
            }

            if (evaluation.Kind != IopBurstPlanKind.PuissanceThenBurst
                && evaluation.Kind != IopBurstPlanKind.PrecipitationThenBurst)
                return false;

            var plan = actions.FindCastPlan(evaluation.SetupSpellId, ctx.Fighter);
            if (plan == null)
                return false;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                ctx.Fighter,
                $"advisor: iop reason={evaluation.Reason} advantage={evaluation.Advantage:0.0}");
            candidate.TargetsCaster = true;
            IopBurstSetupCandidateAdapter.Apply(candidate, evaluation);
            if (actions.Execute(candidate))
                return true;

            return false;
        }

        internal static bool HasChargedColereReady(FightActor fighter)
        {
            return fighter != null && fighter.GetBuffs(buff => buff != null
                    && buff.Spell != null
                    && buff.Spell.Id == Colere
                    && buff.Delay == 0
                    && buff.Effect != null
                    && (int)buff.Effect.EffectId == 293)
                .Any();
        }

        internal static bool IsImmediateDamagePlan(AdventurerCastPlan plan)
        {
            return plan != null && plan.MovementCost == 0;
        }
    }
}
