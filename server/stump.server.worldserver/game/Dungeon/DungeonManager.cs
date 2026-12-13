using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Dungeon;

namespace Stump.Server.WorldServer.Game.Dungeon
{
    public class DungeonManager : DataManager<DungeonManager>
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private Dictionary<int, DungeonRecord> m_dungeons = new Dictionary<int, DungeonRecord>();
        private Dictionary<int, DungeonRecord> m_dungeonsByMapId = new Dictionary<int, DungeonRecord>();
        private Dictionary<int, DungeonKeyBindingRecord> m_keyBindings = new Dictionary<int, DungeonKeyBindingRecord>();
        private HashSet<int> m_keyItemIds = new HashSet<int>();

        [Initialization(InitializationPass.Fourth)]
        public override void Initialize()
        {
            m_dungeons = Database.Query<DungeonRecord>(DungeonRelator.FetchQuery)
                .GroupBy(entry => entry.Id)
                .ToDictionary(group => group.Key, group => group.First());

            m_dungeonsByMapId = m_dungeons.Values
                .Where(entry => entry.MapIds != null)
                .SelectMany(entry => entry.MapIds
                    .Where(mapId => mapId > 0)
                    .Select(mapId => new { MapId = mapId, Dungeon = entry }))
                .GroupBy(entry => entry.MapId)
                .ToDictionary(group => group.Key, group => group.First().Dungeon);

            try
            {
                m_keyBindings = Database.Query<DungeonKeyBindingRecord>(DungeonKeyBindingRelator.FetchQuery)
                    .Where(entry => entry.DungeonId > 0 && entry.KeyItemId > 0)
                    .GroupBy(entry => entry.DungeonId)
                    .ToDictionary(group => group.Key, group => group.First());
            }
            catch (Exception ex)
            {
                m_keyBindings = new Dictionary<int, DungeonKeyBindingRecord>();
                Logger.Error(ex, "[DungeonManager] Unable to load dungeon_key_bindings. Dungeon guardians will refuse entry until the migration/table is available.");
            }

            m_keyItemIds = new HashSet<int>(m_keyBindings.Values
                .Select(entry => entry.KeyItemId)
                .Where(itemId => itemId > 0));

            Logger.Info("[DungeonManager] Loaded {0} dungeons and {1} key bindings", m_dungeons.Count, m_keyBindings.Count);
        }

        public DungeonRecord GetDungeon(int dungeonId)
        {
            DungeonRecord dungeon;
            return m_dungeons.TryGetValue(dungeonId, out dungeon) ? dungeon : null;
        }

        public DungeonRecord GetDungeonByMapId(int mapId)
        {
            DungeonRecord dungeon;
            return m_dungeonsByMapId.TryGetValue(mapId, out dungeon) ? dungeon : null;
        }

        public bool IsDungeonMap(int mapId)
        {
            return m_dungeonsByMapId.ContainsKey(mapId);
        }

        public bool TryGetRequiredKeyItemId(int dungeonId, out int keyItemId)
        {
            DungeonKeyBindingRecord binding;
            if (m_keyBindings.TryGetValue(dungeonId, out binding) && binding.KeyItemId > 0)
            {
                keyItemId = binding.KeyItemId;
                return true;
            }

            binding = LoadKeyBinding(dungeonId);
            if (binding != null && binding.KeyItemId > 0)
            {
                m_keyBindings[dungeonId] = binding;
                m_keyItemIds.Add(binding.KeyItemId);
                keyItemId = binding.KeyItemId;
                return true;
            }

            keyItemId = 0;
            return false;
        }

        public bool IsDungeonKeyItem(int itemId)
        {
            return itemId > 0 && m_keyItemIds != null && m_keyItemIds.Contains(itemId);
        }

        public int ResolveFirstRoomMapId(DungeonRecord dungeon)
        {
            if (dungeon == null)
                return 0;

            if (dungeon.FirstRoom > 0)
                return dungeon.FirstRoom;

            if (dungeon.MapIds != null)
            {
                var mapId = dungeon.MapIds.FirstOrDefault(id => id > 0);
                if (mapId > 0)
                    return mapId;
            }

            return 0;
        }

        private DungeonKeyBindingRecord LoadKeyBinding(int dungeonId)
        {
            if (dungeonId <= 0)
                return null;

            try
            {
                return Database.Query<DungeonKeyBindingRecord>(
                    "SELECT * FROM dungeon_key_bindings WHERE DungeonId = @0 LIMIT 1",
                    dungeonId).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[DungeonManager] Unable to load key binding for dungeon {0}", dungeonId);
                return null;
            }
        }
    }
}
