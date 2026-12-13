using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Runtime map and boss mapping for the special Blop dungeon flow.
    /// The generic dungeon guardian flow must not handle these two dungeons.
    /// </summary>
    public static class BlopDungeonFlow
    {
        public const int BibiblopTemplateId = 1034;
        public const int ClosDesBlopsDungeonId = 9;
        public const int RoyalBlopDungeonId = 45;

        public const int EntranceMapId = 166985728;
        public const int FirstPartEntryMapId = 166986752;
        public const int BossChoiceMapId = 166990848;
        public const int BossExitMapId = 166989826;
        public const int RoyalMapId = 166990850;
        public const int ExitCellId = 178;

        private static readonly IReadOnlyList<BlopBossDestination> BossDestinations =
            new[]
            {
                new BlopBossDestination("griotte", 1185, 166986754),
                new BlopBossDestination("reinette", 1187, 166987778),
                new BlopBossDestination("coco", 1184, 166988802),
                new BlopBossDestination("indigo", 1186, 166985730),
            };

        public static IReadOnlyList<BlopBossDestination> GetBossDestinations()
        {
            return BossDestinations;
        }

        public static bool IsSpecialDungeon(int dungeonId)
        {
            return dungeonId == ClosDesBlopsDungeonId || dungeonId == RoyalBlopDungeonId;
        }

        public static bool TryGetAutomaticSceneKey(int npcTemplateId, int mapId, out string sceneKey)
        {
            sceneKey = null;

            if (npcTemplateId != BibiblopTemplateId)
                return false;

            if (mapId == EntranceMapId)
                sceneKey = "blop:entry";
            else if (mapId == BossChoiceMapId)
                sceneKey = "blop:boss-choice";
            else if (mapId == BossExitMapId)
                sceneKey = "blop:boss-end";

            return sceneKey != null;
        }

        public static bool TryGetBossDestination(string bossKey, out BlopBossDestination destination)
        {
            destination = BossDestinations.FirstOrDefault(entry =>
                string.Equals(entry.Key, bossKey, StringComparison.OrdinalIgnoreCase));
            return destination != null;
        }

        public sealed class BlopBossDestination
        {
            public BlopBossDestination(string key, int monsterId, int mapId)
            {
                Key = key;
                MonsterId = monsterId;
                MapId = mapId;
            }

            public string Key { get; }

            public int MonsterId { get; }

            public int MapId { get; }
        }
    }
}
