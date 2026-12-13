using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Commands.Commands
{
	public sealed class BountyCycleChoiceCommand : InGameSubCommand
	{
		public BountyCycleChoiceCommand()
		{
			base.Aliases = new string[2] { "choice", "choose" };
			base.ParentCommandType = typeof(BountyCycleCommand);
			base.RequiredRole = RoleEnum.Administrator;
			base.Description = "Prépare le choix de voie d'une catégorie pour un test réel.";
		}

		public override void Execute(GameTrigger trigger)
		{
			string value = trigger.Args.NextWord();
			if (!Enum.TryParse<BountyCycleCategory>(value, ignoreCase: true, out var category))
			{
				trigger.Reply("Usage: bountycycle choice <Hunting|Gathering|Crafting|War>");
				return;
			}
			Character character = trigger.Character;
			int areaId = BountyReputationService.ResolveAreaId((character.Map?.SubArea?.Id).GetValueOrDefault());
			BountyCycleState bountyCycleState = BountyCycleService.GetStates(character.Id, areaId).First((BountyCycleState bountyCycleState2) => bountyCycleState2.Category == category);
			BountyCycleState state = new BountyCycleState(character.Id, areaId, category, 3, null, BountyCycleCheckpoint.Choice, bountyCycleState.MasteryStars);
			BountyCycleService.Save(state);
			BountyReputationService.SendCurrentZoneUiOverlay(character);
			trigger.Reply("Choix de voie prêt pour {0}. Ouvrez le tableau de la zone.", category);
		}
	}
}
