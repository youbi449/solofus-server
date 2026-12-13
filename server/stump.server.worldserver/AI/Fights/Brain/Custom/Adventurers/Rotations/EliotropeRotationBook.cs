using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class EliotropeRotationBook : BreedRotationBook
    {
        private readonly EliotropePortalController m_controller = new EliotropePortalController();

        public override string Name => "Eliotrope";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayPlannerTurn(
                ctx,
                actions,
                AdventurerCombatRole.Controller,
                3,
                6,
                (current, currentActions) => m_controller.TryAct(current, currentActions));

            // Classify the turn while its trace is still alive: the brain
            // rebuilds the context (and the trace) every turn, so a next-round
            // classification would read an empty trace. "Placement-only"
            // turns feed the anti-spiral lock of the next turn.
            m_controller.RecordTurnOutcome(ctx);
        }
    }
}
