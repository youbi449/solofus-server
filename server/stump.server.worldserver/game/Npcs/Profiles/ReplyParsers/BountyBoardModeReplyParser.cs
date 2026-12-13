using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class BountyBoardModeReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "bounty:ambush:set", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "bounty:campaign:replay", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "bounty:board:mode", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "bounty:board:menu", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[BountyBoardModeReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            var type = actionJson["type"]?.ToString();
            if (string.Equals(type, "bounty:ambush:set", StringComparison.OrdinalIgnoreCase))
            {
                var areaId = (int?)actionJson["areaId"] ?? 0;
                var enabled = (bool?)actionJson["enabled"] ?? false;
                if (BountyBoardDialogBuilder.IsBountyBoard(dialog.Npc))
                    character.BountyAmbush?.SetEnabled(areaId, enabled);
                var updated = BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, BountyBoardMode.PvP);
                if (!BountyDialogOverlaySender.TrySend(character, dialog, updated)) dialog.Close();
                return;
            }

            if (string.Equals(type, "bounty:board:menu", StringComparison.OrdinalIgnoreCase))
            {
                var menuPacket = BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);
                if (BountyDialogOverlaySender.TrySend(character, dialog, menuPacket))
                    return;

                Logger.Warn("[BountyBoardModeReplyParser] Menu resend failed for character {0}", character.Id);
                dialog.Close();
                return;
            }

            if (string.Equals(type, "bounty:campaign:replay", StringComparison.OrdinalIgnoreCase))
            {
                if (!BountySlotManager.Instance.ReplayHuntingCampaign(character, character.Map?.SubArea?.Id ?? 0))
                    character.SendServerMessage("Cette campagne ne peut pas être relancée pour le moment.");
                var campaignPacket = BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, BountyBoardMode.Hunting);
                if (!BountyDialogOverlaySender.TrySend(character, dialog, campaignPacket))
                    dialog.Close();
                return;
            }

            if (!TryReadMode(actionJson, out var mode))
            {
                character.SendServerMessage("Type de mandat invalide.", System.Drawing.Color.Red);
                dialog.Close();
                return;
            }

            var packet = BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, mode);
            if (BountyDialogOverlaySender.TrySend(character, dialog, packet))
                return;

            Logger.Warn("[BountyBoardModeReplyParser] Dialog resend failed for character {0} mode={1}", character.Id, mode);
            dialog.Close();
        }

        private static bool TryReadMode(JObject actionJson, out BountyBoardMode mode)
        {
            mode = BountyBoardMode.Mixed;
            var rawMode = actionJson?["mode"]?.ToString();
            if (string.IsNullOrWhiteSpace(rawMode))
                return false;

            return Enum.TryParse(rawMode, true, out mode) && Enum.IsDefined(typeof(BountyBoardMode), mode);
        }
    }
}
