using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Exchanges.BidHouse;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "serverMarket" / "bidhouse" action types for the server-controlled marketplace.
    /// ActionJson format: {"type":"serverMarket|bidhouse", "mode":"buy|sell"}
    /// Opens the existing BidHouseExchange populated by server listings for "buy"
    /// and the classic HDV seller flow for "sell".
    /// </summary>
    public sealed class ServerMarketReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "serverMarket", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "bidhouse", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[ServerMarketReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var modeToken = actionJson["mode"];
                if (modeToken == null)
                {
                    Logger.Error("[ServerMarketReplyParser] Missing required parameter 'mode' for character {0}",
                        character.Id);
                    dialog.Close();
                    return;
                }

                var mode = modeToken.ToString().ToLowerInvariant();
                if (mode != "buy" && mode != "sell")
                {
                    Logger.Error("[ServerMarketReplyParser] Invalid mode '{0}' for character {1}",
                        mode, character.Id);
                    dialog.Close();
                    return;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    Logger.Error("[ServerMarketReplyParser] Dialog has no NPC reference for character {0}",
                        character.Id);
                    dialog.Close();
                    return;
                }

                // Close current NPC dialog
                dialog.Close();

                var isBuyer = mode == "buy";

                // maxItemLevel = 200 (no level restriction for server market)
                // types = empty (all types — the server filters by resource internally)
                var exchange = new BidHouseExchange(character, npc,
                    System.Linq.Enumerable.Empty<int>(), 200, isBuyer);

                exchange.Open();

                Logger.Debug("[ServerMarketReplyParser] Opened server market ({0}) for character {1} at NPC {2}",
                    mode, character.Id, npc.Id);
            }
            catch (Exception ex)
            {
                Logger.Error("[ServerMarketReplyParser] Exception executing serverMarket action for character {0}: {1}",
                    character.Id, ex);
                dialog.Close();
            }
        }
    }
}
