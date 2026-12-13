using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Dungeon;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Moves the player to a selected Blop boss room.
    /// It never starts a fight; the existing dungeon monster group remains the fight entry point.
    /// </summary>
    public sealed class BlopBossTeleportReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            return actionJson != null
                && string.Equals(actionJson["type"]?.ToString(), "blop_boss_teleport", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            var bossKey = actionJson["bossKey"]?.ToString();
            if (!BlopDungeonFlow.TryGetBossDestination(bossKey, out var destination))
            {
                ReplyParserLogger.LogValidationFailure("blop_boss_teleport", $"Unknown boss '{bossKey}'", character, dialog, actionJson.ToString());
                dialog.Close();
                return;
            }

            if (character.Map == null || character.Map.Id != BlopDungeonFlow.BossChoiceMapId)
            {
                ReplyParserLogger.LogValidationFailure("blop_boss_teleport", "Character is not at the Blop boss choice map", character, dialog, actionJson.ToString());
                dialog.Close();
                return;
            }

            var dungeon = DungeonManager.Instance.GetDungeon(BlopDungeonFlow.ClosDesBlopsDungeonId);
            if (dungeon == null || !dungeon.MapIds.Contains(destination.MapId))
            {
                ReplyParserLogger.LogValidationFailure("blop_boss_teleport", $"Target map {destination.MapId} is not in the Blop dungeon", character, dialog, actionJson.ToString());
                dialog.Close();
                return;
            }

            var targetMap = World.Instance.GetMap(destination.MapId);
            if (targetMap == null)
            {
                ReplyParserLogger.LogError("blop_boss_teleport", character, dialog, $"Target map {destination.MapId} not found");
                dialog.Close();
                return;
            }

            var bossGroup = targetMap.GetActors<MonsterGroup>()
                .FirstOrDefault(group => group.Fight == null && group.GetMonsters().Any(monster => monster.Template.Id == destination.MonsterId));
            if (bossGroup == null)
            {
                ReplyParserLogger.LogValidationFailure("blop_boss_teleport", $"No available group for boss {destination.MonsterId} on map {destination.MapId}", character, dialog, actionJson.ToString());
                dialog.Close();
                return;
            }

            var targetCell = targetMap.GetCell(300);
            if (targetCell == null || !targetCell.Walkable)
                targetCell = targetMap.GetRandomWalkableCell(cell => cell.Walkable);

            if (targetCell == null)
            {
                ReplyParserLogger.LogError("blop_boss_teleport", character, dialog, $"No walkable cell on map {destination.MapId}");
                dialog.Close();
                return;
            }

            var sourceMapId = character.Map.Id;
            dialog.Close();
            character.Teleport(targetMap, targetCell);

            Logger.Info("[BlopBossTeleportReplyParser] Character {0} moved from map {1} to boss {2} map {3}; fight remains group-driven",
                character.Name, sourceMapId, destination.MonsterId, destination.MapId);
            ReplyParserLogger.LogSuccess("blop_boss_teleport", character, dialog, "blop:boss-choice");
        }
    }
}
