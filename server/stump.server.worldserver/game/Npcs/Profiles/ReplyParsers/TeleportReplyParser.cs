using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "teleport" action type for teleport/zaap NPCs
    /// ActionJson format: {"type":"teleport", "mapId":X, "cellId":Y, "direction":Z}
    /// Teleports character to specified location
    /// Feature: 001-npc-overlay-migration (Phase 7 - T049)
    /// </summary>
    public sealed class TeleportReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "teleport", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[TeleportReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                // Parse teleport parameters
                var mapIdToken = actionJson["mapId"];
                var cellIdToken = actionJson["cellId"];
                var directionToken = actionJson["direction"];

                if (mapIdToken == null || cellIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("teleport", mapIdToken == null ? "mapId" : "cellId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(mapIdToken.ToString(), out var mapId) || mapId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("teleport", $"Invalid mapId '{mapIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(cellIdToken.ToString(), out var cellId) || cellId < 0)
                {
                    ReplyParserLogger.LogValidationFailure("teleport", $"Invalid cellId '{cellIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // Direction is optional, default to EAST (1)
                DirectionsEnum direction = DirectionsEnum.DIRECTION_EAST;
                if (directionToken != null && int.TryParse(directionToken.ToString(), out var directionInt))
                {
                    direction = (DirectionsEnum)directionInt;
                }

                // Close dialog before teleporting
                dialog.Close();

                // Get target map
                var targetMap = World.Instance.GetMap(mapId);
                if (targetMap == null)
                {
                    ReplyParserLogger.LogError("teleport", character, dialog, $"Map {mapId} not found");
                    return;
                }

                // Validate cell exists and is walkable
                var targetCell = targetMap.GetCell(cellId);
                if (targetCell == null || !targetCell.Walkable)
                {
                    Logger.Warn("[TeleportReplyParser] Cell {0} on map {1} is not walkable, selecting a random walkable cell",
                        cellId, mapId);
                    
                    // Fallback: pick a random walkable cell on the map
                    targetCell = targetMap.GetRandomWalkableCell(x => x.Walkable);
                    if (targetCell == null)
                    {
                        ReplyParserLogger.LogError("teleport", character, dialog, $"No walkable cell found on map {mapId}");
                        return;
                    }

                    cellId = targetCell.Id;
                }

                // Avoid no-op teleports (can happen if fallback picks current cell)
                if (character.Position != null && character.Position.Map != null && character.Position.Cell != null)
                {
                    var currentMapId = character.Position.Map.Id;
                    var currentCellId = character.Position.Cell.Id;

                    if (currentMapId == mapId && currentCellId == cellId)
                    {
                        var alternate = targetMap.GetRandomWalkableCell(x => x.Walkable && x.Id != cellId);
                        if (alternate != null)
                        {
                            targetCell = alternate;
                            cellId = targetCell.Id;
                        }
                    }

                    Logger.Info("[TeleportReplyParser] Teleporting Character={0} from map={1},cell={2} to map={3},cell={4}",
                        character.Name,
                        currentMapId,
                        currentCellId,
                        mapId,
                        cellId);
                }

                // Teleport character (direction handled by destination cell selection)
                character.Teleport(targetMap, targetCell);

                ReplyParserLogger.LogSuccess("teleport", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("teleport", character, dialog, "Exception during teleport execution", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}
