using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Commands.Commands
{
	public sealed class BountyCycleInspectCommand : InGameSubCommand
	{
		public BountyCycleInspectCommand()
		{
			base.Aliases = new string[2] { "inspect", "show" };
			base.ParentCommandType = typeof(BountyCycleCommand);
			base.RequiredRole = RoleEnum.Administrator;
			base.Description = "Affiche les quatre cycles de la zone actuelle.";
		}

		public override void Execute(GameTrigger trigger)
		{
			Character character = trigger.Character;
			int areaId = BountyReputationService.ResolveAreaId((character.Map?.SubArea?.Id).GetValueOrDefault());
			foreach (BountyCycleState state in BountyCycleService.GetStates(character.Id, areaId))
			{
				trigger.Reply("{0}: {1}/10, voie={2}, attente={3}, étoiles={4}", BountyCycleService.GetCategoryLabel(state.Category), state.Step, state.Route?.ToString() ?? "aucune", state.PendingCheckpoint, state.MasteryStars);
			}
		}
	}
}
