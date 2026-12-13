using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class PandawaRotationBook : BreedRotationBook
    {
        private readonly PandawaAdventurerController m_controller = new PandawaAdventurerController();

        public override string Name => "Pandawa";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayPlannerTurn(
                ctx,
                actions,
                AdventurerCombatRole.Controller,
                1,
                4,
                (current, currentActions) => m_controller.PlayTurn(current, currentActions));
        }
    }
}
