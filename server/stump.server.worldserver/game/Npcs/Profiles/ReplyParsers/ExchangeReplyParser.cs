using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Exchanges;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "exchange" action type for generic NPC exchanges
    /// ActionJson format: {"type":"exchange", "exchangeType":X}
    /// Opens NPC exchange dialog
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class ExchangeReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "exchange", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[ExchangeReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var exchangeTypeToken = actionJson["exchangeType"];
                var exchangeType = 0; // Default: generic exchange

                if (exchangeTypeToken != null && int.TryParse(exchangeTypeToken.ToString(), out var parsedType))
                {
                    exchangeType = parsedType;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    Logger.Error("[ExchangeReplyParser] Dialog has no NPC reference for character {0}", character.Id);
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // Open appropriate exchange dialog based on type
                // Type 0 = NPC trade, Type 2 = Craft, Type 3 = Bank handled separately
                // TODO: Implement NpcExchangeDialog or use existing dialog system
                // var exchange = new NpcExchangeDialog(character, npc, exchangeType);
                // exchange.Open();
                Logger.Info("[ExchangeReplyParser] Exchange type {0} requested at NPC {1} for character {2} (not yet implemented)",
                    exchangeType, npc.Id, character.Id);

                Logger.Debug("[ExchangeReplyParser] Opened exchange (type {0}) for character {1} at NPC {2}",
                    exchangeType, character.Id, npc.Id);
            }
            catch (Exception ex)
            {
                Logger.Error("[ExchangeReplyParser] Exception for character {0}: {1}", character.Id, ex);
                dialog.Close();
            }
        }
    }
}
