using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Official Krtek mini-dungeon at [-20,-34]: Baramine, three fight rooms, then the ore mine.
    /// </summary>
    public static class KrtekMineFlow
    {
        public const int BaramineTemplateId = 1228;
        public const int EntranceMapId = 164364290;
        public const int EntranceCellId = 301;
        public const int Room1MapId = 166461697;
        public const int Room2MapId = 166461699;
        public const int Room3MapId = 166461701;
        public const int MineMapId = 166462727;
        public const int RoomArrivalCellId = 300;
        public const int KamasCost = 6666;
        public const int UnluckyPickItemId = (int)ItemIdEnum.MAUVAISE_PIOCHE_1439;
        public const int NoteItemId = (int)ItemIdEnum.NOTE_SUR_KRTEK_10843;
        public const int CooldownHours = 24;

        public const string GreetingSceneKey = "krtek:greeting";
        public const string CaveSceneKey = "krtek:cave";
        public const string RestSceneKey = "krtek:rest";
        public const string ConfirmSceneKey = "krtek:confirm";

        public static readonly int[] DungeonRoomMapIds = { Room1MapId, Room2MapId, Room3MapId };
        public static readonly int[] MineMapIds =
        {
            166462727, 166462729, 166462731, 166462733, 166463751, 166463753, 166463755
        };

        public static DateTime ComputeNextEnterAt(DateTime utcNow)
        {
            return utcNow.AddHours(CooldownHours);
        }

        public static bool IsOnCooldown(DateTime utcNow, DateTime? nextEnterAt)
        {
            return nextEnterAt.HasValue && utcNow < nextEnterAt.Value;
        }

        public static bool IsPickaxeItem(int itemId, int typeId)
        {
            return itemId == UnluckyPickItemId || typeId == (int)ItemTypeEnum.PIOCHE;
        }

        public static bool HasRequiredPickaxe(IEnumerable<int> itemIds, IEnumerable<int> typeIds)
        {
            var ids = itemIds ?? Enumerable.Empty<int>();
            var types = typeIds ?? Enumerable.Empty<int>();
            return ids.Any(id => id == UnluckyPickItemId)
                || types.Any(typeId => typeId == (int)ItemTypeEnum.PIOCHE);
        }
    }
}
