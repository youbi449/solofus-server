using System;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Commands.Commands
{
	public sealed class BountyCycleSimulateCommand : InGameSubCommand
	{
		public BountyCycleSimulateCommand()
		{
			base.Aliases = new string[2] { "simulate", "sim" };
			base.ParentCommandType = typeof(BountyCycleCommand);
			base.RequiredRole = RoleEnum.Administrator;
			base.Description = "Prépare un contrat spécial ou une finale pour un test réel.";
		}

		public override void Execute(GameTrigger trigger)
		{
			string value = trigger.Args.NextWord();
			string value2 = trigger.Args.NextWord();
			string value3 = trigger.Args.NextWord();
			string value4 = trigger.Args.NextWord();
			if (!Enum.TryParse<BountyCycleCategory>(value, ignoreCase: true, out var category) || !Enum.TryParse<BountyCycleRoute>(value2, ignoreCase: true, out var result) || !Enum.TryParse<BountyCycleCheckpoint>(value3, ignoreCase: true, out var result2) || (result2 != BountyCycleCheckpoint.Special && result2 != BountyCycleCheckpoint.Finale) || !BountyCycleService.IsRouteAllowed(category, result))
			{
				trigger.Reply("Usage: bountycycle simulate <Hunting|Gathering|Crafting|War> <route> <Special|Finale> [1v1|3v3]");
				return;
			}
			BountyObjectiveType? gladiatorObjective = null;
			if (result == BountyCycleRoute.WarGladiator && !string.IsNullOrWhiteSpace(value4))
			{
				if (!BountyCycleService.TryResolveGladiatorObjective(value4, out var selectedObjective))
				{
					trigger.Reply("Mode Gladiateur invalide: utilisez 1v1 ou 3v3, ou laissez vide pour afficher le choix en jeu.");
					return;
				}
				gladiatorObjective = selectedObjective;
			}
			Character character = trigger.Character;
			int subAreaId = (character.Map?.SubArea?.Id).GetValueOrDefault();
			int areaId = BountyReputationService.ResolveAreaId(subAreaId);
			BountyCycleState bountyCycleState = BountyCycleService.GetStates(character.Id, areaId).First((BountyCycleState bountyCycleState2) => bountyCycleState2.Category == category);
			BountyCycleState state = new BountyCycleState(character.Id, areaId, category, 0, null,
				BountyCycleCheckpoint.None, bountyCycleState.MasteryStars);
			BountyCycleService.Save(state);
			var normalContract = new BountySlotRecord
			{
				CharacterId = character.Id,
				SubAreaId = subAreaId,
				ObjectiveType = (int)GetSimulationObjective(category),
				Rarity = BountyRarity.Common,
				Targets = new System.Collections.Generic.List<BountyTarget>()
			};
			while (state.Step < 3)
				state = BountyCycleService.RecordNormalCompletion(character, normalContract);
			if (!BountyCycleService.TrySelectRoute(character.Id, areaId, category, result, out state))
			{
				trigger.Reply("La voie de simulation n'a pas pu être sélectionnée.");
				return;
			}
			while (state.Step < 5)
				state = BountyCycleService.RecordNormalCompletion(character, normalContract);
			if (result2 == BountyCycleCheckpoint.Finale)
			{
				var specialContract = new BountySlotRecord
				{
					CharacterId = character.Id,
					SubAreaId = subAreaId,
					ObjectiveType = (int)GetSimulationObjective(category),
					Rarity = BountyRarity.Rare,
					CycleRoute = result.ToString(),
					CycleCheckpoint = (int)BountyCycleCheckpoint.Special,
					Targets = new System.Collections.Generic.List<BountyTarget>()
				};
				state = BountyCycleService.RecordMilestoneCompletion(character, specialContract);
				while (state.Step < 9)
					state = BountyCycleService.RecordNormalCompletion(character, normalContract);
			}
			bool flag = Singleton<BountySlotManager>.Instance.EnsurePendingCycleMilestone(character, state, null, gladiatorObjective);
			BountyReputationService.SendCurrentZoneUiOverlay(character);
			character.SendServerMessage(string.Format(
				"Simulation cycle: zone={0}, catégorie={1}, étape={2}, voie={3}, checkpoint={4}, mode={5}",
				areaId, category, state.Step, result, result2, value4 ?? "-"));
			trigger.Reply(flag
				? (result == BountyCycleRoute.WarGladiator && !gladiatorObjective.HasValue
					? "Palier {0} prêt pour {1}. Ouvrez le tableau et choisissez 1v1 ou 3v3."
					: "Palier {0} prêt pour {1}. Terminez-le par le flux normal.")
				: "État préparé, mais aucun slot disponible pour générer le contrat.", result2, result);
		}

		private static BountyObjectiveType GetSimulationObjective(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Gathering:
				return BountyObjectiveType.HarvestItems;
			case BountyCycleCategory.Crafting:
				return BountyObjectiveType.CraftItems;
			case BountyCycleCategory.War:
				return BountyObjectiveType.PvpHunt;
			default:
				return BountyObjectiveType.DefeatMonsters;
			}
		}
	}
}
