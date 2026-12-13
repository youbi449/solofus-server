using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class ZobalRotationBook : BreedRotationBook
    {
        private readonly ZobalAdventurerController m_controller = new ZobalAdventurerController();

        public override string Name => "Zobal";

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
