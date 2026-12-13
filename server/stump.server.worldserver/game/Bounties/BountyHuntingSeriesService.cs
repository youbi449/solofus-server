using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Core.Threading;
using Stump.Server.BaseServer;
using Stump.Server.WorldServer.Database.Dungeon;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Owns the state machine and persistence for the Hunting-only 1-10 series.
    /// Atelier and Guerre intentionally remain on BountyCycleService until their
    /// own series designs are implemented.
    /// </summary>
    public static class BountyHuntingSeriesService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public const string SlotMarker = "HUNTING_SERIES";
        public const string FinalSlotMarker = "HUNTING_SERIES_FINAL";

        public static void EnsureTable()
        {
            try
            {
                ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_hunting_series (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    CharacterId INT NOT NULL,
    AreaId INT NOT NULL,
    MainFamilyId INT NOT NULL,
    MainMonsterId INT NOT NULL,
    SubAreaAId INT NOT NULL,
    SubAreaBId INT NOT NULL,
    Step TINYINT NOT NULL DEFAULT 0,
    CompletedInChapter TINYINT NOT NULL DEFAULT 0,
    FinalDungeonId INT NOT NULL DEFAULT 0,
    UpdatedAt DATETIME NOT NULL,
    UNIQUE KEY uniq_bounty_hunting_series (CharacterId, AreaId),
    INDEX idx_bounty_hunting_series_character (CharacterId),
    INDEX idx_bounty_hunting_series_area (AreaId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));
            }
            catch (Exception exception)
            {
                Logger.Warn(exception, "[BountyHuntingSeriesService] Could not ensure hunting series table");
            }
        }

        public static BountyHuntingSeriesState Get(int characterId, int areaId)
        {
            if (characterId <= 0 || areaId <= 0)
                return null;

            try
            {
                var record = ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database
                    .Query<BountyHuntingSeriesStateRecord>(
                        "SELECT * FROM bounty_hunting_series WHERE CharacterId = @0 AND AreaId = @1 LIMIT 1",
                        characterId, areaId)
                    .FirstOrDefault());

                return record == null ? null : FromRecord(record);
            }
            catch (Exception exception)
            {
                Logger.Warn(exception,
                    "[BountyHuntingSeriesService] Could not load CharacterId={0}, AreaId={1}",
                    characterId, areaId);
                return null;
            }
        }

        public static BountyHuntingSeriesState Ensure(int characterId, int areaId,
            Func<BountyHuntingSeriesState> factory)
        {
            var existing = Get(characterId, areaId);
            if (existing != null && IsValid(existing, characterId, areaId))
                return existing;

            if (existing != null)
                Delete(characterId, areaId);

            var generated = factory == null ? null : factory();
            if (!IsValid(generated, characterId, areaId))
            {
                Logger.Warn(
                    "[BountyHuntingSeriesService] Rejected invalid draw CharacterId={0}, AreaId={1}",
                    characterId, areaId);
                return null;
            }

            Save(generated);
            return generated;
        }

        public static void Save(BountyHuntingSeriesState state)
        {
            if (!IsValid(state, state?.CharacterId ?? 0, state?.AreaId ?? 0))
                return;

            var existing = Get(state.CharacterId, state.AreaId);
            var record = ToRecord(state);
            if (existing == null)
            {
                ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Insert(record));
                return;
            }

            var existingRecord = ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database
                .Query<BountyHuntingSeriesStateRecord>(
                    "SELECT * FROM bounty_hunting_series WHERE CharacterId = @0 AND AreaId = @1 LIMIT 1",
                    state.CharacterId, state.AreaId)
                .FirstOrDefault());
            if (existingRecord == null)
            {
                ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Insert(record));
                return;
            }

            record.Id = existingRecord.Id;
            ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Update(record));
        }

        public static void Delete(int characterId, int areaId)
        {
            if (characterId <= 0 || areaId <= 0)
                return;

            ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_hunting_series WHERE CharacterId = @0 AND AreaId = @1",
                characterId, areaId));
        }

        public static BountyHuntingSeriesState AdvanceNormal(BountyHuntingSeriesState state)
        {
            if (state == null)
                throw new ArgumentNullException("state");

            if (!state.IsInitialized || state.IsFinale)
                return state;

            var nextStep = state.Step + 1;
            var nextCompleted = nextStep % 3 == 0
                ? 0
                : Math.Min(2, state.CompletedInChapter + 1);
            return state.With(nextStep, nextCompleted);
        }

        /// <summary>
        /// A single normal card can be replaced without changing the series
        /// progress. The chapter carried by the card must still be the chapter
        /// currently persisted for the series; a stale card must never be able
        /// to alter or recreate a later batch.
        /// </summary>
        public static bool CanReplaceNormalContract(BountyHuntingSeriesState state, int seriesBatch)
        {
            return state != null && state.IsInitialized && !state.IsFinale &&
                seriesBatch > 0 && seriesBatch == state.CurrentChapter;
        }

        public static bool IsValid(BountyHuntingSeriesState state, int characterId, int areaId)
        {
            return state != null && state.IsInitialized &&
                state.CharacterId == characterId && state.AreaId == areaId &&
                state.Step >= 0 && state.Step <= 10 &&
                state.CompletedInChapter >= 0 && state.CompletedInChapter <= 2;
        }

        public static bool TrySelectInitial(int characterId, int areaId,
            IEnumerable<BountyHuntingSeriesSubArea> candidates, Random rng,
            out BountyHuntingSeriesState state)
        {
            state = null;
            if (characterId <= 0 || areaId <= 0)
                return false;

            var random = rng ?? new Random(0);
            var validCandidates = (candidates ?? Enumerable.Empty<BountyHuntingSeriesSubArea>())
                .Where(candidate => candidate != null && candidate.SubAreaId > 0 && candidate.Monsters.Count > 0)
                .GroupBy(candidate => candidate.SubAreaId)
                .Select(group => group.First())
                .ToList();
            if (validCandidates.Count < 2)
                return false;

            var sharedFamilies = validCandidates
                .SelectMany(candidate => candidate.Monsters.Select(monster =>
                    new { candidate.SubAreaId, Monster = monster }))
                .Where(entry => entry.Monster.FamilyId > 0)
                .GroupBy(entry => entry.Monster.FamilyId)
                .Where(group => group.Select(entry => entry.SubAreaId).Distinct().Count() >= 2)
                .ToList();

            int familyId;
            int subAreaAId;
            int subAreaBId;
            int mainMonsterId;

            if (sharedFamilies.Count > 0)
            {
                // Prefer a genuinely shared family when the area's data offers
                // one. This keeps the strongest possible narrative link.
                var family = sharedFamilies[random.Next(sharedFamilies.Count)];
                var subAreas = family.Select(entry => entry.SubAreaId).Distinct().ToList();
                subAreaAId = subAreas[random.Next(subAreas.Count)];
                var otherSubAreas = subAreas.Where(id => id != subAreaAId).ToList();
                subAreaBId = otherSubAreas[random.Next(otherSubAreas.Count)];
                familyId = family.Key;

                var familyMonsters = family
                    .Where(entry => entry.SubAreaId == subAreaAId)
                    .Select(entry => entry.Monster.MonsterId)
                    .Distinct()
                    .ToList();
                if (familyMonsters.Count == 0)
                    familyMonsters = family.Select(entry => entry.Monster.MonsterId).Distinct().ToList();
                mainMonsterId = familyMonsters[random.Next(familyMonsters.Count)];
            }
            else
            {
                // In the live Dofus data, ordinary families are commonly split
                // between one open-world sub-area and one dungeon/interior
                // sub-area. Dungeon candidates are intentionally excluded from
                // normal hunting contracts, so requiring a family to exist in
                // both remaining open-world sub-areas rejects valid zones such
                // as Astrub. Keep the series link through its fixed pair of
                // sub-areas and let chapter 2 use the family pool of sub-area B.
                var primaryCandidates = validCandidates
                    .Where(candidate => candidate.Monsters.Any(monster => monster.FamilyId > 0))
                    .ToList();
                if (primaryCandidates.Count == 0 || validCandidates.Count < 2)
                    return false;

                var primary = primaryCandidates[random.Next(primaryCandidates.Count)];
                var secondaryCandidates = validCandidates
                    .Where(candidate => candidate.SubAreaId != primary.SubAreaId)
                    .ToList();
                if (secondaryCandidates.Count == 0)
                    return false;

                var primaryFamilies = primary.Monsters
                    .Where(monster => monster.FamilyId > 0)
                    .GroupBy(monster => monster.FamilyId)
                    .ToList();
                if (primaryFamilies.Count == 0)
                    return false;

                var primaryFamily = primaryFamilies[random.Next(primaryFamilies.Count)];
                subAreaAId = primary.SubAreaId;
                subAreaBId = secondaryCandidates[random.Next(secondaryCandidates.Count)].SubAreaId;
                familyId = primaryFamily.Key;
                var primaryFamilyMonsters = primaryFamily
                    .Select(monster => monster.MonsterId)
                    .Distinct()
                    .ToList();
                mainMonsterId = primaryFamilyMonsters[random.Next(primaryFamilyMonsters.Count)];
            }

            var selected = new BountyHuntingSeriesState(
                characterId, areaId, familyId, mainMonsterId,
                subAreaAId, subAreaBId, 0, 0);
            if (!IsValid(selected, characterId, areaId))
                return false;

            state = selected;
            return true;
        }

        internal static DungeonRecord SelectFinalDungeon(int playerLevel,
            IEnumerable<DungeonRecord> relatedDungeons,
            IEnumerable<DungeonRecord> recruiterAreaDungeons,
            IEnumerable<DungeonRecord> allDungeons,
            Random rng)
        {
            var random = rng ?? new Random(0);
            var related = NormalizeFinalDungeonCandidates(relatedDungeons);
            var recruiterArea = NormalizeFinalDungeonCandidates(recruiterAreaDungeons);
            var all = NormalizeFinalDungeonCandidates(allDungeons);

            var selected = SelectRandom(related, random);
            if (selected != null)
                return selected;

            var safePlayerLevel = Math.Max(1, Math.Min(200, playerLevel));
            var bracketMin = ((safePlayerLevel - 1) / 20) * 20 + 1;
            var bracketMax = Math.Min(200, bracketMin + 19);

            selected = SelectRandom(recruiterArea.Where(dungeon =>
                IsInLevelBracket(dungeon, bracketMin, bracketMax)), random);
            if (selected != null)
                return selected;

            selected = SelectRandom(all.Where(dungeon =>
                IsInLevelBracket(dungeon, bracketMin, bracketMax)), random);
            if (selected != null)
                return selected;

            // The exact bracket should normally contain several dungeons. If
            // it does not, keep the final a dungeon by first widening inside
            // the recruiter's area, then across the whole game. The closest
            // level wins; ties remain random so repeated series do not all
            // converge on the same dungeon.
            selected = SelectNearestDungeon(recruiterArea, safePlayerLevel, random);
            if (selected != null)
                return selected;

            return SelectNearestDungeon(all, safePlayerLevel, random);
        }

        private static List<DungeonRecord> NormalizeFinalDungeonCandidates(
            IEnumerable<DungeonRecord> candidates)
        {
            return (candidates ?? Enumerable.Empty<DungeonRecord>())
                .Where(IsUsableFinalDungeon)
                .GroupBy(dungeon => dungeon.Id)
                .Select(group => group.First())
                .ToList();
        }

        private static bool IsUsableFinalDungeon(DungeonRecord dungeon)
        {
            return dungeon != null && dungeon.Id > 0 &&
                dungeon.OptimalPlayerLevel > 0 &&
                dungeon.EntranceMapId > 0 &&
                dungeon.MapIds != null && dungeon.MapIds.Length > 0;
        }

        private static bool IsInLevelBracket(DungeonRecord dungeon, int bracketMin, int bracketMax)
        {
            return dungeon.OptimalPlayerLevel >= bracketMin &&
                dungeon.OptimalPlayerLevel <= bracketMax;
        }

        private static DungeonRecord SelectRandom(IEnumerable<DungeonRecord> candidates, Random rng)
        {
            var pool = (candidates ?? Enumerable.Empty<DungeonRecord>()).ToList();
            return pool.Count == 0 ? null : pool[rng.Next(pool.Count)];
        }

        private static DungeonRecord SelectNearestDungeon(IEnumerable<DungeonRecord> candidates,
            int playerLevel, Random rng)
        {
            var pool = (candidates ?? Enumerable.Empty<DungeonRecord>()).ToList();
            if (pool.Count == 0)
                return null;

            var nearestDistance = pool.Min(dungeon =>
                Math.Abs(dungeon.OptimalPlayerLevel - playerLevel));
            return SelectRandom(pool.Where(dungeon =>
                Math.Abs(dungeon.OptimalPlayerLevel - playerLevel) == nearestDistance), rng);
        }

        public static int GetMinimumKillCount(int zoneLevel, int chapter)
        {
            var safeLevel = Math.Max(1, Math.Min(200, zoneLevel));
            var baseCount = 3 + (int)Math.Ceiling(safeLevel / 10d);
            var multiplier = chapter <= 1 ? 1d : chapter == 2 ? 1.35d : 1.75d;
            return Math.Max(3, (int)Math.Ceiling(baseCount * multiplier));
        }

        public static int GetMaximumKillCount(int zoneLevel, int chapter)
        {
            return GetMinimumKillCount(zoneLevel, chapter) + Math.Max(2, chapter + 1);
        }

        public static int GetTargetVariance(int chapter)
        {
            return Math.Max(1, Math.Min(3, chapter));
        }

        public static int GetFinalKillBudget(int zoneLevel, int chapter = 0)
        {
            if (chapter > 0)
                return GetMinimumKillCount(zoneLevel, chapter) * GetTargetVariance(chapter);

            return GetMinimumKillCount(zoneLevel, 3) * 4 + 8;
        }

        public static bool IsSeriesSlot(BountySlotRecord slot)
        {
            return slot != null && string.Equals(slot.CycleRoute, SlotMarker,
                StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsFinalSlot(BountySlotRecord slot)
        {
            return slot != null && string.Equals(slot.CycleRoute, FinalSlotMarker,
                StringComparison.OrdinalIgnoreCase);
        }

        public static Dictionary<string, object> BuildOverlayEntry(BountyHuntingSeriesState state,
            string familyName, string subAreaAName, string subAreaBName, string finalPreview)
        {
            var safeState = state ?? new BountyHuntingSeriesState(0, 0, 0, 0, 0, 0, 0, 0);
            var chapter = safeState.IsFinale ? "finale" : safeState.CurrentChapter.ToString();
            var chapterLabel = safeState.IsFinale
                ? "Finale"
                : "Chapitre " + safeState.CurrentChapter;

            return new Dictionary<string, object>
            {
                { "id", "hunting" },
                { "label", "Chasse" },
                { "icon", "C" },
                { "color", 12628275 },
                { "step", safeState.Step },
                { "current", safeState.Step },
                { "target", 10 },
                { "nextPip", safeState.IsFinale ? 10 : (safeState.CurrentChapter * 3) },
                { "nextKind", "series" },
                { "ready", false },
                { "route", null },
                { "badge", null },
                { "pending", null },
                { "deferred", 0 },
                { "stars", 0 },
                { "reward", chapterLabel },
                { "seriesModel", "hunting" },
                { "family", familyName ?? string.Empty },
                { "subAreaA", subAreaAName ?? string.Empty },
                { "subAreaB", subAreaBName ?? string.Empty },
                { "chapter", chapter },
                { "chapterLabel", chapterLabel },
                { "finalRevealed", true },
                { "finalPreview", finalPreview ?? string.Empty },
                { "campaign", state != null },
                { "complete", safeState.IsComplete },
                { "chapterName", BountyCampaign.GetChapterName(safeState.CurrentChapter) },
                { "titleReward", BountyCampaign.ScoutTitle },
                { "directive", safeState.IsComplete
                    ? "Votre expédition est accomplie. La milice reconnaît vos exploits."
                    : safeState.IsFinale
                        ? "Terminez le donjon pour sceller votre campagne."
                        : "Accomplissez les trois missions du chapitre, dans l'ordre de votre choix." },
                { "rerollAllowed", false }
            };
        }

        private static BountyHuntingSeriesStateRecord ToRecord(BountyHuntingSeriesState state)
        {
            return new BountyHuntingSeriesStateRecord
            {
                CharacterId = state.CharacterId,
                AreaId = state.AreaId,
                MainFamilyId = state.MainFamilyId,
                MainMonsterId = state.MainMonsterId,
                SubAreaAId = state.SubAreaAId,
                SubAreaBId = state.SubAreaBId,
                Step = state.Step,
                CompletedInChapter = state.CompletedInChapter,
                FinalDungeonId = state.FinalDungeonId,
                UpdatedAt = state.UpdatedAt
            };
        }

        private static BountyHuntingSeriesState FromRecord(BountyHuntingSeriesStateRecord record)
        {
            return new BountyHuntingSeriesState(
                record.CharacterId,
                record.AreaId,
                record.MainFamilyId,
                record.MainMonsterId,
                record.SubAreaAId,
                record.SubAreaBId,
                record.Step,
                record.CompletedInChapter,
                record.FinalDungeonId,
                record.UpdatedAt);
        }

        private static void ExecuteDb(Action action)
        {
            ExecuteDb(() =>
            {
                action();
                return true;
            });
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            T result = default(T);
            ExceptionDispatchInfo captured = null;
            using (var done = new ManualResetEventSlim(false))
            {
                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception exception)
                    {
                        captured = ExceptionDispatchInfo.Capture(exception);
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                done.Wait();
            }

            captured?.Throw();
            return result;
        }
    }
}
