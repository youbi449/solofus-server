using System;
using System.Collections.Generic;
using NLog;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Interactives
{
    /// <summary>
    /// Indexes harvest interactive spawns by gathered item and world-map cell.
    /// Sent once per client so cartography can highlight those cells instead of whole subareas.
    /// </summary>
    public static class HarvestMapIndex
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static Dictionary<int, int[]> s_coordsByItemId = new Dictionary<int, int[]>();

        public readonly struct Occurrence
        {
            public Occurrence(int itemId, int worldMap, int x, int y)
            {
                ItemId = itemId;
                WorldMap = worldMap;
                X = x;
                Y = y;
            }

            public int ItemId { get; }
            public int WorldMap { get; }
            public int X { get; }
            public int Y { get; }
        }

        public readonly struct HarvestSkill
        {
            public HarvestSkill(int itemId, uint levelMin)
            {
                ItemId = itemId;
                LevelMin = levelMin;
            }

            public int ItemId { get; }
            public uint LevelMin { get; }
        }

        [Initialization(InitializationPass.Eighth)]
        public static void Initialize()
        {
            var occurrences = new List<Occurrence>();
            foreach (var spawn in InteractiveManager.Instance.GetInteractiveSpawns())
            {
                var map = spawn.GetMap();
                if (map == null || map.Record == null || map.Record.Position == null)
                    continue;

                var position = map.Record.Position;
                if (!position.Outdoor || !position.HasPriorityOnWorldmap)
                    continue;

                var harvestSkills = new List<HarvestSkill>();
                foreach (var skill in spawn.GetSkills())
                {
                    var template = skill as InteractiveSkillTemplate;
                    if (template == null || template.GatheredRessourceItem <= 0)
                        continue;

                    harvestSkills.Add(new HarvestSkill(template.GatheredRessourceItem, template.LevelMin));
                }

                foreach (var itemId in SelectHarvestItemIds(harvestSkills))
                    occurrences.Add(new Occurrence(itemId, position.WorldMap, position.PosX, position.PosY));
            }

            s_coordsByItemId = Flatten(occurrences);
            Logger.Info("HarvestMapIndex: {0} harvest items on {1} spawn occurrences",
                s_coordsByItemId.Count, occurrences.Count);
        }

        /// <summary>
        /// A plant graphic can list several harvest skills in D2O. Keep the highest-level
        /// ones so a flax node is not also indexed as nettle.
        /// </summary>
        public static List<int> SelectHarvestItemIds(IEnumerable<HarvestSkill> skills)
        {
            var selected = new List<int>();
            uint maxLevel = 0;
            var hasSkill = false;
            foreach (var skill in skills)
            {
                if (skill.ItemId <= 0)
                    continue;

                if (!hasSkill || skill.LevelMin > maxLevel)
                {
                    selected.Clear();
                    selected.Add(skill.ItemId);
                    maxLevel = skill.LevelMin;
                    hasSkill = true;
                }
                else if (skill.LevelMin == maxLevel && !selected.Contains(skill.ItemId))
                {
                    selected.Add(skill.ItemId);
                }
            }

            return selected;
        }

        /// <summary>
        /// Groups spawn occurrences into a flat overlay payload:
        /// [worldMap, x, y, qty, worldMap, x, y, qty, ...].
        /// </summary>
        public static Dictionary<int, int[]> Flatten(IEnumerable<Occurrence> occurrences)
        {
            var counts = new Dictionary<int, Dictionary<Tuple<int, int, int>, int>>();
            foreach (var occurrence in occurrences)
            {
                Dictionary<Tuple<int, int, int>, int> byCell;
                if (!counts.TryGetValue(occurrence.ItemId, out byCell))
                {
                    byCell = new Dictionary<Tuple<int, int, int>, int>();
                    counts[occurrence.ItemId] = byCell;
                }

                var key = Tuple.Create(occurrence.WorldMap, occurrence.X, occurrence.Y);
                int quantity;
                byCell.TryGetValue(key, out quantity);
                byCell[key] = quantity + 1;
            }

            var result = new Dictionary<int, int[]>();
            foreach (var item in counts)
            {
                var coords = new List<int>(item.Value.Count * 4);
                foreach (var cell in item.Value)
                {
                    coords.Add(cell.Key.Item1);
                    coords.Add(cell.Key.Item2);
                    coords.Add(cell.Key.Item3);
                    coords.Add(cell.Value);
                }

                result[item.Key] = coords.ToArray();
            }

            return result;
        }

        public static void SendToClientIfNeeded(WorldClient client)
        {
            if (client == null || !client.Connected || client.HarvestMapsOverlaySent)
                return;

            var items = BuildOverlayItems();
            if (items.Count == 0)
            {
                client.HarvestMapsOverlaySent = true;
                return;
            }

            ClientOverlayService.Instance.SendOverlayDirect(client, "HarvestMaps", items);
            client.HarvestMapsOverlaySent = true;
        }

        private static List<ClientOverlayService.OverlayItem> BuildOverlayItems()
        {
            var items = new List<ClientOverlayService.OverlayItem>(s_coordsByItemId.Count);
            foreach (var entry in s_coordsByItemId)
            {
                if (entry.Key <= 0 || entry.Value == null || entry.Value.Length == 0)
                    continue;

                var maps = new object[entry.Value.Length];
                for (var i = 0; i < entry.Value.Length; i++)
                    maps[i] = entry.Value[i];

                items.Add(new ClientOverlayService.OverlayItem
                {
                    Id = (uint)entry.Key,
                    Obj = new Dictionary<string, object>
                    {
                        { "maps", maps }
                    }
                });
            }

            return items;
        }
    }
}
