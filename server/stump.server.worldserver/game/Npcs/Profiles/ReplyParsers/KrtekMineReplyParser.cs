using System;
using System.Drawing;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Baramine: ask / pay 6666 kamas / check pickaxe / 24h cooldown / teleport into Krtek room 1.
    /// </summary>
    public sealed class KrtekMineReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "krtek_mine_ask", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "krtek_mine_enter", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            var type = actionJson["type"]?.ToString();
            if (string.Equals(type, "krtek_mine_ask", StringComparison.OrdinalIgnoreCase))
            {
                if (IsCharacterOnCooldown(character))
                    dialog.ChangeScene(KrtekMineFlow.RestSceneKey);
                else
                    dialog.ChangeScene(KrtekMineFlow.ConfirmSceneKey);
                return;
            }

            EnterMine(character, dialog);
        }

        private static void EnterMine(Character character, NpcDialog dialog)
        {
            if (IsCharacterOnCooldown(character))
            {
                dialog.ChangeScene(KrtekMineFlow.RestSceneKey);
                return;
            }

            if (!PlayerHasPickaxe(character))
            {
                character.SendServerMessage("Il te faut une pioche (ou une Mauvaise Pioche) pour entrer.", Color.OrangeRed);
                dialog.Close();
                return;
            }

            if (character.Inventory.Kamas < (ulong)KrtekMineFlow.KamasCost)
            {
                character.SendServerMessage("Il faut " + KrtekMineFlow.KamasCost + " kamas pour entrer.", Color.OrangeRed);
                dialog.Close();
                return;
            }

            var targetMap = World.Instance.GetMap(KrtekMineFlow.Room1MapId);
            if (targetMap == null)
            {
                ReplyParserLogger.LogError("krtek_mine_enter", character, dialog, "Krtek room 1 map is not loaded");
                dialog.Close();
                return;
            }

            var targetCell = targetMap.GetCell(KrtekMineFlow.RoomArrivalCellId);
            if (targetCell == null || !targetCell.Walkable)
                targetCell = targetMap.GetRandomWalkableCell(cell => cell.Walkable);

            if (targetCell == null)
            {
                ReplyParserLogger.LogError("krtek_mine_enter", character, dialog, "No walkable cell on Krtek room 1");
                dialog.Close();
                return;
            }

            dialog.Close();
            character.Inventory.SubKamas((uint)KrtekMineFlow.KamasCost);
            MarkCooldown(character);

            if (!character.Teleport(targetMap, targetCell))
            {
                character.Inventory.AddKamas((ulong)KrtekMineFlow.KamasCost);
                character.SendServerMessage("L'entrée de la mine est bloquée pour le moment.", Color.OrangeRed);
                ClearCooldown(character);
                return;
            }

            Logger.Info("[KrtekMineReplyParser] Character {0} entered Krtek room 1 map {1}", character.Name, targetMap.Id);
            ReplyParserLogger.LogSuccess("krtek_mine_enter", character, dialog, KrtekMineFlow.ConfirmSceneKey);
        }

        internal static bool PlayerHasPickaxe(Character character)
        {
            if (character?.Inventory == null)
                return false;

            return KrtekMineFlow.HasRequiredPickaxe(
                character.Inventory.Select(item => item.Template.Id),
                character.Inventory.Select(item => (int)item.Template.TypeId));
        }

        internal static bool IsCharacterOnCooldown(Character character)
        {
            if (character == null)
                return false;

            try
            {
                var db = WorldServer.Instance.DBAccessor.Database;
                var row = db.Query<KrtekCooldownRow>(
                    "SELECT NextEnterAt FROM character_krtek_access WHERE CharacterId = @0 LIMIT 1",
                    character.Id).FirstOrDefault();
                return KrtekMineFlow.IsOnCooldown(DateTime.Now, row == null ? (DateTime?)null : row.NextEnterAt);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[KrtekMineReplyParser] Failed to read Krtek cooldown for character {0}", character.Id);
                return false;
            }
        }

        private sealed class KrtekCooldownRow
        {
            public DateTime NextEnterAt { get; set; }
        }

        private static void MarkCooldown(Character character)
        {
            var next = KrtekMineFlow.ComputeNextEnterAt(DateTime.Now);
            var db = WorldServer.Instance.DBAccessor.Database;
            db.Execute(
                "INSERT INTO character_krtek_access (CharacterId, NextEnterAt) VALUES (@0, @1) " +
                "ON DUPLICATE KEY UPDATE NextEnterAt = VALUES(NextEnterAt)",
                character.Id,
                next);
        }

        private static void ClearCooldown(Character character)
        {
            try
            {
                WorldServer.Instance.DBAccessor.Database.Execute(
                    "DELETE FROM character_krtek_access WHERE CharacterId = @0",
                    character.Id);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[KrtekMineReplyParser] Failed to clear Krtek cooldown for character {0}", character.Id);
            }
        }
    }
}
