using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Fights;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Fights.Placement
{
    public sealed class FightPlacementCells
    {
        public FightPlacementCells(Cell[] blueCells, Cell[] redCells)
        {
            BlueCells = blueCells ?? new Cell[0];
            RedCells = redCells ?? new Cell[0];
        }

        public Cell[] BlueCells { get; }

        public Cell[] RedCells { get; }
    }

    public class FightPlacementLayoutManager : DataManager<FightPlacementLayoutManager>
    {
        /// <summary>
        /// One layout per engagement profile (contact, mid, long, flank) plus the map's own placement.
        /// </summary>
        private const int MaximumLayoutsPerMap = 5;

        /// <summary>
        /// The game loop waits on the IO pool when it asks for a layout. A stuck or slow database
        /// must not freeze the whole world, so the wait is bounded and the caller falls back to the
        /// map's current start cells.
        /// </summary>
        private static readonly TimeSpan DatabaseWaitTimeout = TimeSpan.FromSeconds(5);

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random Random = new Random();

        private sealed class LayoutEntry
        {
            public LayoutEntry(int id, string kind, FightPlacementCells cells, int engagementDistance)
            {
                Id = id;
                Kind = kind;
                Cells = cells;
                EngagementDistance = engagementDistance;
            }

            public int Id { get; private set; }

            public string Kind { get; private set; }

            public FightPlacementCells Cells { get; private set; }

            /// <summary>Movement cells between the two camps of this layout.</summary>
            public int EngagementDistance { get; private set; }
        }

        public FightPlacementCells GetPlacementForNormalFight(Map map)
        {
            if (map == null)
                throw new ArgumentNullException("map");

            var fallback = new FightPlacementCells(map.GetBlueFightPlacement(), map.GetRedFightPlacement());

            try
            {
                return ExecuteDb(() => SelectAndSave(map, fallback)) ?? fallback;
            }
            catch (Exception exception)
            {
                Logger.Warn(exception, "[FightPlacementLayouts] Layout unavailable for map {0}; using its normal placement", map.Id);
                return fallback;
            }
        }

        /// <summary>
        /// Certifies the zones the map currently uses for its fights. Read-only: it never moves
        /// the live placement, so an admin can check a map without disturbing the players on it.
        /// </summary>
        public FightPlacementCertification CertifyCurrentPlacement(Map map)
        {
            if (map == null)
                throw new ArgumentNullException("map");

            return ExecuteDb(() => Certify(map,
                new FightPlacementCells(map.GetBlueFightPlacement(), map.GetRedFightPlacement())));
        }

        /// <summary>
        /// Makes sure the map owns at least two certified layouts so its fights can rotate, then
        /// returns how many certified layouts it has. Nothing is stored when the map cannot host
        /// a certified layout.
        /// </summary>
        public int EnsureLayouts(Map map)
        {
            if (map == null)
                throw new ArgumentNullException("map");

            return ExecuteDb(() =>
            {
                var fallback = new FightPlacementCells(map.GetBlueFightPlacement(), map.GetRedFightPlacement());
                var existing = LoadCertified(map, fallback);
                if (existing.Count < MaximumLayoutsPerMap)
                    TrySeedLayouts(map, fallback, existing);

                return LoadCertified(map, fallback).Count;
            });
        }

        private FightPlacementCells SelectAndSave(Map map, FightPlacementCells fallback)
        {
            var layouts = LoadCertifiedLayouts(map, fallback);

            if (layouts.Count == 0)
                return fallback;

            var state = Database.Query<FightPlacementLayoutStateRecord>(FightPlacementLayoutStateRelator.FetchByMapId, map.Id)
                .FirstOrDefault();
            var eligibleIds = FightPlacementLayoutRotation.GetEligibleLayoutIds(layouts.Select(entry =>
                new FightPlacementLayoutRotationCandidate(entry.Id, entry.Kind)),
                state?.CurrentLayoutId, state?.FightsOnCurrentLayout ?? 0, state?.PinnedLayoutId);

            if (eligibleIds.Length == 0)
                return fallback;

            var selectedId = eligibleIds.Length == 1 ? eligibleIds[0] : eligibleIds[Random.Next(eligibleIds.Length)];
            var selected = layouts.First(entry => entry.Id == selectedId);
            SaveState(map.Id, state, selectedId, state?.PinnedLayoutId == selectedId);
            ApplyToMap(map, selected);

            return selected.Cells;
        }

        /// <summary>
        /// Returns the layouts of the map that passed the certifier. A map with a single layout
        /// cannot rotate, so the current placement is registered as one layout and a certified
        /// generated one is added next to it. Nothing is fabricated when the map cannot host it.
        /// </summary>
        private List<LayoutEntry> LoadCertifiedLayouts(Map map, FightPlacementCells fallback)
        {
            var entries = LoadCertified(map, fallback);
            if (entries.Count >= MaximumLayoutsPerMap)
                return entries;

            return TrySeedLayouts(map, fallback, entries) ? LoadCertified(map, fallback) : entries;
        }

        private List<LayoutEntry> LoadCertified(Map map, FightPlacementCells fallback)
        {
            var minimumPerTeam = MinimumCellsPerTeam(fallback);
            var entries = new List<LayoutEntry>();

            var records = Database.Query<FightPlacementLayoutRecord>(FightPlacementLayoutRelator.FetchByMapId, map.Id)
                .Where(record => record.IsActive)
                .ToArray();

            foreach (var record in records)
            {
                var entry = ToEntry(map, record, minimumPerTeam);
                if (entry != null)
                    entries.Add(entry);
            }

            return entries;
        }

        private bool TrySeedLayouts(Map map, FightPlacementCells fallback, List<LayoutEntry> existing)
        {
            var minimumPerTeam = MinimumCellsPerTeam(fallback);
            var known = existing.Select(entry => entry.Cells).ToList();

            if (known.Count == 0)
            {
                var reference = Certify(map, fallback);
                if (reference.IsCertified)
                {
                    InsertLayout(map.Id, "reference", fallback);
                    known.Add(fallback);
                }
            }

            var knownProfiles = new HashSet<string>(existing
                .Select(entry => FightPlacementLayoutRotation.GetProfileKey(entry.Kind))
                .Where(profile => !string.IsNullOrEmpty(profile)), StringComparer.OrdinalIgnoreCase);

            // One layout per profile keeps the rotation readable. A profile the map cannot host
            // is simply skipped instead of being replaced by a fake copy of another opening.
            foreach (var target in FightPlacementLayoutGenerator.BuildTargets(map))
            {
                if (known.Count >= MaximumLayoutsPerMap)
                    break;

                var profile = target.Profile.ToString().ToLowerInvariant();
                if (knownProfiles.Contains(profile))
                    continue;

                var candidate = FightPlacementLayoutGenerator.TryGenerate(map, minimumPerTeam, Random, target, out var failure);
                if (candidate == null)
                {
                    Logger.Debug("[FightPlacementLayouts] No {0} layout for map {1}: {2}", target, map.Id, failure);
                    continue;
                }

                if (known.Any(layout => SameCells(layout.BlueCells, candidate.BlueCells) &&
                                        SameCells(layout.RedCells, candidate.RedCells)))
                {
                    Logger.Debug("[FightPlacementLayouts] Map {0} already contains the {1} opening; layout skipped",
                        map.Id, target);
                    continue;
                }

                var generated = new FightPlacementCells(candidate.BlueCells, candidate.RedCells);
                InsertLayout(map.Id, "generated:" + profile, generated);
                known.Add(generated);
                knownProfiles.Add(profile);
            }

            return known.Count > existing.Count;
        }

        private void InsertLayout(int mapId, string kind, FightPlacementCells cells)
        {
            Database.Insert(new FightPlacementLayoutRecord
            {
                MapId = mapId,
                LayoutKind = kind,
                BlueCellsCsv = ToCsv(cells.BlueCells),
                RedCellsCsv = ToCsv(cells.RedCells),
                IsActive = true,
            });
        }

        private static void ApplyToMap(Map map, LayoutEntry entry)
        {
            if (SameCells(map.GetBlueFightPlacement(), entry.Cells.BlueCells) &&
                SameCells(map.GetRedFightPlacement(), entry.Cells.RedCells))
                return;

            map.BlueFightCells = entry.Cells.BlueCells;
            map.RedFightCells = entry.Cells.RedCells;
            map.SendFightStartPositionsUpdateMessage();

            Logger.Info("[FightPlacementLayouts] Map {0} now starts fights on layout {1} ({2}) at {3} movement cells: {4} blue / {5} red cells",
                map.Id, entry.Id, entry.Kind, entry.EngagementDistance,
                entry.Cells.BlueCells.Length, entry.Cells.RedCells.Length);
        }

        /// <summary>
        /// A rotated layout must never offer fewer start cells than the map already offers,
        /// otherwise monster groups sized from the reference placement would no longer fit.
        /// </summary>
        private static int MinimumCellsPerTeam(FightPlacementCells fallback)
        {
            return Math.Max(FightPlacementLayoutCertifier.MinimumCellsPerTeam,
                Math.Max(fallback.BlueCells.Length, fallback.RedCells.Length));
        }

        private static FightPlacementCertification Certify(Map map, FightPlacementCells cells)
        {
            if (cells == null || cells.BlueCells.Length == 0 || cells.RedCells.Length == 0)
                return FightPlacementCertification.Rejected("the map has no start cells yet");

            return FightPlacementLayoutCertifier.Certify(map, ToIds(cells.BlueCells), ToIds(cells.RedCells),
                MinimumCellsPerTeam(cells), FightPlacementLayoutCertifier.MaximumEngagementDistance);
        }

        private void SaveState(int mapId, FightPlacementLayoutStateRecord state, int selectedId, bool isPinned)
        {
            if (state == null)
            {
                state = new FightPlacementLayoutStateRecord
                {
                    MapId = mapId,
                    CurrentLayoutId = selectedId,
                    FightsOnCurrentLayout = isPinned ? 0 : 1,
                };
                Database.Insert(state);
                return;
            }

            state.CurrentLayoutId = selectedId;
            state.FightsOnCurrentLayout = isPinned ? 0 : 1;
            Database.Update(state);
        }

        private static LayoutEntry ToEntry(Map map, FightPlacementLayoutRecord record, int minimumPerTeam)
        {
            var blueIds = ParseCellIds(record.BlueCellsCsv);
            var redIds = ParseCellIds(record.RedCellsCsv);
            if (blueIds == null || redIds == null)
                return null;

            var certification = FightPlacementLayoutCertifier.Certify(map, ToIds(blueIds), ToIds(redIds), minimumPerTeam,
                FightPlacementLayoutCertifier.MaximumEngagementDistance);
            if (!certification.IsCertified)
            {
                Logger.Debug("[FightPlacementLayouts] Map {0} rejects layout {1} ({2}): {3}",
                    map.Id, record.Id, record.LayoutKind, certification.Failure);
                return null;
            }

            return new LayoutEntry(record.Id, NormalizeLayoutKind(record.LayoutKind, certification.EngagementDistance),
                new FightPlacementCells(ToCells(map, blueIds), ToCells(map, redIds)),
                certification.EngagementDistance);
        }

        private static string NormalizeLayoutKind(string kind, int engagementDistance)
        {
            if (!string.Equals(kind, "generated", StringComparison.OrdinalIgnoreCase))
                return kind;

            var profile = engagementDistance <= 2
                ? FightPlacementEngagementProfile.Melee
                : engagementDistance <= 16
                    ? FightPlacementEngagementProfile.Mid
                    : FightPlacementEngagementProfile.Long;
            return "generated:" + profile.ToString().ToLowerInvariant();
        }

        private static int[] ParseCellIds(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var ids = value.Split(',').Select(entry =>
            {
                int id;
                return int.TryParse(entry, out id) ? (int?)id : null;
            }).ToArray();
            return ids.Any(id => !id.HasValue) || ids.Select(id => id.Value).Distinct().Count() != ids.Length
                ? null
                : ids.Select(id => id.Value).ToArray();
        }

        private static Cell[] ToCells(Map map, IEnumerable<int> ids)
        {
            return ids.Select(id => map.Cells[id]).ToArray();
        }

        private static short[] ToIds(IEnumerable<Cell> cells)
        {
            return cells.Select(cell => cell.Id).ToArray();
        }

        private static short[] ToIds(IEnumerable<int> cellIds)
        {
            return cellIds.Select(id => (short)id).ToArray();
        }

        private static string ToCsv(IEnumerable<Cell> cells)
        {
            return string.Join(",", cells.Select(cell => cell.Id.ToString()).ToArray());
        }

        private static bool SameCells(IEnumerable<Cell> left, IEnumerable<Cell> right)
        {
            return left.Select(cell => cell.Id).OrderBy(id => id)
                .SequenceEqual(right.Select(cell => cell.Id).OrderBy(id => id));
        }

        private T ExecuteDb<T>(Func<T> action)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return action();

            using (var wait = new ManualResetEvent(false))
            {
                T result = default(T);
                Exception exception = null;
                var abandoned = 0;

                ioPool.AddMessage(() =>
                {
                    // A timed out caller already returned its fallback: running the action now would
                    // mutate the map long after the fight started.
                    if (Volatile.Read(ref abandoned) != 0)
                        return;

                    try
                    {
                        result = action();
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                    }
                    finally
                    {
                        wait.Set();
                    }
                });

                if (!wait.WaitOne(DatabaseWaitTimeout))
                {
                    Volatile.Write(ref abandoned, 1);
                    throw new TimeoutException(string.Format(
                        "the database did not answer within {0} seconds", DatabaseWaitTimeout.TotalSeconds));
                }

                if (exception != null)
                    ExceptionDispatchInfo.Capture(exception).Throw();

                return result;
            }
        }
    }
}
