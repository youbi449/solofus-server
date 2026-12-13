using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Charges the church entrance fee and moves the character into the Roublard church.
    /// </summary>
    public sealed class RoublardChurchEntryReplyParser : IReplyParser
    {
        public const int EntranceMapId = 188745735;
        public const int InteriorMapId = 192414728;
        public const int InteriorCellId = 438;
        public const int KamasCost = 500;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            return string.Equals(actionJson?["type"]?.ToString(), "roublard_church_entry",
                StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            if (character.Map == null || character.Map.Id != EntranceMapId)
            {
                ReplyParserLogger.LogValidationFailure(
                    "roublard_church_entry", "Character is not at the church entrance", character, dialog);
                dialog.Close();
                return;
            }

            var targetMap = World.Instance.GetMap(InteriorMapId);
            var targetCell = targetMap?.GetCell(InteriorCellId);
            if (targetCell == null || !targetCell.Walkable)
            {
                Logger.Error("Roublard church interior is unavailable: map={0}, cell={1}",
                    InteriorMapId, InteriorCellId);
                character.SendServerMessage("L'entrée de l'église roublard est indisponible pour le moment.",
                    Color.OrangeRed);
                dialog.Close();
                return;
            }

            if (character.Inventory == null || character.Inventory.Kamas < (ulong)KamasCost)
            {
                character.SendServerMessage("Il faut 500 kamas pour entrer dans l'église roublard.",
                    Color.OrangeRed);
                dialog.Close();
                return;
            }

            dialog.Close();
            character.Inventory.SubKamas((uint)KamasCost);

            if (!character.Teleport(targetMap, targetCell))
            {
                character.Inventory.AddKamas((ulong)KamasCost);
                character.SendServerMessage("L'entrée de l'église roublard est bloquée pour le moment.",
                    Color.OrangeRed);
                return;
            }

            Logger.Info("[RoublardChurchEntryReplyParser] Character {0} entered church map {1}",
                character.Name, InteriorMapId);
            ReplyParserLogger.LogSuccess("roublard_church_entry", character, dialog);
        }
    }
}
