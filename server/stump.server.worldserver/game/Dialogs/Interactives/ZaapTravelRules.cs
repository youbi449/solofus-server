namespace Stump.Server.WorldServer.Game.Dialogs.Interactives
{
    public static class ZaapTravelRules
    {
        public const int WorldOfTwelveWorldMap = 1;
        public const int IncarnamWorldMap = 2;

        public static bool CanTravel(int sourceWorldMap, int destinationWorldMap, bool isGameMaster)
        {
            return isGameMaster || sourceWorldMap == destinationWorldMap;
        }

        public static bool CanTravelFromHavenBag(int sourceWorldMap, int destinationWorldMap, bool isGameMaster)
        {
            return CanTravel(sourceWorldMap, destinationWorldMap, isGameMaster);
        }

        /// <summary>
        /// Indoor maps (houses, banks, etc.) store WorldMap = -1.
        /// For haven-bag travel, fall back to the SuperArea world map.
        /// </summary>
        public static int ResolveSourceWorldMap(int mapWorldMap, int superAreaWorldMapId)
        {
            return mapWorldMap < 0 ? superAreaWorldMapId : mapWorldMap;
        }
    }
}
