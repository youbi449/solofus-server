using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parser for "bounty:accept" action type - accepts a bounty contract from the board
    /// ActionJson format: {"type":"bounty:accept", "slotId": 123}
    /// 
    /// IMPORTANT: All IDs must be < 32768 to avoid signed VarShort overflow in client protocol
    /// </summary>
    public sealed class BountyAcceptReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "bounty:accept", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[BountyAcceptReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var slotIdToken = actionJson["slotId"];
                if (slotIdToken == null)
                {
                    Logger.Error("[BountyAcceptReplyParser] Missing slotId for character {0}", character.Id);
                    BountySlotManager.Instance.DropCachedSlots(character.Id);
                    character.SendServerMessage("Ce contrat n'est plus disponible. Le tableau a été actualisé.", System.Drawing.Color.Red);
                    ResendBoardOrClose(character, dialog, actionJson, null, "missing slotId");
                    return;
                }

                if (!int.TryParse(slotIdToken.ToString(), out var slotId) || slotId <= 0)
                {
                    Logger.Error("[BountyAcceptReplyParser] Invalid slotId '{0}' for character {1}", slotIdToken, character.Id);
                    BountySlotManager.Instance.DropCachedSlots(character.Id);
                    character.SendServerMessage("Ce contrat n'est plus disponible. Le tableau a été actualisé.", System.Drawing.Color.Red);
                    ResendBoardOrClose(character, dialog, actionJson, null, "invalid slotId");
                    return;
                }

                var slot = BountySlotManager.Instance.GetSlotById(slotId);
                if (slot == null || slot.CharacterId != character.Id)
                {
                    Logger.Error("[BountyAcceptReplyParser] Slot {0} not found or not owned by character {1}", slotId, character.Id);
                    BountySlotManager.Instance.DropCachedSlots(character.Id);
                    character.SendServerMessage("Ce contrat n'est plus disponible. Le tableau a été actualisé.", System.Drawing.Color.Red);
                    ResendBoardOrClose(character, dialog, actionJson, null, "slot not found or not owned");
                    return;
                }

                if (BountySlotManager.Instance.IsContractAcceptanceBlockedByRouteChoice(character, slot))
                {
                    character.SendServerMessage(
                        "Progression en attente : retournez voir le recruteur pour choisir votre voie.",
                        System.Drawing.Color.Goldenrod);
                    ResendBoardOrClose(character, dialog, actionJson, slot, "route choice pending");
                    return;
                }

                var activeContracts = BountySlotManager.Instance.GetActiveContracts(character);
                var activeContractCount = BountySlotManager.CountActiveContractsForContractZone(activeContracts, slot);
                var reputationRank = BountyReputationService.GetRank(character, slot.SubAreaId);
                var activeContractLimit = BountySlotManager.GetActiveContractLimit(reputationRank);
                if (!BountySlotManager.CanAcceptActiveContractCount(activeContractCount, reputationRank))
                {
                    character.SendServerMessage(
                        $"Vous avez déjà {activeContractLimit} contrats de prime actifs dans cette zone. Terminez ou abandonnez une prime de cette zone avant d'en accepter une autre.",
                        System.Drawing.Color.Red);
                    Logger.Warn("[BountyAcceptReplyParser] Character {0} already has {1} active bounty contracts in zone {2}",
                        character.Name, activeContractCount, slot.SubAreaId);
                    ResendBoardOrClose(character, dialog, actionJson, slot, "active contract limit");
                    return;
                }

                // Accept the contract
                var success = BountyContractLifecycle.Instance.Accept(character, slotId).Success;

                if (success)
                {
                    var contractName = slot?.DisplayName ?? "Contrat de prime";

                    Logger.Info("[BountyAcceptReplyParser] Character {0} accepted bounty contract: {1}",
                        character.Name, contractName);

                    // BountySlotManager.AcceptContract sends the official quest packets through BountyQuestBridge.
                    // Keep acceptance silent here so the client displays it as a real quest instead of a custom chat line.
                }
                else
                {
                    Logger.Warn("[BountyAcceptReplyParser] Failed to accept contract {0} for character {1}", 
                        slotId, character.Name);
                    character.SendServerMessage(
                        "Impossible d'accepter ce contrat. Il a peut-etre expire.",
                        System.Drawing.Color.Red);
                }

                ResendBoardOrClose(character, dialog, actionJson, slot, success ? "accept succeeded" : "accept failed");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyAcceptReplyParser] Exception for character {0}", character.Id);
                character.SendServerMessage("Erreur lors de l'acceptation du contrat.", System.Drawing.Color.Red);
                dialog.Close();
            }
        }

        private static void ResendBoardOrClose(Character character, NpcDialog dialog, JObject actionJson,
            BountySlotRecord slot, string reason)
        {
            if (BountyDialogOverlaySender.TrySendBoard(character, dialog, actionJson, slot))
                return;

            Logger.Warn("[BountyAcceptReplyParser] Dialog resend failed after {0} for character {1}", reason, character?.Id);
            dialog.Close();
        }
    }

    public sealed class BountyProgressReplyParser : IReplyParser
    {
        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "bounty:progress", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
                return;

            if (!BountyDialogOverlaySender.TrySendBoard(character, dialog, actionJson, null))
                dialog.Close();
        }
    }
}
