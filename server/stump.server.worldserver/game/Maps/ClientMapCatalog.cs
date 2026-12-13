using System;
using System.Collections.Generic;
using System.IO;
using NLog;

namespace Stump.Server.WorldServer.Game.Maps
{
    /// <summary>
    /// Lists the map ids shipped by the 2.73 client (MapPositions.d2o).
    /// A destination absent from that catalog cannot be rendered client-side:
    /// TeleportDestinationWrapper resolves its SubArea and crashes on the
    /// legacy maps removed from the 2.73 world data, which leaves the zaap UI
    /// closed while the server dialog stays open.
    /// </summary>
    public static class ClientMapCatalog
    {
        private const string CatalogFileName = "map_ids_273.txt";

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static readonly object m_lock = new object();
        private static HashSet<int> m_mapIds;

        public static bool IsClientCompatible(int mapId)
        {
            return IsClientCompatible(GetMapIds(), mapId);
        }

        internal static bool IsClientCompatible(HashSet<int> mapIds, int mapId)
        {
            // Fail open: a missing catalog must not hide every destination.
            return mapIds.Count == 0 || mapIds.Contains(mapId);
        }

        private static HashSet<int> GetMapIds()
        {
            var cached = m_mapIds;
            if (cached != null)
                return cached;

            lock (m_lock)
            {
                if (m_mapIds != null)
                    return m_mapIds;

                var mapIds = new HashSet<int>();
                var path = ResolveCatalogPath();
                if (path != null)
                {
                    foreach (var line in File.ReadLines(path))
                    {
                        int id;
                        if (int.TryParse(line.Trim(), out id))
                            mapIds.Add(id);
                    }

                    logger.Info("Loaded {0} client 2.73 map ids from {1}", mapIds.Count, path);
                }
                else
                {
                    logger.Warn("{0} missing under {1}; client map compatibility filter disabled",
                        CatalogFileName, Environment.CurrentDirectory);
                }

                m_mapIds = mapIds;
                return m_mapIds;
            }
        }

        private static string ResolveCatalogPath()
        {
            var direct = Path.Combine(Environment.CurrentDirectory, CatalogFileName);
            if (File.Exists(direct))
                return direct;

            var packaged = Path.Combine(Environment.CurrentDirectory, "Resources", CatalogFileName);
            return File.Exists(packaged) ? packaged : null;
        }
    }
}
