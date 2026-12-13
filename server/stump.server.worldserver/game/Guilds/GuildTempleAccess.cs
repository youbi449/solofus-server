using System;

namespace Stump.Server.WorldServer.Game.Guilds
{
    public static class GuildTempleAccess
    {
        public const int EntranceMapId = 106168320;
        public const int CreationRoomMapId = 106169344;
        public const short CreationRoomCellId = 457;

        public static bool TryEnterCreationRoom(
            int currentMapId,
            Func<bool> tryConsumeGuildalogem,
            Func<bool> tryEnterRoom,
            Action refundGuildalogem)
        {
            if (currentMapId != EntranceMapId ||
                tryConsumeGuildalogem == null ||
                tryEnterRoom == null ||
                refundGuildalogem == null)
                return false;

            if (!tryConsumeGuildalogem())
                return false;

            try
            {
                if (tryEnterRoom())
                    return true;
            }
            catch
            {
                refundGuildalogem();
                throw;
            }

            refundGuildalogem();
            return false;
        }

        public static bool CanCreateGuild(int currentMapId, bool isGameMaster)
        {
            return isGameMaster || currentMapId == CreationRoomMapId;
        }
    }
}
