using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Enters the first Blop section using the real key/keyring rules.
    /// This is separate from the generic dungeon action because the runtime DB first room is a boss map.
    /// </summary>
    public sealed class BlopEntryReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            return actionJson != null
                && string.Equals(actionJson["type"]?.ToString(), "blop_entry", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            if (character.Map == null || character.Map.Id != BlopDungeonFlow.EntranceMapId)
            {
                ReplyParserLogger.LogValidationFailure("blop_entry", "Character is not at the Blop entrance", character, dialog, actionJson.ToString());
                dialog.Close();
                return;
            }

            var targetMap = World.Instance.GetMap(BlopDungeonFlow.FirstPartEntryMapId);
            if (targetMap == null)
            {
                ReplyParserLogger.LogError("blop_entry", character, dialog, "Blop first section map is not loaded");
                dialog.Close();
                return;
            }

            var keyItemId = actionJson["keyItemId"]?.Value<int>() ?? 9248;
            if (!DungeonTeleportReplyParser.TryConsumeKeyOrUseKeyRing(
                character,
                BlopDungeonFlow.ClosDesBlopsDungeonId,
                BlopDungeonFlow.FirstPartEntryMapId,
                keyItemId,
                out var usedKeyRing))
            {
                character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 4);
                dialog.Close();
                return;
            }

            var targetCell = targetMap.GetCell(300);
            if (targetCell == null || !targetCell.Walkable)
                targetCell = targetMap.GetRandomWalkableCell(cell => cell.Walkable);

            if (targetCell == null)
            {
                ReplyParserLogger.LogError("blop_entry", character, dialog, "No walkable cell on Blop first section map");
                dialog.Close();
                return;
            }

            dialog.Close();
            character.Teleport(targetMap, targetCell);

            Logger.Info("[BlopEntryReplyParser] Character {0} entered Blop first section map {1} (access={2})",
                character.Name, targetMap.Id, usedKeyRing ? "keyring" : "key");
            ReplyParserLogger.LogSuccess("blop_entry", character, dialog, "blop:entry");
        }
    }
}
