using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Dungeon;
using Stump.DofusProtocol.Messages;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "dungeon_teleport" action type for dungeon guardian NPCs
    /// ActionJson format: {"type":"dungeon_teleport", "dungeonId":X}
    /// Teleports character to dungeon first room if they have the required key or an available keyring entry.
    /// Feature: Dungeon Guardian Editor
    /// </summary>
    public sealed class DungeonTeleportReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "dungeon_teleport", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[DungeonTeleportReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                // Parse dungeon parameters
                var dungeonIdToken = actionJson["dungeonId"];
                if (dungeonIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("dungeon_teleport", "dungeonId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(dungeonIdToken.ToString(), out var dungeonId) || dungeonId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("dungeon_teleport", $"Invalid dungeonId '{dungeonIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var dungeon = DungeonManager.Instance.GetDungeon(dungeonId);
                if (dungeon == null)
                {
                    ReplyParserLogger.LogValidationFailure("dungeon_teleport", $"Dungeon {dungeonId} not found", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!DungeonManager.Instance.TryGetRequiredKeyItemId(dungeonId, out var keyItemId))
                {
                    Logger.Error("[DungeonTeleportReplyParser] No key binding configured for dungeon {0}. Refusing guardian entry.", dungeonId);
                    character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 4);
                    dialog.Close();
                    return;
                }

                var firstRoomId = DungeonManager.Instance.ResolveFirstRoomMapId(dungeon);
                if (firstRoomId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("dungeon_teleport", $"Missing first room for dungeon {dungeonId}", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var targetMap = World.Instance.GetMap(firstRoomId);
                if (targetMap == null)
                {
                    ReplyParserLogger.LogError("dungeon_teleport", character, dialog, $"Dungeon first room map {firstRoomId} not found");
                    dialog.Close();
                    return;
                }

                if (!TryConsumeKeyOrUseKeyRing(character, dungeonId, firstRoomId, keyItemId, out var usedKeyRing))
                {
                    character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 4);
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // Find a walkable cell (default to cell 300 which is often center)
                var targetCell = targetMap.GetCell(300);
                if (targetCell == null || !targetCell.Walkable)
                {
                    Logger.Warn("[DungeonTeleportReplyParser] Cell 300 on dungeon map {0} is not walkable, finding random walkable cell", firstRoomId);
                    targetCell = targetMap.GetRandomWalkableCell(x => x.Walkable);
                    if (targetCell == null)
                    {
                        ReplyParserLogger.LogError("dungeon_teleport", character, dialog, $"No walkable cell found on dungeon map {firstRoomId}");
                        return;
                    }
                }

                // Teleport character to dungeon
                character.Teleport(targetMap, targetCell);

                Logger.Info("[DungeonTeleportReplyParser] Character {0} entered dungeon {1} (Map: {2}, access={3})",
                    character.Name, dungeonId, firstRoomId, usedKeyRing ? "keyring" : "key");

                ReplyParserLogger.LogSuccess("dungeon_teleport", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("dungeon_teleport", character, dialog, "Exception during dungeon teleport execution", ex, actionJson?.ToString());
                dialog.Close();
            }
        }

        internal static bool TryConsumeKeyOrUseKeyRing(Character character, int dungeonId, int firstRoomId, int keyItemId, out bool usedKeyRing)
        {
            usedKeyRing = false;

            var keyTemplate = ItemManager.Instance.TryGetTemplate(keyItemId);
            if (keyTemplate == null)
            {
                Logger.Error("[DungeonTeleportReplyParser] Key item template {0} not found for dungeon {1}. Refusing guardian entry.", keyItemId, dungeonId);
                return false;
            }

            var keyItem = character.Inventory.TryGetItem(keyTemplate);
            if (keyItem != null && keyItem.Stack >= 1)
            {
                character.Inventory.RemoveItem(keyItem, 1);
                Logger.Info("[DungeonTeleportReplyParser] Character {0} consumed key {1} to enter dungeon {2}",
                    character.Name, keyItemId, dungeonId);
                return true;
            }

            var trousseauTemplate = ItemManager.Instance.TryGetTemplate(ItemIdEnum.TROUSSEAU_DE_CLEFS_10207);
            if (trousseauTemplate == null || !character.Inventory.HasItem(trousseauTemplate))
                return false;

            if (character.Record.DungeonDone.Contains(firstRoomId))
                return false;

            character.Record.DungeonDone.Add(firstRoomId);
            character.Client.Send(new DungeonKeyRingUpdateMessage((ushort)dungeonId, false));
            Logger.Info("[DungeonTeleportReplyParser] Character {0} used keyring to enter dungeon {1}", character.Name, dungeonId);
            usedKeyRing = true;
            return true;
        }
    }
}
