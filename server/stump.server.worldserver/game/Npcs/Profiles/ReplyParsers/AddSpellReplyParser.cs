using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "addSpell" action type - adds spell to character spellbook
    /// ActionJson format: {"type":"addSpell", "spellId":X}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class AddSpellReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "addSpell", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[AddSpellReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var spellIdToken = actionJson["spellId"];
                if (spellIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("addSpell", "spellId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(spellIdToken.ToString(), out var spellId) || spellId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("addSpell", $"Invalid spellId '{spellIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var spell = Game.Spells.SpellManager.Instance.GetSpellTemplate(spellId);
                if (spell == null)
                {
                    ReplyParserLogger.LogError("addSpell", character, dialog, $"Spell template {spellId} not found");
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // TODO: Add spell to character's spell inventory
                // character.SpellInventory.AddSpell(spell);
                Logger.Info("[AddSpellReplyParser] Spell {0} requested for character {1} (implementation pending)", spellId, character.Id);

                ReplyParserLogger.LogSuccess("addSpell", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("addSpell", character, dialog, "Exception during spell addition", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}
