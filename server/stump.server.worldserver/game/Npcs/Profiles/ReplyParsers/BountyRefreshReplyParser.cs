using System;
using System.Drawing;
using System.Globalization;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class BountyRefreshReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "bounty:refresh", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[BountyRefreshReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var hasMode = TryReadMode(actionJson, out var mode);
            if (!BountySlotManager.Instance.TryRefreshAvailableOffers(character, subAreaId, out var result,
                hasMode ? (BountyBoardMode?)mode : null))
            {
                character.SendServerMessage(result.Message ?? "Impossible de rafraichir les contrats.", Color.Red);
                ResendCurrentBoard(character, dialog, hasMode ? (BountyBoardMode?)mode : null, "refresh failed");
                return;
            }

            if (result.Cost > 0)
            {
                character.SendServerMessage(
                    string.Format(FrenchCulture, "Contrats rafraichis pour {0:N0} kamas.", result.Cost),
                    Color.Orange);
            }
            else
            {
                character.SendServerMessage("Contrats rafraichis gratuitement.", Color.Green);
            }

            var packet = hasMode
                ? BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, mode)
                : BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);
            if (!BountyDialogOverlaySender.TrySend(character, dialog, packet))
            {
                Logger.Warn("[BountyRefreshReplyParser] Refresh succeeded but dialog resend failed for character {0}", character.Id);
                dialog.Close();
            }
        }

        private static void ResendCurrentBoard(Character character, NpcDialog dialog, BountyBoardMode? mode, string reason)
        {
            var packet = mode.HasValue
                ? BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, mode.Value)
                : BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);
            if (BountyDialogOverlaySender.TrySend(character, dialog, packet))
                return;

            Logger.Warn("[BountyRefreshReplyParser] Dialog resend failed after {0} for character {1}", reason, character.Id);
            dialog.Close();
        }

        private static bool TryReadMode(JObject actionJson, out BountyBoardMode mode)
        {
            mode = BountyBoardMode.Mixed;
            var rawMode = actionJson?["mode"]?.ToString();
            return !string.IsNullOrWhiteSpace(rawMode) &&
                   Enum.TryParse(rawMode, true, out mode) &&
                   Enum.IsDefined(typeof(BountyBoardMode), mode);
        }
    }
}
