using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "recruitAdventurer" action type - summons a adventurer for the character
    /// ActionJson format: {"type":"recruitAdventurer", "adventurerTemplateId":X}
    /// Equivalent to .adventurer summon command via NPC dialog
    /// </summary>
    public sealed class RecruitAdventurerReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "recruitAdventurer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "recruitCompanion", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[RecruitAdventurerReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                if (character.IsFighting())
                {
                    character.SendServerMessage("You cannot recruit a adventurer while in combat!", Color.Red);
                    dialog.Close();
                    return;
                }

                if (!AdventurerSlotManager.CanAddAdventurer(character))
                {
                    character.SendServerMessage("Vous ne pouvez plus recruter d'aventurier.", Color.Red);
                    dialog.Close();
                    return;
                }

                var slotNumber = AdventurerSlotManager.GetNextSlotNumber(character);
                var adventurerLevel = character.Level;
                var cost = AdventurerCostCalculator.CalculateHiringCost(character, adventurerLevel, slotNumber);

                if (!AdventurerCostCalculator.CanAffordAdventurer(character, adventurerLevel, slotNumber))
                {
                    var costMessage = AdventurerCostCalculator.GetCostMessage(character, adventurerLevel);
                    character.SendServerMessage(costMessage, Color.Red);
                    dialog.Close();
                    return;
                }

                dialog.Close();

                var manager = AdventurerManager.Instance;
                var adventurer = manager.SummonAdventurer(character);

                if (adventurer != null)
                {
                    if (cost > 0)
                        character.SendServerMessage($"Vous avez perdu {cost:N0} kamas.", Color.Green);
                    else
                        character.SendServerMessage(AdventurerCostCalculator.GetFreeHiringMessage(), Color.Green);

                    ReplyParserLogger.LogSuccess("recruitAdventurer", character, dialog);
                }
                else
                {
                    character.SendServerMessage("Failed to recruit adventurer. Please try again.", Color.Red);
                    ReplyParserLogger.LogError("recruitAdventurer", character, dialog, "SummonAdventurer returned null");
                }
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("recruitAdventurer", character, dialog, "Exception during adventurer recruitment", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}
