using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class BountyTurnInReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "bounty:turnin", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[BountyTurnInReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var slotIdToken = actionJson["slotId"];
                if (slotIdToken == null || !int.TryParse(slotIdToken.ToString(), out var slotId) || slotId <= 0)
                {
                    character.SendServerMessage("Erreur: contrat invalide.", Color.Red);
                    ResendBoardOrClose(character, dialog, actionJson, null, "invalid slotId");
                    return;
                }

                var slot = BountySlotManager.Instance.GetSlotById(slotId);
                var earlyBoardSent = false;
                var lifecycleResult = BountyContractLifecycle.Instance.TurnIn(character, slotId, accepted =>
                {
                    Logger.Debug("[BountyTurnInReplyParser] Deposit accepted for character {0}: {1}/{2} (completed={3})",
                        character.Id, accepted.Current, accepted.Target, accepted.Completed);
                }, completedSlot =>
                {
                    // Send the refreshed board as soon as the slot is marked
                    // completed. Rewards and persistence can be slower.
                    earlyBoardSent = BountyDialogOverlaySender.TrySendBoard(
                        character, dialog, actionJson, completedSlot);
                    Logger.Debug("[BountyTurnInReplyParser] Early board refresh after completion for character {0}: sent={1}",
                        character.Id, earlyBoardSent);
                });

                var result = lifecycleResult.TurnInResult;
                if (!lifecycleResult.Success)
                {
                    character.SendServerMessage(result?.Message ?? "Depot refuse.", Color.Red);
                }

                ResendBoardOrClose(character, dialog, actionJson, slot, lifecycleResult.Success ? "turn-in succeeded" : "turn-in failed");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyTurnInReplyParser] Exception for character {0}", character.Id);
                character.SendServerMessage("Erreur lors du depot.", Color.Red);
                dialog.Close();
            }
        }

        private static void ResendBoardOrClose(Character character, NpcDialog dialog, JObject actionJson,
            BountySlotRecord slot, string reason)
        {
            if (BountyDialogOverlaySender.TrySendBoard(character, dialog, actionJson, slot))
                return;

            Logger.Warn("[BountyTurnInReplyParser] Dialog resend failed after {0} for character {1}", reason, character?.Id);
            dialog.Close();
        }
    }
}
