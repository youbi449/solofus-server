using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "mountTrade" action type - opens mount trading interface
    /// ActionJson format: {"type":"mountTrade", "mountType":"dragodinde|muldo|volkorne"}
    /// Maps to NpcActionTypeEnum.ACTION_TRADE_MOUNT (8)
    /// Feature: NPC Primary Actions System
    /// </summary>
    public sealed class MountTradeReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "mountTrade", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[MountTradeReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Optional mount type filter
                var mountType = actionJson?["mountType"]?.ToString() ?? "dragodinde";

                // Close current NPC dialog
                dialog.Close();

                // TODO: Implement mount trade exchange
                // This requires:
                // 1. Opening an exchange dialog specific to mount trading
                // 2. Filter by mountType if specified (dragodinde, muldo, volkorne)
                // 3. Allow player to trade/exchange mounts
                
                Logger.Warn("[MountTradeReplyParser] Mount trade not yet implemented. Character={0}, MountType={1}", 
                    character.Name, mountType);
                
                character.SendServerMessage("L'échange de montures n'est pas encore disponible.", Color.Red);

                ReplyParserLogger.LogSuccess("mountTrade", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("mountTrade", character, dialog, "Failed to open mount trade", ex);
            }
        }
    }
}
