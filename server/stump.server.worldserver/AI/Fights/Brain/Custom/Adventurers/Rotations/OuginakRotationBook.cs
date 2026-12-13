using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class OuginakRotationBook : BreedRotationBook
    {
        private readonly OuginakAdventurerController m_controller = new OuginakAdventurerController();

        public override string Name => "Ouginak";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayPlannerTurn(
                ctx,
                actions,
                AdventurerCombatRole.Controller,
                2,
                5,
                (current, currentActions) => m_controller.CollectIntents(current, currentActions));
        }
    }
}
