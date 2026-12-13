using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "lightRestat" action type - resets character stats
    /// ActionJson format: {"type":"lightRestat", "kamasCost":X} (kamasCost optional, 0 = free)
    /// Feature: 001-npc-overlay-migration (Phase 10 - T079)
    /// </summary>
    public sealed class LightRestatReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "lightRestat", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[LightRestatReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Check for optional kamasCost parameter
                var kamasCostToken = actionJson["kamasCost"];
                var kamasCost = 0;
                
                if (kamasCostToken != null && int.TryParse(kamasCostToken.ToString(), out var parsedCost))
                {
                    kamasCost = parsedCost;
                }

                // Check if character has enough kamas
                if (kamasCost > 0 && character.Inventory.Kamas < (ulong)kamasCost)
                {
                    ReplyParserLogger.LogValidationFailure("lightRestat", 
                        $"Insufficient kamas (required: {kamasCost}, has: {character.Inventory.Kamas})", 
                        character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // Deduct kamas if cost is specified
                if (kamasCost > 0)
                {
                    character.Inventory.SubKamas((uint)kamasCost);
                }

                // Execute logic from legacy LightRestatReply
                character.Stats.Agility.Base = 0;
                character.Stats.Strength.Base = 0;
                character.Stats.Vitality.Base = 0;
                character.Stats.Wisdom.Base = 0;
                character.Stats.Intelligence.Base = 0;
                character.Stats.Chance.Base = 0;
                character.StatsPoints = (ushort)(character.Level * 5);
                character.RefreshStats();
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("lightRestat", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("lightRestat", character, dialog, "Exception during light restat", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}
