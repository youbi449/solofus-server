using System;
using System.Drawing;
using System.Linq;
using NLog;
using Newtonsoft.Json.Linq;
using Stump.Core.Reflection;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
	public sealed class BountyCycleReplyParser : IReplyParser
	{
		private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

		public bool CanParse(JObject actionJson)
		{
			string a = actionJson?["type"]?.ToString();
			return string.Equals(a, "bounty:cycle:select", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(a, "bounty:cycle:later", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(a, "bounty:cycle:open", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(a, "bounty:cycle:gladiator-mode", StringComparison.OrdinalIgnoreCase);
		}

		public void Execute(Character character, NpcDialog dialog, JObject actionJson)
		{
			if (character == null || dialog == null || actionJson == null)
			{
				return;
			}
			string a = actionJson["type"]?.ToString();
			int subAreaId = (character.Map?.SubArea?.Id).GetValueOrDefault();
			int areaId = BountyReputationService.ResolveAreaId(subAreaId);
			if (string.Equals(a, "bounty:cycle:later", StringComparison.OrdinalIgnoreCase))
			{
				BountyCycleState pendingChoice = BountyCycleService.GetStates(character.Id, areaId)
					.FirstOrDefault(state => !state.Route.HasValue && state.PendingCheckpoint == BountyCycleCheckpoint.Choice);
				if (pendingChoice != null)
				{
					BountyCycleService.Save(pendingChoice.With(pendingCheckpoint: BountyCycleCheckpoint.ChoiceDeferred));
					Logger.Info("[BountyCycleReplyParser] Route choice deferred: Character={0}, Area={1}, Category={2}, Step={3}",
						character.Id, areaId, pendingChoice.Category, pendingChoice.Step);
				}
				dialog.Close();
				return;
			}
			if (string.Equals(a, "bounty:cycle:open", StringComparison.OrdinalIgnoreCase))
			{
				if (!Enum.TryParse(actionJson["category"]?.ToString(), true, out BountyCycleCategory openCategory))
					return;
				BountyCycleState state = BountyCycleService.GetStates(character.Id, areaId)
					.FirstOrDefault(item => item.Category == openCategory && !item.Route.HasValue &&
						(item.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
						 item.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred));
				var choicePacket = BountyBoardDialogBuilder.BuildCycleChoiceDialog(character, dialog.Npc, state);
				if (!BountyDialogOverlaySender.TrySend(character, dialog, choicePacket))
					dialog.Close();
				return;
			}
			if (string.Equals(a, "bounty:cycle:gladiator-mode", StringComparison.OrdinalIgnoreCase))
			{
				if (!BountyCycleService.TryResolveGladiatorObjective(actionJson["mode"]?.ToString(), out var objective))
				{
					character.SendServerMessage("Mode Kolizéum invalide.", Color.Red);
					dialog.Close();
					return;
				}
				BountyCycleState state = BountyCycleService.GetStates(character.Id, areaId)
					.FirstOrDefault(item => item.Route == BountyCycleRoute.WarGladiator &&
						(item.PendingCheckpoint == BountyCycleCheckpoint.Special ||
						 item.PendingCheckpoint == BountyCycleCheckpoint.Finale));
				bool generated = Singleton<BountySlotManager>.Instance.EnsurePendingCycleMilestone(character, state, null, objective);
				Logger.Info("[BountyCycleReplyParser] Gladiator mode selected: Character={0}, Area={1}, Category=War, Step={2}, Route=WarGladiator, Mode={3}, Generated={4}",
					character.Id, areaId, state?.Step, actionJson["mode"], generated);
				BountyReputationService.SendCurrentZoneUiOverlay(character);
				var gladiatorPacket = BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);
				if (!BountyDialogOverlaySender.TrySend(character, dialog, gladiatorPacket))
					dialog.Close();
				return;
			}
			if (!Enum.TryParse<BountyCycleCategory>(actionJson["category"]?.ToString(), ignoreCase: true, out var result) || !Enum.TryParse<BountyCycleRoute>(actionJson["route"]?.ToString(), ignoreCase: true, out var result2))
			{
				character.SendServerMessage("Voie de cycle invalide.", Color.Red);
				dialog.Close();
				return;
			}
			if (!BountyCycleService.TrySelectRoute(character.Id, areaId, result, result2, out var selected))
			{
				character.SendServerMessage("Cette voie ne peut plus être choisie.", Color.Red);
				dialog.Close();
				return;
			}
			Logger.Info("[BountyCycleReplyParser] Route selected: Character={0}, Area={1}, Category={2}, Step={3}, Route={4}, Checkpoint={5}",
				character.Id, areaId, result, selected.Step, result2, selected.PendingCheckpoint);
			Singleton<BountySlotManager>.Instance.EnsurePendingCycleMilestone(character, selected);
			BountyReputationService.SendCurrentZoneUiOverlay(character);
			NpcDialogOverlayPacket packet = BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);
			if (!BountyDialogOverlaySender.TrySend(character, dialog, packet))
			{
				dialog.Close();
			}
		}
	}
}
