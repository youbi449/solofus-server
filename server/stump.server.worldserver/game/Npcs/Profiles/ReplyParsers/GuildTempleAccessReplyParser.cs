using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Guilds;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class GuildTempleAccessReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            return string.Equals(actionJson?["type"]?.ToString(), "guild_temple_access",
                StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            var targetMap = World.Instance.GetMap(GuildTempleAccess.CreationRoomMapId);
            var targetCell = targetMap?.GetCell(GuildTempleAccess.CreationRoomCellId);
            if (targetCell == null || !targetCell.Walkable)
            {
                Logger.Error("Guild temple creation room is unavailable: map={0}, cell={1}",
                    GuildTempleAccess.CreationRoomMapId, GuildTempleAccess.CreationRoomCellId);
                dialog.Close();
                return;
            }

            var entered = GuildTempleAccess.TryEnterCreationRoom(
                character.Map.Id,
                () => TryConsumeGuildalogem(character),
                () =>
                {
                    dialog.Close();
                    return character.Teleport(targetMap, targetCell);
                },
                () => RefundGuildalogem(character));

            if (!entered)
            {
                character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 4);
                dialog.Close();
                return;
            }

            ReplyParserLogger.LogSuccess("guild_temple_access", character, dialog);
        }

        private static bool TryConsumeGuildalogem(Character character)
        {
            var template = ItemManager.Instance.TryGetTemplate(ItemIdEnum.GUILDALOGEMME_1575);
            if (template == null)
                return false;

            var item = character.Inventory.TryGetItem(template);
            if (item == null || item.Stack < 1)
                return false;

            character.Inventory.RemoveItem(item, 1);
            return true;
        }

        private static void RefundGuildalogem(Character character)
        {
            var template = ItemManager.Instance.TryGetTemplate(ItemIdEnum.GUILDALOGEMME_1575);
            if (template != null)
                character.Inventory.AddItem(template, 1);
        }
    }
}
