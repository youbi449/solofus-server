using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NLog;
using Stump.Core.Mathematics;
using Stump.Core.Timers;
using Stump.Core.Threading;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Population.Activities;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Maps.Spawns;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Gère le cycle de vie des personnages IA décoratifs à travers le monde.
    ///
    /// La population est désormais pilotée par SubArea :
    ///   - Le budget de chaque SubArea est calculé via une densité (PNJ / map éligible)
    ///   - Les PNJ sont distribués aléatoirement sur les maps de la SubArea au démarrage
    ///   - Lors d'un changement de map inter-SubArea, si la SubArea destination est pleine,
    ///     un PNJ existant est évincé pour laisser la place au nouvel arrivant
    /// </summary>
    public class PopulationManager
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static readonly AsyncRandom s_random = new AsyncRandom();

        private static PopulationManager s_instance;
        public static PopulationManager Instance => s_instance ?? (s_instance = new PopulationManager());

        #region Configuration

        public bool Enabled { get; private set; } = false;
        public bool SpawnEverywhereOnServerStart { get; private set; } = false;
        public bool KeepPopulationAliveWithoutPlayers { get; private set; } = false;
        public int ProgressiveSpawnBatchSize { get; private set; } = 1;
        public int ProgressiveSpawnIntervalMs { get; private set; } = 750;
        public int MaxDynamicPopulationPerSubArea { get; private set; } = 40;
        public int InactiveSubAreaDespawnDelaySeconds { get; private set; } = 90;
        public int MaxDynamicPopulationGlobal { get; private set; } = 350;
        public int MaxLivePopulationGlobal { get; private set; } = 120;
        public int MaxGhostPopulationGlobal { get; private set; } = 8000;
        public int GhostMovementBudgetPerTick { get; private set; } = 80;
        public bool UseGhostLod { get; private set; }

        public float DefaultMinDensity { get; private set; } = 0.3f;
        public float DefaultMaxDensity { get; private set; } = 0.8f;
        public int MaxPerSingleMap { get; private set; } = 3;
        public int DynamicPopulationTargetPerMap { get; private set; } = 3;
        public string PopulationGuildName { get; private set; } = "Aventuriers";
        public int PopulationGuildChancePercent { get; private set; } = 40;

        public int MinLevel { get; private set; } = 1;
        public int MaxLevel { get; private set; } = 200;
        public int MinMoveDelaySeconds { get; private set; } = 60;
        public int MaxMoveDelaySeconds { get; private set; } = 180;
        public int MapReturnCooldownSeconds { get; private set; } = 60;
        public int MovementTickIntervalMs { get; private set; } = 5000;
        public int MapChangeChancePercent { get; private set; } = 12;
        public bool PopulationLoadGuardEnabled { get; private set; } = true;
        public int PopulationLoadPauseThresholdPercent { get; private set; } = 85;
        public int PopulationLoadResumeThresholdPercent { get; private set; } = 70;
        public int IdleProfilePercent { get; private set; } = 60;
        public int TravellerProfilePercent { get; private set; } = 40;
        public int GathererProfilePercent { get; private set; } = 0;
        public bool EnableGatherActivity { get; private set; } = false;
        public int GatherRetryDelaySeconds { get; private set; } = 10;
        public bool EnableAmbientPopulationFights { get; private set; } = false;
        public int AmbientFightChancePercent { get; private set; } = 5;
        public int AmbientFightMinDelaySeconds { get; private set; } = 45;
        public int AmbientFightMaxDelaySeconds { get; private set; } = 120;
        public int MaxAmbientFightsPerMap { get; private set; } = 1;
        public int MaxAmbientFightsPerSubArea { get; private set; } = 2;
        public bool AmbientFightNoReward { get; private set; } = true;
        public bool EnablePopulationPvmFights { get; private set; } = false;
        public int PopulationPvmFightChancePercent { get; private set; } = 25;
        public int PopulationPvmMinDelaySeconds { get; private set; } = 120;
        public int PopulationPvmMaxDelaySeconds { get; private set; } = 240;
        public int PopulationPvmPlacementSeconds { get; private set; } = 8;
        public int MaxPopulationPvmFightsGlobal { get; private set; } = 3;
        public int MaxPopulationPvmFightsPerMap { get; private set; } = 1;
        public int MaxPopulationPvmFightsPerSubArea { get; private set; } = 1;
        public int MaxPopulationPvmMonsterGroupSize { get; private set; } = 3;
        public int MaxPopulationPvmLevelDelta { get; private set; } = 15;
        public int PopulationPvmMaxDurationSeconds { get; private set; } = 180;
        public int PopulationPvmPlayerAvoidDistanceCells { get; private set; } = 8;

        public string ConfigurationPath { get; private set; }

        private Dictionary<int, SubAreaPopulationProfile> m_subAreaProfiles
            = new Dictionary<int, SubAreaPopulationProfile>();

        #endregion

        #region State

        /// <summary>Tracking par map — utilisé pour le tick de mouvement.</summary>
        private readonly ConcurrentDictionary<int, List<PopulationCharacter>> m_populationByMap
            = new ConcurrentDictionary<int, List<PopulationCharacter>>();

        /// <summary>Tracking par SubArea — utilisé pour le contrôle du budget.</summary>
        private readonly ConcurrentDictionary<int, List<PopulationCharacter>> m_populationBySubArea
            = new ConcurrentDictionary<int, List<PopulationCharacter>>();

        private readonly HashSet<int> m_excludedMapIds = new HashSet<int>();
        private readonly HashSet<int> m_excludedSubAreaIds = new HashSet<int>();
        private readonly ConcurrentDictionary<string, int> m_reservedGatherTargets = new ConcurrentDictionary<string, int>();
        private readonly ConcurrentDictionary<int, AmbientPopulationFight> m_ambientFights = new ConcurrentDictionary<int, AmbientPopulationFight>();
        private readonly ConcurrentDictionary<int, int> m_ambientFightsByMap = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, int> m_ambientFightsBySubArea = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, DateTime> m_nextAmbientFightByMap = new ConcurrentDictionary<int, DateTime>();
        private readonly ConcurrentDictionary<int, PopulationPvmFight> m_populationPvmFights = new ConcurrentDictionary<int, PopulationPvmFight>();
        private readonly ConcurrentDictionary<int, DateTime> m_nextPopulationPvmFightByMap = new ConcurrentDictionary<int, DateTime>();
        private readonly PopulationFightCapacity m_populationPvmCapacity = new PopulationFightCapacity();
        private readonly ConcurrentQueue<PopulationSpawnRequest> m_progressiveSpawnQueue = new ConcurrentQueue<PopulationSpawnRequest>();
        private readonly ConcurrentDictionary<int, byte> m_plannedSubAreas = new ConcurrentDictionary<int, byte>();
        private readonly ConcurrentDictionary<int, int> m_pendingPopulationByMap = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, int> m_pendingPopulationBySubArea = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, int> m_dynamicPopulationTargetBySubArea = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, int> m_worldPopulationTargetByMap = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<int, Map> m_worldPopulationMaps = new ConcurrentDictionary<int, Map>();
        private readonly ConcurrentQueue<int> m_worldPopulationRefillQueue = new ConcurrentQueue<int>();
        private readonly ConcurrentDictionary<int, byte> m_worldPopulationRefillQueuedMaps = new ConcurrentDictionary<int, byte>();
        private readonly PopulationActivityWindow m_populationActivityWindow = new PopulationActivityWindow();
        private readonly PopulationMapArrivalCapacity m_mapArrivalCapacity = new PopulationMapArrivalCapacity();
        private readonly PopulationSubAreaArrivalCapacity m_subAreaArrivalCapacity = new PopulationSubAreaArrivalCapacity();
        private readonly ConcurrentDictionary<int, PopulationMapChangeReservation> m_populationMapChangeReservations =
            new ConcurrentDictionary<int, PopulationMapChangeReservation>();
        private readonly PopulationGhostStore m_ghostStore = new PopulationGhostStore();
        private readonly ConcurrentDictionary<int, byte> m_materializedGhostIds = new ConcurrentDictionary<int, byte>();
        private readonly object m_dynamicSpawnSync = new object();

        private bool m_initialized;
        private Timer m_globalMovementTimer;
        private Timer m_progressiveSpawnTimer;
        private int m_movementTickRunning;
        private int m_progressiveSpawnTickRunning;
        private int m_nextAmbientFightId;
        private int m_ambientFightsCreated;
        private int m_ambientFightsEnded;
        private int m_pendingDynamicPopulation;
        private DateTime m_nextDynamicPopulationMaintenanceUtc = DateTime.MinValue;
        private DateTime m_lastPopulationLoadSampleUtc = DateTime.MinValue;
        private TimeSpan m_lastPopulationProcessCpuTime;
        private bool m_populationCreationPaused;
        private int m_populationLoadPercent;
        private int m_populationCompletedSpawns;
        private int m_populationRefillsQueued;
        private int m_populationMigrationsStarted;
        private int m_populationMigrationsCompleted;
        private int m_populationMigrationsRejected;
        private int m_populationSafetyPauses;
        private int m_populationCapacityViolations;
        private const int MaxPopulationMovesPerTick = 20;
        private const int LoadGuardMoveDelayMultiplier = 2;
        private int m_populationPrepareDiagnosticsLogged;

        #endregion

        #region Initialization

        public void Initialize()
        {
            if (m_initialized)
                return;

            LoadConfiguration();

            m_initialized = true;

            if (!Enabled)
            {
                logger.Info("Population system is disabled.");
                return;
            }

            if (UseGhostLod)
            {
                if (SpawnEverywhereOnServerStart)
                    BootstrapGhostPopulation();

                StartGlobalMovementLoop();

                logger.Info(
                    "Population ghost LOD initialized — config={0}, liveCap={1}, ghostCap={2}, ghostBudget={3}/tick, density={4}-{5}/map, subAreaProfiles={6}, levels {7}-{8}, ghostBootstrap={9}",
                    string.IsNullOrEmpty(ConfigurationPath) ? "defaults" : ConfigurationPath,
                    MaxLivePopulationGlobal,
                    MaxGhostPopulationGlobal,
                    GhostMovementBudgetPerTick,
                    DefaultMinDensity, DefaultMaxDensity,
                    m_subAreaProfiles.Count,
                    MinLevel, MaxLevel,
                    SpawnEverywhereOnServerStart);
                return;
            }

            if (SpawnEverywhereOnServerStart)
                QueueWorldPopulation();

            StartProgressiveSpawnLoop();
            StartGlobalMovementLoop();

            logger.Info(
                "Population system initialized — config={0}, activeMapTarget={1}, maxPerMap={2}, globalCap={3}, density={4}-{5}/map, subAreaProfiles={6}, levels {7}-{8}, mode={9}",
                string.IsNullOrEmpty(ConfigurationPath) ? "defaults" : ConfigurationPath,
                DynamicPopulationTargetPerMap,
                MaxPerSingleMap,
                MaxDynamicPopulationGlobal,
                DefaultMinDensity, DefaultMaxDensity,
                m_subAreaProfiles.Count,
                MinLevel, MaxLevel,
                SpawnEverywhereOnServerStart ? "world-bootstrap" : "player-centric");
        }

        private void LoadConfiguration()
        {
            var configuration = PopulationConfiguration.Load();

            Enabled = configuration.Enabled;
            SpawnEverywhereOnServerStart = configuration.SpawnEverywhereOnServerStart;
            KeepPopulationAliveWithoutPlayers = configuration.KeepPopulationAliveWithoutPlayers;
            ProgressiveSpawnBatchSize = configuration.ProgressiveSpawnBatchSize;
            ProgressiveSpawnIntervalMs = configuration.ProgressiveSpawnIntervalMs;
            MaxDynamicPopulationPerSubArea = configuration.MaxDynamicPopulationPerSubArea;
            InactiveSubAreaDespawnDelaySeconds = configuration.InactiveSubAreaDespawnDelaySeconds;
            MaxDynamicPopulationGlobal = configuration.MaxDynamicPopulationGlobal;
            MaxLivePopulationGlobal = configuration.MaxLivePopulationGlobal;
            MaxGhostPopulationGlobal = configuration.MaxGhostPopulationGlobal;
            GhostMovementBudgetPerTick = configuration.GhostMovementBudgetPerTick;
            UseGhostLod = Enabled;

            DefaultMinDensity = configuration.DefaultMinDensity;
            DefaultMaxDensity = configuration.DefaultMaxDensity;
            MaxPerSingleMap = configuration.MaxPerSingleMap;
            DynamicPopulationTargetPerMap = Math.Min(configuration.DynamicPopulationTargetPerMap, MaxPerSingleMap);
            PopulationGuildName = configuration.PopulationGuildName;
            PopulationGuildChancePercent = configuration.PopulationGuildChancePercent;

            MinLevel = configuration.MinLevel;
            MaxLevel = configuration.MaxLevel;
            MinMoveDelaySeconds = configuration.MinMoveDelaySeconds;
            MaxMoveDelaySeconds = configuration.MaxMoveDelaySeconds;
            MapReturnCooldownSeconds = configuration.MapReturnCooldownSeconds;
            MovementTickIntervalMs = configuration.MovementTickIntervalMs;
            MapChangeChancePercent = configuration.MapChangeChancePercent;
            PopulationLoadGuardEnabled = configuration.PopulationLoadGuardEnabled;
            PopulationLoadPauseThresholdPercent = configuration.PopulationLoadPauseThresholdPercent;
            PopulationLoadResumeThresholdPercent = configuration.PopulationLoadResumeThresholdPercent;
            IdleProfilePercent = configuration.IdleProfilePercent;
            TravellerProfilePercent = configuration.TravellerProfilePercent;
            GathererProfilePercent = configuration.GathererProfilePercent;
            EnableGatherActivity = configuration.EnableGatherActivity;
            GatherRetryDelaySeconds = configuration.GatherRetryDelaySeconds;
            EnableAmbientPopulationFights = configuration.EnableAmbientPopulationFights;
            AmbientFightChancePercent = configuration.AmbientFightChancePercent;
            AmbientFightMinDelaySeconds = configuration.AmbientFightMinDelaySeconds;
            AmbientFightMaxDelaySeconds = configuration.AmbientFightMaxDelaySeconds;
            MaxAmbientFightsPerMap = configuration.MaxAmbientFightsPerMap;
            MaxAmbientFightsPerSubArea = configuration.MaxAmbientFightsPerSubArea;
            AmbientFightNoReward = configuration.AmbientFightNoReward;
            EnablePopulationPvmFights = configuration.EnablePopulationPvmFights;
            PopulationPvmFightChancePercent = configuration.PopulationPvmFightChancePercent;
            PopulationPvmMinDelaySeconds = configuration.PopulationPvmMinDelaySeconds;
            PopulationPvmMaxDelaySeconds = configuration.PopulationPvmMaxDelaySeconds;
            PopulationPvmPlacementSeconds = configuration.PopulationPvmPlacementSeconds;
            MaxPopulationPvmFightsGlobal = configuration.MaxPopulationPvmFightsGlobal;
            MaxPopulationPvmFightsPerMap = configuration.MaxPopulationPvmFightsPerMap;
            MaxPopulationPvmFightsPerSubArea = configuration.MaxPopulationPvmFightsPerSubArea;
            MaxPopulationPvmMonsterGroupSize = configuration.MaxPopulationPvmMonsterGroupSize;
            MaxPopulationPvmLevelDelta = configuration.MaxPopulationPvmLevelDelta;
            PopulationPvmMaxDurationSeconds = configuration.PopulationPvmMaxDurationSeconds;
            PopulationPvmPlayerAvoidDistanceCells = configuration.PopulationPvmPlayerAvoidDistanceCells;
            ConfigurationPath = configuration.SourcePath;

            m_subAreaProfiles = new Dictionary<int, SubAreaPopulationProfile>(configuration.SubAreaProfiles);

            m_excludedMapIds.Clear();
            foreach (var id in configuration.ExcludedMapIds)
                m_excludedMapIds.Add(id);

            m_excludedSubAreaIds.Clear();
            foreach (var id in configuration.ExcludedSubAreaIds)
                m_excludedSubAreaIds.Add(id);
        }

        #endregion

        #region Bootstrap / Runtime

        private void QueueWorldPopulation()
        {
            var mapsById = World.Instance.GetSubAreas()
                .Where(subArea => !IsSubAreaExcluded(subArea))
                .SelectMany(subArea => subArea.Maps)
                .Where(IsEligibleWorldPopulationMap)
                .GroupBy(map => map.Id)
                .Select(group => group.First())
                .ToDictionary(map => map.Id);
            m_worldPopulationMaps.Clear();
            m_worldPopulationTargetByMap.Clear();
            foreach (var map in mapsById.Values)
            {
                m_worldPopulationMaps.TryAdd(map.Id, map);
                m_worldPopulationTargetByMap[map.Id] = ResolveDensityBasedMapTarget(map);
            }

            var mapTargets = m_worldPopulationTargetByMap
                .Select(entry => new KeyValuePair<int, int>(entry.Key, entry.Value));
            var plan = PopulationBootstrapPlanner.Plan(mapTargets);
            var queued = 0;
            var targetActors = m_worldPopulationTargetByMap.Values.Sum();

            lock (m_dynamicSpawnSync)
            {
                // Keep only the first world-wide round in the pending queue.
                // Later actors are added by the slow refill loop so pending
                // capacity does not make every destination look full.
                foreach (var allocation in plan.Where(entry => entry.Round == 0))
                {
                    Map map;
                    if (!mapsById.TryGetValue(allocation.MapId, out map))
                        continue;

                    var target = GetWorldPopulationTargetForMap(map);
                    if (target <= 0)
                        continue;

                    int pendingOnMap;
                    m_pendingPopulationByMap.TryGetValue(map.Id, out pendingOnMap);
                    if (GetTrackedPopulationCount(map.Id) + pendingOnMap >= target)
                        continue;

                    m_progressiveSpawnQueue.Enqueue(new PopulationSpawnRequest(map.SubArea, map, true));
                    m_pendingPopulationByMap.AddOrUpdate(map.Id, 1, (_, count) => count + 1);
                    m_pendingPopulationBySubArea.AddOrUpdate(map.SubArea.Id, 1, (_, count) => count + 1);
                    m_pendingDynamicPopulation++;
                    queued++;
                }
            }

            logger.Info(
                "Population bootstrap queued - maps={0}, densityTargets={1}, targetActors={2}, queued={3}",
                mapsById.Count,
                m_worldPopulationTargetByMap.Count(entry => entry.Value > 0),
                targetActors,
                queued);
        }

        #region Ghost LOD

        private void BootstrapGhostPopulation()
        {
            var mapsById = World.Instance.GetSubAreas()
                .Where(subArea => !IsSubAreaExcluded(subArea))
                .SelectMany(subArea => subArea.Maps)
                .Where(IsEligibleWorldPopulationMap)
                .GroupBy(map => map.Id)
                .Select(group => group.First())
                .ToDictionary(map => map.Id);

            m_worldPopulationMaps.Clear();
            m_worldPopulationTargetByMap.Clear();

            var created = 0;
            foreach (var map in mapsById.Values)
            {
                m_worldPopulationMaps.TryAdd(map.Id, map);
                var target = ResolveDensityBasedMapTarget(map);
                m_worldPopulationTargetByMap[map.Id] = target;
                created += EnsureGhostPopulationForMap(map, target);
            }

            logger.Info(
                "Population ghost bootstrap completed - maps={0}, ghosts={1}, targetActors={2}",
                mapsById.Count,
                m_ghostStore.Count,
                m_worldPopulationTargetByMap.Values.Sum());
        }

        private int EnsureGhostPopulationForMap(Map map, int? explicitTarget = null)
        {
            if (!UseGhostLod || map == null || IsMapExcluded(map))
                return 0;

            var target = explicitTarget ?? GetWorldPopulationTargetForMap(map);
            if (target <= 0)
                return 0;

            var missing = Math.Max(0, target - m_ghostStore.CountOnMap(map.Id));
            if (missing <= 0)
                return 0;

            var created = 0;
            for (var i = 0; i < missing; i++)
            {
                if (m_ghostStore.Count >= MaxGhostPopulationGlobal)
                    break;

                var ghost = CreateRandomGhost(map);
                if (ghost == null)
                    continue;

                m_ghostStore.Add(ghost);
                created++;
            }

            return created;
        }

        private void MaterializeGhostsForMap(Map map)
        {
            if (!UseGhostLod || map == null || IsMapExcluded(map))
                return;

            EnsureGhostPopulationForMap(map);

            var target = GetWorldPopulationTargetForMap(map);
            var liveCount = GetTrackedPopulationCount(map.Id);
            var ghostCount = m_ghostStore.CountOnMap(map.Id);
            var materializeCount = PopulationGhostMaterializePolicy.CalculateMaterializeCount(
                ghostCount,
                liveCount,
                target,
                GetTotalPopulationCount(),
                MaxLivePopulationGlobal);

            if (materializeCount <= 0)
                return;

            var ghosts = m_ghostStore.GetGhostsOnMap(map.Id).Take(materializeCount).ToArray();
            foreach (var ghost in ghosts)
            {
                if (!m_ghostStore.Remove(ghost.Id))
                    continue;

                var population = PopulationCharacter.FromGhost(ghost, map);
                if (population == null)
                {
                    m_ghostStore.Add(ghost);
                    continue;
                }

                AddMaterializedPopulationActor(map, population);
                m_materializedGhostIds.TryAdd(ghost.Id, 0);
            }

            logger.Debug(
                "Population ghosts materialized - map={0}, live={1}, ghostsRemaining={2}, target={3}",
                map.Id,
                GetTrackedPopulationCount(map.Id),
                m_ghostStore.CountOnMap(map.Id),
                target);
        }

        private void AddMaterializedPopulationActor(Map map, PopulationCharacter population)
        {
            if (map == null || population == null)
                return;

            var subArea = map.SubArea;
            if (subArea == null)
                return;

            var mapList = m_populationByMap.GetOrAdd(map.Id, _ => new List<PopulationCharacter>());
            var subAreaList = m_populationBySubArea.GetOrAdd(subArea.Id, _ => new List<PopulationCharacter>());

            population.IsDynamicPopulation = true;
            population.ProfileType = PopulationActivityPolicy.GetProfileForPopulationActor(
                isWorldBootstrapActor: true,
                requestedProfile: population.ProfileType);
            AssignActivityForProfile(population);
            map.Enter(population);

            lock (mapList)
                mapList.Add(population);

            lock (subAreaList)
                subAreaList.Add(population);
        }

        private void DematerializeToGhost(PopulationCharacter popChar, Map destinationMap = null, short? destinationCellId = null)
        {
            if (!UseGhostLod || popChar == null)
                return;

            var map = destinationMap ?? popChar.Map;
            if (map == null)
                return;

            var ghost = PopulationGhost.FromLive(popChar);
            if (ghost == null)
                return;

            if (destinationMap != null && destinationCellId.HasValue)
            {
                ghost.MapId = destinationMap.Id;
                ghost.CellId = destinationCellId.Value;
            }

            RemoveLivePopulationTracking(popChar, skipPopulationMode: true);
            popChar.CancelPendingVisualActions();
            popChar.CurrentActivity = null;

            if (popChar.Map != null && popChar.Map.IsActor(popChar))
                popChar.Map.Leave(popChar);

            m_materializedGhostIds.TryRemove(ghost.Id, out _);
            if (m_ghostStore.Count < MaxGhostPopulationGlobal)
                m_ghostStore.Add(ghost);

            popChar.Dispose();
        }

        private void RemoveLivePopulationTracking(PopulationCharacter popChar, bool skipPopulationMode)
        {
            var map = popChar.Map;
            if (map == null)
                return;

            if (m_populationByMap.TryGetValue(map.Id, out var mapList))
            {
                lock (mapList)
                    mapList.Remove(popChar);

                if (mapList.Count == 0)
                {
                    m_populationByMap.TryRemove(map.Id, out _);
                    if (!skipPopulationMode)
                        map.Area.LeavePopulationMode();
                }
            }

            if (map.SubArea != null &&
                m_populationBySubArea.TryGetValue(map.SubArea.Id, out var subAreaList))
            {
                lock (subAreaList)
                {
                    subAreaList.Remove(popChar);
                    if (subAreaList.Count == 0)
                        m_populationBySubArea.TryRemove(map.SubArea.Id, out _);
                }
            }
        }

        private PopulationGhost CreateRandomGhost(Map map)
        {
            var breed = PopulationLookBuilder.GetRandomBreed();
            if (breed == null)
                return null;

            var sex = PopulationLookBuilder.GetRandomSex();
            var subAreaLevel = map.SubArea?.Record?.Level ?? 0;
            var level = PopulationLookBuilder.GetRandomLevelForSubArea((int)subAreaLevel, MinLevel, MaxLevel);
            var preferredElement = PopulationLookBuilder.GetRandomPreferredElement();
            var paletteIndex = PopulationLookBuilder.RollPaletteIndex();
            var headSkinIndex = PopulationLookBuilder.RollHeadIndex(breed, sex);
            var name = CharacterManager.Instance.GenerateName();
            var cell = map.GetRandomFreeCell();
            if (cell == null)
                return null;

            return new PopulationGhost
            {
                Id = PopulationCharacter.AllocateId(),
                MapId = map.Id,
                CellId = cell.Id,
                Direction = (DirectionsEnum)s_random.Next(0, 8),
                Name = name,
                BreedId = (sbyte)breed.Id,
                Sex = sex,
                Level = level,
                PreferredElement = preferredElement,
                PaletteIndex = paletteIndex,
                HeadSkinIndex = headSkinIndex,
                ProfileType = RollProfileForMap(map),
                GuildName = PopulationGuildPolicy.ResolveGuildName(
                    PopulationGuildName,
                    PopulationGuildChancePercent,
                    s_random.Next(100)),
                NextMoveUtc = PopulationGhostTickPolicy.ScheduleNextMoveUtc(
                    DateTime.UtcNow,
                    MinMoveDelaySeconds,
                    MaxMoveDelaySeconds,
                    s_random),
            };
        }

        private void TickGhostPopulation(DateTime nowUtc)
        {
            if (!UseGhostLod)
                return;

            m_ghostStore.Tick(
                nowUtc,
                GhostMovementBudgetPerTick,
                mapId => World.Instance.GetMap(mapId),
                IsEligibleWorldPopulationMap,
                HasRealPlayer,
                MinMoveDelaySeconds,
                MaxMoveDelaySeconds,
                MapChangeChancePercent,
                s_random);
        }

        private void DematerializeInactiveMap(Map map)
        {
            if (!UseGhostLod || map == null)
                return;

            List<PopulationCharacter> population;
            if (!m_populationByMap.TryGetValue(map.Id, out population))
                return;

            PopulationCharacter[] removable;
            lock (population)
            {
                removable = population
                    .Where(actor => !actor.IsInTemporaryFight && !actor.IsChallengePending && !actor.IsMapChangePending)
                    .ToArray();
            }

            foreach (var actor in removable)
                DematerializeToGhost(actor);
        }

        #endregion

        private void StartProgressiveSpawnLoop()
        {
            if (m_progressiveSpawnTimer != null)
                return;

            m_progressiveSpawnTimer = new Timer(
                _ => TickProgressivePopulationSpawn(),
                null,
                ProgressiveSpawnIntervalMs,
                ProgressiveSpawnIntervalMs);
        }

        private void TickProgressivePopulationSpawn()
        {
            if (!Enabled || !m_initialized)
                return;
            if (Interlocked.CompareExchange(ref m_progressiveSpawnTickRunning, 1, 0) != 0)
                return;

            try
            {
                if (ShouldPausePopulationCreation())
                    return;

                foreach (var request in DequeueSpawnBatch(m_progressiveSpawnQueue, ProgressiveSpawnBatchSize))
                    PrepareProgressivePopulationActor(request);
            }
            finally
            {
                Interlocked.Exchange(ref m_progressiveSpawnTickRunning, 0);
            }
        }

        private bool ShouldPausePopulationCreation()
        {
            SamplePopulationLoadGuard();
            return m_populationCreationPaused;
        }

        private void SamplePopulationLoadGuard()
        {
            if (!PopulationLoadGuardEnabled)
            {
                m_populationCreationPaused = false;
                return;
            }

            var nowUtc = DateTime.UtcNow;
            if (m_lastPopulationLoadSampleUtc != DateTime.MinValue &&
                (nowUtc - m_lastPopulationLoadSampleUtc).TotalSeconds < 2)
                return;

            try
            {
                var process = Process.GetCurrentProcess();
                var processCpuTime = process.TotalProcessorTime;

                if (m_lastPopulationLoadSampleUtc == DateTime.MinValue)
                {
                    m_lastPopulationLoadSampleUtc = nowUtc;
                    m_lastPopulationProcessCpuTime = processCpuTime;
                    return;
                }

                var elapsedSeconds = (nowUtc - m_lastPopulationLoadSampleUtc).TotalSeconds;
                var cpuSeconds = (processCpuTime - m_lastPopulationProcessCpuTime).TotalSeconds;
                var normalizedLoad = elapsedSeconds <= 0 || Environment.ProcessorCount <= 0
                    ? m_populationLoadPercent
                    : (int)Math.Round(Math.Max(0, cpuSeconds) /
                        (elapsedSeconds * Environment.ProcessorCount) * 100);

                m_lastPopulationLoadSampleUtc = nowUtc;
                m_lastPopulationProcessCpuTime = processCpuTime;
                m_populationLoadPercent = Math.Max(0, Math.Min(100, normalizedLoad));

                var wasPaused = m_populationCreationPaused;
                m_populationCreationPaused = PopulationLoadGuard.ShouldPause(
                    m_populationLoadPercent,
                    PopulationLoadPauseThresholdPercent,
                    PopulationLoadResumeThresholdPercent,
                    wasPaused);

                if (m_populationCreationPaused != wasPaused)
                {
                    if (m_populationCreationPaused)
                    {
                        Interlocked.Increment(ref m_populationSafetyPauses);
                        logger.Warn(
                            "Population creation paused by load guard - load={0}%, queue={1}, current={2}, pending={3}",
                            m_populationLoadPercent,
                            m_progressiveSpawnQueue.Count,
                            GetTotalPopulationCount(),
                            m_pendingDynamicPopulation);
                    }
                    else
                    {
                        logger.Info(
                            "Population creation resumed after load guard - load={0}%, queue={1}, current={2}, pending={3}",
                            m_populationLoadPercent,
                            m_progressiveSpawnQueue.Count,
                            GetTotalPopulationCount(),
                            m_pendingDynamicPopulation);
                    }
                }
            }
            catch (Exception ex)
            {
                // A missing process counter must never stop the population loop.
                logger.Debug(ex, "Population load guard could not read process CPU time.");
                m_populationCreationPaused = false;
            }
        }

        private void PrepareProgressivePopulationActor(PopulationSpawnRequest request)
        {
            // Equipment selection is expensive. Do it on this background timer,
            // then keep only the final map insertion on the gameplay thread.
            var diagnosticIndex = Interlocked.Increment(ref m_populationPrepareDiagnosticsLogged);
            var insertionQueued = false;

            try
            {
                if (request == null || request.Map == null || request.SubArea == null)
                {
                    if (diagnosticIndex <= 3)
                        logger.Debug("Population preparation skipped because the spawn request is incomplete.");
                    if (request != null && request.IsDynamic)
                        ReleasePendingDynamicSpawn(request);
                    return;
                }

                if (diagnosticIndex <= 3)
                    logger.Debug("Population preparation started - map={0}, area={1}",
                        request.Map.Id,
                        request.Map.Area == null ? 0 : request.Map.Area.Id);

                var population = CreateRandomPopulationCharacter(request.Map);
                if (population == null)
                {
                    if (diagnosticIndex <= 3)
                        logger.Debug("Population preparation returned no actor - map={0}", request.Map.Id);
                    if (request.IsDynamic)
                        ReleasePendingDynamicSpawn(request);
                    return;
                }

                var area = request.Map.Area;
                if (area == null)
                {
                    if (request.IsDynamic)
                        ReleasePendingDynamicSpawn(request);
                    return;
                }

                if (!area.IsRunning)
                    area.Start();

                insertionQueued = true;
                area.ExecuteInContext(() =>
                {
                    try
                    {
                        if (diagnosticIndex <= 3)
                            logger.Debug("Population insertion executing - map={0}", request.Map.Id);
                        AddPreparedPopulationActor(request, population);
                    }
                    finally
                    {
                        if (request.IsDynamic)
                            ReleasePendingDynamicSpawn(request);
                    }
                });

                if (diagnosticIndex <= 3)
                    logger.Debug("Population insertion queued - map={0}, areaRunning={1}",
                        request.Map.Id,
                        area.IsRunning);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Population preparation failed - map={0}", request?.Map?.Id);
                if (request != null && request.IsDynamic)
                    ReleasePendingDynamicSpawn(request);
            }

            if (request != null && request.IsDynamic && !insertionQueued)
            {
                ReleasePendingDynamicSpawn(request);
            }
        }

        private void AddPreparedPopulationActor(PopulationSpawnRequest request, PopulationCharacter population)
        {
            var map = request.Map;
            if (map == null || population == null || IsMapExcluded(map))
                return;

            var mapList = m_populationByMap.GetOrAdd(map.Id, _ => new List<PopulationCharacter>());
            var subAreaList = m_populationBySubArea.GetOrAdd(request.SubArea.Id, _ => new List<PopulationCharacter>());
            var arrivalReserved = !request.IsDynamic ||
                m_mapArrivalCapacity.TryReserve(
                    map.Id,
                    GetTrackedPopulationCount(map.Id),
                    GetWorldPopulationTargetForMap(map));
            if (!arrivalReserved)
            {
                population.Dispose();
                return;
            }

            try
            {
                bool isFirstOnMap;
                lock (mapList)
                    isFirstOnMap = mapList.Count == 0;

                population.IsDynamicPopulation = request.IsDynamic;
                population.ProfileType = RollProfileForMap(map);
                AssignActivityForProfile(population);
                map.Enter(population);

                lock (mapList)
                    mapList.Add(population);

                if (mapList.Count > MaxPerSingleMap)
                    Interlocked.Increment(ref m_populationCapacityViolations);

                lock (subAreaList)
                    subAreaList.Add(population);

                if (isFirstOnMap)
                    map.Area.EnterPopulationMode();

                if (request.IsDynamic)
                    Interlocked.Increment(ref m_populationCompletedSpawns);
            }
            finally
            {
                if (request.IsDynamic)
                    m_mapArrivalCapacity.Release(map.Id);
            }
        }

        private void ReleasePendingDynamicSpawn(PopulationSpawnRequest request)
        {
            if (request == null || !request.IsDynamic || !request.TryMarkPendingReleased())
                return;

            lock (m_dynamicSpawnSync)
            {
                if (request?.Map != null)
                {
                    int pendingOnMap;
                    if (m_pendingPopulationByMap.TryGetValue(request.Map.Id, out pendingOnMap))
                    {
                        if (pendingOnMap <= 1)
                            m_pendingPopulationByMap.TryRemove(request.Map.Id, out pendingOnMap);
                        else
                            m_pendingPopulationByMap[request.Map.Id] = pendingOnMap - 1;
                    }
                }

                if (request?.SubArea != null)
                {
                    int pendingInSubArea;
                    if (m_pendingPopulationBySubArea.TryGetValue(request.SubArea.Id, out pendingInSubArea))
                    {
                        if (pendingInSubArea <= 1)
                            m_pendingPopulationBySubArea.TryRemove(request.SubArea.Id, out pendingInSubArea);
                        else
                            m_pendingPopulationBySubArea[request.SubArea.Id] = pendingInSubArea - 1;
                    }
                }

                m_pendingDynamicPopulation = Math.Max(0, m_pendingDynamicPopulation - 1);

                if (SpawnEverywhereOnServerStart && request?.Map != null)
                {
                    int pendingOnMap;
                    m_pendingPopulationByMap.TryGetValue(request.Map.Id, out pendingOnMap);
                    if (GetTrackedPopulationCount(request.Map.Id) + pendingOnMap < GetWorldPopulationTargetForMap(request.Map))
                        RequestWorldPopulationRefill(request.Map);
                }
            }
        }

        internal static List<T> DequeueSpawnBatch<T>(ConcurrentQueue<T> queue, int batchSize)
        {
            var result = new List<T>(Math.Max(0, batchSize));
            if (queue == null || batchSize <= 0)
                return result;

            T item;
            while (result.Count < batchSize && queue.TryDequeue(out item))
                result.Add(item);

            return result;
        }

        private void StartGlobalMovementLoop()
        {
            if (m_globalMovementTimer != null)
                return;

            m_globalMovementTimer = new Timer(_ => TickPopulationMovement(), null, MovementTickIntervalMs, MovementTickIntervalMs);
        }

        private void TickPopulationMovement()
        {
            if (!Enabled || !m_initialized)
                return;
            if (Interlocked.CompareExchange(ref m_movementTickRunning, 1, 0) != 0)
                return;

            try
            {
                var now = DateTime.Now;
                var nowUtc = DateTime.UtcNow;
                var movesProcessed = 0;
                SamplePopulationLoadGuard();

                if (UseGhostLod)
                    TickGhostPopulation(nowUtc);

                foreach (var entry in m_populationByMap.ToArray())
                {
                    if (UseGhostLod && !HasRealPlayer(World.Instance.GetMap(entry.Key)))
                        continue;

                    if (!IsMapPopulationActive(entry.Key, nowUtc))
                        continue;

                    foreach (var popChar in entry.Value.ToArray())
                    {
                        if (movesProcessed >= MaxPopulationMovesPerTick)
                            break;

                        if (popChar == null || popChar.Map == null)
                            continue;
                        if (popChar.NextMoveDate > now)
                            continue;

                        TickPopulationCharacter(popChar);
                        movesProcessed++;
                    }

                    if (EnablePopulationPvmFights)
                        TryStartPopulationPvmFight(entry.Key, entry.Value, now);

                    if (movesProcessed >= MaxPopulationMovesPerTick)
                        break;
                }

                MaintainDynamicPopulation(nowUtc);
            }
            finally
            {
                Interlocked.Exchange(ref m_movementTickRunning, 0);
            }
        }

        private void TickPopulationCharacter(PopulationCharacter popChar)
        {
            var map = popChar.Map;
            if (map == null)
                return;

            map.Area.ExecuteInContext(() =>
            {
                if (popChar.Map != map || !map.IsActor(popChar))
                    return;
                if (popChar.IsChallengePending || popChar.IsInTemporaryFight)
                    return;

                if (popChar.CurrentActivity == null)
                {
                    AssignActivityForProfile(popChar);
                }

                popChar.CurrentActivity.Tick(popChar);

                if (popChar.CurrentActivity is IdleActivity && !popChar.IsMapChangePending)
                {
                    if (ShouldChangeMap())
                    {
                        ScheduleMapChange(popChar);
                        return;
                    }

                    ScheduleNextMove(popChar);
                }
            });
        }

        public void ScheduleNextMove(PopulationCharacter popChar)
        {
            var delaySeconds = s_random.Next(MinMoveDelaySeconds, MaxMoveDelaySeconds + 1);
            if (m_populationCreationPaused)
                delaySeconds *= LoadGuardMoveDelayMultiplier;

            popChar.NextMoveDate = DateTime.Now.AddSeconds(delaySeconds);
        }

        public void ScheduleGatherRetry(PopulationCharacter popChar)
        {
            popChar.NextMoveDate = DateTime.Now.AddSeconds(GatherRetryDelaySeconds);
        }

        public bool ShouldChangeMap()
        {
            return s_random.Next(100) < MapChangeChancePercent;
        }

        public SkillHarvest TryReserveGatherTarget(PopulationCharacter popChar)
        {
            if (!EnableGatherActivity || popChar.Map == null)
                return null;

            var availableTargets = popChar.Map.GetInteractiveObjects()
                .SelectMany(x => x.GetSkills())
                .OfType<SkillHarvest>()
                .Where(IsGatherTargetAvailable)
                .OrderBy(x => s_random.Next())
                .ToArray();

            if (availableTargets.Length == 0)
                return null;

            var preferredTargets = availableTargets
                .Where(x => !popChar.HasRecentlyGathered(GetGatherTargetKey(x)))
                .ToArray();

            var candidates = preferredTargets.Length > 0 ? preferredTargets : availableTargets;

            foreach (var candidate in candidates)
            {
                var key = GetGatherTargetKey(candidate);
                if (m_reservedGatherTargets.TryAdd(key, popChar.Id))
                    return candidate;
            }

            return null;
        }

        public bool HasAvailableGatherTarget(PopulationCharacter popChar)
        {
            if (!EnableGatherActivity || popChar.Map == null)
                return false;

            return popChar.Map.GetInteractiveObjects()
                .SelectMany(x => x.GetSkills())
                .OfType<SkillHarvest>()
                .Any(IsGatherTargetAvailable);
        }

        public bool CanBeChallenged(PopulationCharacter popChar)
        {
            return popChar != null &&
                   popChar.Map != null &&
                   !popChar.IsChallengePending &&
                   !popChar.IsInTemporaryFight &&
                   !popChar.IsMapChangePending;
        }

        public void MarkChallengePending(PopulationCharacter popChar)
        {
            if (popChar == null)
                return;

            popChar.CancelPendingVisualActions();
            popChar.IsChallengePending = true;
            popChar.NextMoveDate = DateTime.MaxValue;
            popChar.CurrentActivity = null;
        }

        public void CancelChallenge(PopulationCharacter popChar)
        {
            if (popChar == null)
                return;

            popChar.IsChallengePending = false;
            popChar.IsInTemporaryFight = false;
            popChar.IsMapChangePending = false;

            if (popChar.Map != null && popChar.Map.IsActor(popChar))
                AssignActivityForProfile(popChar);
        }

        public ObjectPosition PrepareForFight(PopulationCharacter popChar)
        {
            if (popChar == null ||
                popChar.Map == null ||
                popChar.IsInTemporaryFight ||
                popChar.IsMapChangePending)
                return null;

            var savedPosition = new ObjectPosition(popChar.Position);

            popChar.CancelPendingVisualActions();
            popChar.IsChallengePending = false;
            popChar.IsInTemporaryFight = true;
            popChar.IsMapChangePending = false;
            popChar.NextMoveDate = DateTime.MaxValue;
            popChar.CurrentActivity = null;

            if (popChar.Map != null && popChar.Map.IsActor(popChar))
                popChar.Map.Leave(popChar);

            return savedPosition;
        }

        public void RestoreAfterFight(PopulationCharacter popChar, ObjectPosition savedPosition)
        {
            if (popChar == null || savedPosition == null || savedPosition.Map == null)
                return;

            savedPosition.Map.Area.ExecuteInContext(() =>
            {
                popChar.IsChallengePending = false;
                popChar.IsInTemporaryFight = false;
                popChar.IsMapChangePending = false;
                popChar.SetPositionForMapTransfer(new ObjectPosition(savedPosition));

                if (!savedPosition.Map.IsActor(popChar))
                    savedPosition.Map.Enter(popChar);

                AssignActivityForProfile(popChar);
            });
        }

        public void ReleaseGatherTarget(PopulationCharacter popChar, SkillHarvest target)
        {
            if (target == null)
                return;

            var key = GetGatherTargetKey(target);
            if (m_reservedGatherTargets.TryGetValue(key, out var ownerId) && ownerId == popChar.Id)
                m_reservedGatherTargets.TryRemove(key, out _);
        }

        private bool IsGatherTargetAvailable(SkillHarvest skill)
        {
            if (skill == null || skill.InteractiveObject == null)
                return false;
            if (skill.Harvested)
                return false;
            if (skill.InteractiveObject.State != InteractiveStateEnum.STATE_NORMAL)
                return false;

            return !m_reservedGatherTargets.ContainsKey(GetGatherTargetKey(skill));
        }

        public static string GetGatherTargetKey(SkillHarvest skill)
        {
            return string.Format("{0}:{1}:{2}", skill.InteractiveObject.Map.Id, skill.InteractiveObject.Id, skill.Id);
        }

        #endregion

        #region Real population PvM fights

        private void TryStartPopulationPvmFight(int mapId, List<PopulationCharacter> population, DateTime now)
        {
            if (!EnablePopulationPvmFights || MaxPopulationPvmFightsGlobal <= 0)
                return;
            if (population == null || population.Count == 0)
                return;

            DateTime nextAllowed;
            if (!m_nextPopulationPvmFightByMap.TryGetValue(mapId, out nextAllowed))
            {
                m_nextPopulationPvmFightByMap[mapId] = now.AddSeconds(
                    s_random.Next(PopulationPvmMinDelaySeconds, PopulationPvmMaxDelaySeconds + 1));
                return;
            }
            if (nextAllowed > now)
                return;

            m_nextPopulationPvmFightByMap[mapId] = now.AddSeconds(
                s_random.Next(PopulationPvmMinDelaySeconds, PopulationPvmMaxDelaySeconds + 1));
            if (s_random.Next(100) >= PopulationPvmFightChancePercent)
                return;

            PopulationCharacter candidate;
            lock (population)
            {
                candidate = population
                    .Where(IsPopulationPvmCandidate)
                    .OrderBy(_ => s_random.Next())
                    .FirstOrDefault();
            }

            var map = candidate?.Map;
            if (map == null || map.IsDungeon() || !HasRealPlayer(map))
                return;

            map.Area.ExecuteInContext(() => BeginPopulationPvmApproach(candidate));
        }

        private void BeginPopulationPvmApproach(PopulationCharacter population)
        {
            var map = population?.Map;
            var subArea = map?.SubArea;
            if (map == null || subArea == null || !map.IsActor(population))
                return;
            if (!m_populationPvmCapacity.TryReserve(
                map.Id,
                subArea.Id,
                MaxPopulationPvmFightsGlobal,
                MaxPopulationPvmFightsPerMap,
                MaxPopulationPvmFightsPerSubArea))
                return;

            var group = map.GetActors<MonsterGroup>()
                .Where(IsPopulationPvmMonsterGroupCandidate)
                .Where(entry => IsPopulationPvmLevelMatch(population.Level, entry, MaxPopulationPvmLevelDelta))
                .Where(entry => !IsMonsterGroupNearRealPlayer(map, entry, PopulationPvmPlayerAvoidDistanceCells))
                .OrderBy(_ => s_random.Next())
                .FirstOrDefault();
            if (group == null)
            {
                m_populationPvmCapacity.Release(map.Id, subArea.Id);
                return;
            }

            var path = BuildPathNextToMonsterGroup(map, population, group);
            if (path == null || path.IsEmpty())
            {
                m_populationPvmCapacity.Release(map.Id, subArea.Id);
                return;
            }

            MarkChallengePending(population);
            if (!population.PerformVisualMove(path))
            {
                CancelChallenge(population);
                m_populationPvmCapacity.Release(map.Id, subArea.Id);
                return;
            }

            var delayMs = PopulationCharacter.EstimateMoveDuration(path) + 350;
            map.Area.CallDelayed(delayMs, () => StartPopulationPvmFight(population, group, map, subArea));
        }

        private void StartPopulationPvmFight(PopulationCharacter population, MonsterGroup group, Map map, SubArea subArea)
        {
            if (population?.Map != map || group?.Map != map || !map.IsActor(population) ||
                !map.IsActor(group) || group.Fight != null || !population.IsChallengePending)
            {
                CancelChallenge(population);
                m_populationPvmCapacity.Release(map.Id, subArea.Id);
                return;
            }

            try
            {
                var fight = group.FightWithPopulation(
                    population,
                    PopulationPvmMaxDurationSeconds,
                    PopulationPvmPlacementSeconds);
                if (fight == null)
                {
                    CancelChallenge(population);
                    m_populationPvmCapacity.Release(map.Id, subArea.Id);
                    return;
                }

                var tracked = new PopulationPvmFight(fight.Id, map.Id, subArea.Id, population, group);
                if (!m_populationPvmFights.TryAdd(fight.Id, tracked))
                {
                    logger.Warn("[PopulationPvM] Fight {0} could not be tracked", fight.Id);
                    fight.FightEnded += _ => m_populationPvmCapacity.Release(map.Id, subArea.Id);
                }
                else
                {
                    fight.FightEnded += endedFight => CompletePopulationPvmFight(endedFight.Id);
                }
                logger.Info("[PopulationPvM] Fight #{0} started on map {1}: {2} level {3} vs {4} monster(s)",
                    fight.Id, map.Id, population.Name, population.Level, group.Count());
            }
            catch (Exception ex)
            {
                logger.Error(ex, "[PopulationPvM] Failed to start fight for {0} on map {1}", population?.Name, map?.Id);
                CancelChallenge(population);
                m_populationPvmCapacity.Release(map.Id, subArea.Id);
            }
        }

        private void CompletePopulationPvmFight(int fightId)
        {
            PopulationPvmFight tracked;
            if (!m_populationPvmFights.TryRemove(fightId, out tracked))
                return;

            m_populationPvmCapacity.Release(tracked.MapId, tracked.SubAreaId);
            logger.Info("[PopulationPvM] Fight #{0} ended on map {1}", fightId, tracked.MapId);
        }

        private bool IsPopulationPvmMonsterGroupCandidate(MonsterGroup group)
        {
            return group != null &&
                   group.Fight == null &&
                   group.SpawningPool is ClassicalSpawningPool &&
                   group.Count() > 0 &&
                   group.Count() <= MaxPopulationPvmMonsterGroupSize;
        }

        internal static bool IsMonsterGroupNearRealPlayer(Map map, MonsterGroup group, int avoidDistanceCells)
        {
            if (map == null || group?.Cell == null || avoidDistanceCells <= 0)
                return false;

            var groupPoint = group.Position.Point;
            return map.GetActors<Character>()
                .Where(IsRealPlayer)
                .Any(player =>
                    player?.Cell != null &&
                    groupPoint.ManhattanDistanceTo(player.Position.Point) <= (uint)avoidDistanceCells);
        }

        internal static bool IsPopulationPvmLevelMatch(ushort populationLevel, MonsterGroup group, int maxDelta)
        {
            if (group == null || group.Count() == 0)
                return false;

            var averageLevel = group.GetMonsters().Average(entry => (double)entry.Grade.Level);
            return Math.Abs(populationLevel - averageLevel) <= Math.Max(0, maxDelta);
        }

        private static bool IsPopulationPvmCandidate(PopulationCharacter population)
        {
            return population != null &&
                   population.Map != null &&
                   !population.IsChallengePending &&
                   !population.IsInTemporaryFight &&
                   !population.IsMapChangePending &&
                   !population.IsSpecialized &&
                   !population.IsMoving();
        }

        private static Path BuildPathNextToMonsterGroup(Map map, PopulationCharacter population, MonsterGroup group)
        {
            if (map == null || population == null || group?.Cell == null)
                return null;

            var pathfinder = new Pathfinder(map.CellsInfoProvider);
            return group.Position.Point.GetAdjacentCells(true)
                .Where(point => point.IsInMap())
                .Select(point => map.GetCell(point.CellId))
                .Where(cell => cell != null && cell.Walkable && !cell.NonWalkableDuringRP)
                .Select(cell => pathfinder.FindPath(population.Cell.Id, cell.Id, false))
                .Where(path => path != null && !path.IsEmpty())
                .OrderBy(path => path.MPCost)
                .FirstOrDefault();
        }

        private sealed class PopulationPvmFight
        {
            public PopulationPvmFight(int id, int mapId, int subAreaId,
                PopulationCharacter population, MonsterGroup group)
            {
                Id = id;
                MapId = mapId;
                SubAreaId = subAreaId;
                Population = population;
                Group = group;
            }

            public int Id { get; }
            public int MapId { get; }
            public int SubAreaId { get; }
            public PopulationCharacter Population { get; }
            public MonsterGroup Group { get; }
        }

        #endregion

        #region Ambient fights

        private void TryStartAmbientPopulationFight(int mapId, List<PopulationCharacter> population, DateTime now)
        {
            if (!EnableAmbientPopulationFights || MaxAmbientFightsPerMap <= 0 || MaxAmbientFightsPerSubArea <= 0)
                return;
            if (population == null || population.Count < 2)
                return;

            DateTime nextAllowed;
            if (m_nextAmbientFightByMap.TryGetValue(mapId, out nextAllowed) && nextAllowed > now)
                return;

            m_nextAmbientFightByMap[mapId] = now.AddSeconds(s_random.Next(AmbientFightMinDelaySeconds, AmbientFightMaxDelaySeconds + 1));
            if (s_random.Next(100) >= AmbientFightChancePercent)
                return;

            BeginAmbientPopulationFight(population, false);
        }

        private bool BeginAmbientPopulationFight(List<PopulationCharacter> population, bool completeImmediately)
        {
            var pair = SelectAmbientFightPair(population);
            if (pair == null)
                return false;

            var first = pair.First;
            var second = pair.Second;
            var map = first.Map;
            var subArea = map?.SubArea;
            if (map == null || subArea == null)
                return false;

            if (map.IsDungeon() || IsMapExcluded(map) || IsSubAreaExcluded(subArea))
                return false;
            if (GetActiveAmbientFightCount(m_ambientFightsByMap, map.Id) >= MaxAmbientFightsPerMap)
                return false;
            if (GetActiveAmbientFightCount(m_ambientFightsBySubArea, subArea.Id) >= MaxAmbientFightsPerSubArea)
                return false;

            var fightId = Interlocked.Increment(ref m_nextAmbientFightId);
            first.CancelPendingVisualActions();
            second.CancelPendingVisualActions();
            first.IsInTemporaryFight = true;
            second.IsInTemporaryFight = true;
            first.IsChallengePending = false;
            second.IsChallengePending = false;
            first.IsMapChangePending = false;
            second.IsMapChangePending = false;
            first.NextMoveDate = DateTime.MaxValue;
            second.NextMoveDate = DateTime.MaxValue;
            first.CurrentActivity = null;
            second.CurrentActivity = null;

            var ambientFight = new AmbientPopulationFight(fightId, map.Id, subArea.Id, first, second, DateTime.UtcNow);
            if (!m_ambientFights.TryAdd(fightId, ambientFight))
                return false;

            IncrementActiveAmbientFight(m_ambientFightsByMap, map.Id);
            IncrementActiveAmbientFight(m_ambientFightsBySubArea, subArea.Id);
            Interlocked.Increment(ref m_ambientFightsCreated);

            logger.Trace("[PopulationAmbientFight] Created ambient fight #{0} on map {1} subarea {2}: {3} vs {4} (noReward={5})",
                fightId, map.Id, subArea.Id, first.Name, second.Name, AmbientFightNoReward);

            if (completeImmediately)
            {
                CompleteAmbientPopulationFight(fightId);
            }
            else
            {
                var durationMs = s_random.Next(8000, 15001);
                ambientFight.CompletionTimer = map.Area.CallDelayed(durationMs, () => CompleteAmbientPopulationFight(fightId));
            }

            return true;
        }

        private AmbientPopulationFightPair SelectAmbientFightPair(List<PopulationCharacter> population)
        {
            PopulationCharacter[] candidates;
            lock (population)
            {
                candidates = population
                    .Where(IsAmbientFightCandidate)
                    .OrderBy(_ => s_random.Next())
                    .ToArray();
            }

            if (candidates.Length < 2)
                return null;

            return new AmbientPopulationFightPair(candidates[0], candidates[1]);
        }

        private static bool IsAmbientFightCandidate(PopulationCharacter popChar)
        {
            return popChar != null &&
                   popChar.Map != null &&
                   !popChar.IsChallengePending &&
                   !popChar.IsInTemporaryFight &&
                   !popChar.IsMapChangePending &&
                   !popChar.IsSpecialized &&
                   !popChar.IsMoving();
        }

        private void CompleteAmbientPopulationFight(int fightId)
        {
            AmbientPopulationFight fight;
            if (!m_ambientFights.TryRemove(fightId, out fight))
                return;

            if (fight.CompletionTimer != null)
            {
                fight.CompletionTimer.Stop();
                fight.CompletionTimer = null;
            }

            DecrementActiveAmbientFight(m_ambientFightsByMap, fight.MapId);
            DecrementActiveAmbientFight(m_ambientFightsBySubArea, fight.SubAreaId);

            RestoreAmbientFightActor(fight.First);
            RestoreAmbientFightActor(fight.Second);

            Interlocked.Increment(ref m_ambientFightsEnded);
            logger.Trace("[PopulationAmbientFight] Ended ambient fight #{0} on map {1} subarea {2} after {3:F1}s",
                fight.Id, fight.MapId, fight.SubAreaId, (DateTime.UtcNow - fight.CreatedAtUtc).TotalSeconds);
        }

        private void RestoreAmbientFightActor(PopulationCharacter popChar)
        {
            if (popChar == null)
                return;

            popChar.IsInTemporaryFight = false;
            popChar.IsChallengePending = false;
            popChar.IsMapChangePending = false;
            AssignActivityForProfile(popChar);
        }

        private static int GetActiveAmbientFightCount(ConcurrentDictionary<int, int> counts, int key)
        {
            int value;
            return counts.TryGetValue(key, out value) ? value : 0;
        }

        private static void IncrementActiveAmbientFight(ConcurrentDictionary<int, int> counts, int key)
        {
            counts.AddOrUpdate(key, 1, (_, value) => value + 1);
        }

        private static void DecrementActiveAmbientFight(ConcurrentDictionary<int, int> counts, int key)
        {
            counts.AddOrUpdate(key, 0, (_, value) => Math.Max(0, value - 1));
        }

        public PopulationAmbientSmokeResult RunAmbientFightSmoke(int requiredFights)
        {
            var target = Math.Max(1, requiredFights);
            var previousAmbientEnabled = EnableAmbientPopulationFights;
            var attempts = 0;

            EnableAmbientPopulationFights = false;
            CompleteAllAmbientFights();
            ResetStuckAmbientFightActors();

            var beforeCreated = m_ambientFightsCreated;
            var beforeEnded = m_ambientFightsEnded;

            try
            {
                while (m_ambientFightsCreated - beforeCreated < target && attempts < target * 25)
                {
                    attempts++;
                    foreach (var entry in m_populationByMap.ToArray().OrderBy(_ => s_random.Next()))
                    {
                        if (BeginAmbientPopulationFight(entry.Value, true))
                            break;
                    }
                }
            }
            finally
            {
                EnableAmbientPopulationFights = previousAmbientEnabled;
            }

            return new PopulationAmbientSmokeResult
            {
                RequiredAmbientFights = target,
                Attempts = attempts,
                SpawnedActors = GetTotalPopulationCount(),
                MapsPopulated = GetPopulatedMapCount(),
                SubAreasPopulated = GetPopulatedSubAreaCount(),
                AmbientFightsCreated = m_ambientFightsCreated - beforeCreated,
                AmbientFightsEnded = m_ambientFightsEnded - beforeEnded,
                StuckTemporaryFightActors = CountStuckTemporaryFightActors(),
                OrphanFights = m_ambientFights.Count,
                NoReward = AmbientFightNoReward
            };
        }

        public PopulationRuntimeSmokeResult RunPopulationRuntimeSmoke(int waitSeconds)
        {
            var safeWaitSeconds = Math.Max(1, Math.Min(300, waitSeconds));
            var before = GetPopulationRuntimeStats();
            var deadlineUtc = DateTime.UtcNow.AddSeconds(safeWaitSeconds);

            while (DateTime.UtcNow < deadlineUtc)
                Thread.Sleep(250);

            var after = GetPopulationRuntimeStats();

            return new PopulationRuntimeSmokeResult
            {
                WaitedSeconds = safeWaitSeconds,
                Before = before,
                After = after,
                BootstrapObserved = after.EligibleMapCount > 0 && after.TargetActorCount > 0,
                ProgressiveSpawnObserved = after.CreatedActorCount > before.CreatedActorCount ||
                                           after.CurrentActorCount > before.CurrentActorCount,
                MigrationObserved = after.MigrationsCompleted > before.MigrationsCompleted,
                ReplacementObserved = after.QueuedRefillCount > before.QueuedRefillCount,
                NoCapacityOverflow = after.CapacityViolationCount <= before.CapacityViolationCount
            };
        }

        private void CompleteAllAmbientFights()
        {
            foreach (var fightId in m_ambientFights.Keys.ToArray())
                CompleteAmbientPopulationFight(fightId);
        }

        private void ResetStuckAmbientFightActors()
        {
            foreach (var popChar in m_populationByMap.Values.SelectMany(entry =>
            {
                lock (entry)
                    return entry.ToArray();
            }))
            {
                if (!popChar.IsInTemporaryFight)
                    continue;

                popChar.IsInTemporaryFight = false;
                popChar.IsChallengePending = false;
                popChar.IsMapChangePending = false;
                AssignActivityForProfile(popChar);
            }
        }

        private int CountStuckTemporaryFightActors()
        {
            return m_populationByMap.Values
                .SelectMany(entry =>
                {
                    lock (entry)
                        return entry.ToArray();
                })
                .Count(entry => entry.IsInTemporaryFight);
        }

        private sealed class AmbientPopulationFight
        {
            public AmbientPopulationFight(int id, int mapId, int subAreaId, PopulationCharacter first,
                PopulationCharacter second, DateTime createdAtUtc)
            {
                Id = id;
                MapId = mapId;
                SubAreaId = subAreaId;
                First = first;
                Second = second;
                CreatedAtUtc = createdAtUtc;
            }

            public int Id { get; }
            public int MapId { get; }
            public int SubAreaId { get; }
            public PopulationCharacter First { get; }
            public PopulationCharacter Second { get; }
            public DateTime CreatedAtUtc { get; }
            public TimedTimerEntry CompletionTimer { get; set; }
        }

        private sealed class AmbientPopulationFightPair
        {
            public AmbientPopulationFightPair(PopulationCharacter first, PopulationCharacter second)
            {
                First = first;
                Second = second;
            }

            public PopulationCharacter First { get; }
            public PopulationCharacter Second { get; }
        }

        public sealed class PopulationAmbientSmokeResult
        {
            public int RequiredAmbientFights { get; set; }
            public int Attempts { get; set; }
            public int SpawnedActors { get; set; }
            public int MapsPopulated { get; set; }
            public int SubAreasPopulated { get; set; }
            public int AmbientFightsCreated { get; set; }
            public int AmbientFightsEnded { get; set; }
            public int StuckTemporaryFightActors { get; set; }
            public int OrphanFights { get; set; }
            public bool NoReward { get; set; }
        }

        public sealed class PopulationRuntimeSmokeResult
        {
            public int WaitedSeconds { get; set; }
            public PopulationRuntimeStats Before { get; set; }
            public PopulationRuntimeStats After { get; set; }
            public bool BootstrapObserved { get; set; }
            public bool ProgressiveSpawnObserved { get; set; }
            public bool MigrationObserved { get; set; }
            public bool ReplacementObserved { get; set; }
            public bool NoCapacityOverflow { get; set; }
        }

        #endregion

        #region Legacy Map Events (only used when global bootstrap is disabled)

        /// <summary>
        /// Kept for fallback mode when global bootstrap is disabled.
        /// En mode SubArea, on spawn toute la SubArea si elle n'a pas encore été initialisée.
        /// </summary>
        public void OnCharacterEnteredMap(Character character, Map map)
        {
            if (!Enabled || !m_initialized)
                return;
            if (map == null || IsMapExcluded(map))
                return;

            if (UseGhostLod)
            {
                if (IsRealPlayer(character))
                {
                    var nowUtc = DateTime.UtcNow;
                    TouchDynamicPopulationSubArea(map.SubArea, nowUtc);
                    MaterializeGhostsForMap(map);
                }

                return;
            }

            if (SpawnEverywhereOnServerStart)
                return;

            if (IsRealPlayer(character))
            {
                var nowUtc = DateTime.UtcNow;
                TouchDynamicPopulationSubArea(map.SubArea, nowUtc);
                ActivateDynamicPopulationMap(map);
                ActivateDynamicPopulationSubArea(map.SubArea, map, nowUtc);
                return;
            }

            if (map.SubArea == null || IsSubAreaExcluded(map.SubArea))
                return;

            var subArea = map.SubArea;

            // Si la SubArea a déjà de la population, rien à faire
            if (m_populationBySubArea.ContainsKey(subArea.Id) || m_plannedSubAreas.ContainsKey(subArea.Id))
                return;

            var eligibleMaps = subArea.Maps
                .Where(m => !IsMapExcluded(m))
                .ToList();

            if (eligibleMaps.Count == 0)
                return;

            var (min, max) = ComputeSubAreaBudget(subArea, eligibleMaps.Count);
            int budget = s_random.Next(min, max + 1);
            if (budget > 0)
                QueuePopulationInSubArea(subArea, eligibleMaps, budget);
        }

        /// <summary>
        /// Kept for fallback mode when population should disappear with players.
        /// </summary>
        public void OnCharacterLeftMap(Character character, Map map)
        {
            if (!Enabled || !m_initialized)
                return;
            if (map?.SubArea == null)
                return;

            // Legacy world-bootstrap mode can despawn immediately when players leave.
            if (SpawnEverywhereOnServerStart && !KeepPopulationAliveWithoutPlayers)
            {
                if (!HasRealPlayer(map.SubArea))
                    DespawnSubArea(map.SubArea);
                return;
            }

            // Player-centric mode relies on MaintainDynamicPopulation + grace window.
        }

        private void ActivateDynamicPopulationMap(Map map)
        {
            if (map == null || map.SubArea == null || IsMapExcluded(map))
                return;

            var target = GetWorldPopulationTargetForMap(map);
            var queued = 0;

            lock (m_dynamicSpawnSync)
            {
                int pendingOnMap;
                m_pendingPopulationByMap.TryGetValue(map.Id, out pendingOnMap);
                pendingOnMap += m_mapArrivalCapacity.GetReservedCount(map.Id);

                queued = PopulationMapBudget.CalculateMissingActors(
                    target,
                    GetTrackedPopulationCount(map.Id),
                    pendingOnMap,
                    GetTotalPopulationCount(),
                    m_pendingDynamicPopulation,
                    MaxDynamicPopulationGlobal);
                if (queued <= 0)
                    return;

                for (var i = 0; i < queued; i++)
                    m_progressiveSpawnQueue.Enqueue(new PopulationSpawnRequest(map.SubArea, map, true));

                m_pendingPopulationByMap.AddOrUpdate(map.Id, queued, (_, count) => count + queued);
                m_pendingPopulationBySubArea.AddOrUpdate(map.SubArea.Id, queued, (_, count) => count + queued);
                m_pendingDynamicPopulation += queued;
            }

            logger.Info(
                "Population map filled - map={0}, actors={1}, target={2}, globalCap={3}",
                map.Id,
                queued,
                target,
                MaxDynamicPopulationGlobal);
        }

        private void ActivateDynamicPopulationSubArea(SubArea subArea, Map activatingMap, DateTime nowUtc)
        {
            if (subArea == null || IsSubAreaExcluded(subArea))
                return;

            m_populationActivityWindow.Touch(subArea.Id, nowUtc);

            var eligibleMaps = subArea.Maps
                .Where(map => !IsMapExcluded(map))
                .OrderBy(_ => s_random.Next())
                .ToList();
            if (eligibleMaps.Count == 0)
                return;

            var target = m_dynamicPopulationTargetBySubArea.GetOrAdd(subArea.Id, _ =>
            {
                var budgetRange = ComputeSubAreaBudget(subArea, eligibleMaps.Count);
                var rolledTarget = s_random.Next(budgetRange.min, budgetRange.max + 1);
                return Math.Min(rolledTarget, MaxDynamicPopulationPerSubArea);
            });
            var excludedMapIds = new HashSet<int>(
                eligibleMaps.Where(HasRealPlayer).Select(map => map.Id));
            if (activatingMap != null)
                excludedMapIds.Add(activatingMap.Id);
            var queued = 0;

            lock (m_dynamicSpawnSync)
            {
                var currentInSubArea = GetTrackedPopulationCount(subArea.Id, m_populationBySubArea);
                int pendingInSubArea;
                m_pendingPopulationBySubArea.TryGetValue(subArea.Id, out pendingInSubArea);
                var reservedMigrations = m_subAreaArrivalCapacity.GetReservedCount(subArea.Id);
                var pendingArrivals = pendingInSubArea + reservedMigrations;
                var missingFromStableTarget = Math.Max(
                    0,
                    target - currentInSubArea - pendingArrivals);
                var availableBudget = PopulationSubAreaBudget.CalculateAvailableActors(
                    missingFromStableTarget,
                    currentInSubArea,
                    pendingArrivals,
                    MaxDynamicPopulationPerSubArea,
                    GetTotalPopulationCount(),
                    m_pendingDynamicPopulation,
                    MaxDynamicPopulationGlobal);

                var allocation = PopulationSubAreaDistribution.Allocate(
                    eligibleMaps.Select(map => map.Id).ToArray(),
                    excludedMapIds,
                    availableBudget,
                    MaxPerSingleMap);
                var mapsById = eligibleMaps.ToDictionary(map => map.Id);
                var requests = allocation
                    .SelectMany(entry => Enumerable.Range(0, entry.Value)
                        .Select(_ => new PopulationSpawnRequest(subArea, mapsById[entry.Key], true)))
                    .OrderBy(_ => s_random.Next())
                    .ToArray();

                if (requests.Length == 0)
                    return;

                foreach (var request in requests)
                    m_progressiveSpawnQueue.Enqueue(request);

                queued = requests.Length;
                m_pendingPopulationBySubArea.AddOrUpdate(subArea.Id, queued, (_, count) => count + queued);
                m_pendingDynamicPopulation += queued;
            }

            logger.Info(
                "Population subarea filled - subArea={0}, actors={1}, maps={2}, activatingMap={3}",
                subArea.Id,
                queued,
                eligibleMaps.Count,
                activatingMap?.Id ?? 0);
        }

        private void TouchDynamicPopulationSubArea(SubArea subArea, DateTime nowUtc)
        {
            if (subArea != null)
                m_populationActivityWindow.Touch(subArea.Id, nowUtc);
        }

        private int GetTrackedPopulationCount(int mapId)
        {
            return GetTrackedPopulationCount(mapId, m_populationByMap);
        }

        private static int GetTrackedPopulationCount(
            int id,
            ConcurrentDictionary<int, List<PopulationCharacter>> populationById)
        {
            List<PopulationCharacter> population;
            if (!populationById.TryGetValue(id, out population))
                return 0;

            lock (population)
                return population.Count;
        }

        private void MaintainDynamicPopulation(DateTime nowUtc)
        {
            if (UseGhostLod)
            {
                MaintainGhostLodPopulation(nowUtc);
                return;
            }

            if (SpawnEverywhereOnServerStart)
            {
                MaintainWorldPopulation(nowUtc);
                return;
            }

            if (KeepPopulationAliveWithoutPlayers || nowUtc < m_nextDynamicPopulationMaintenanceUtc)
                return;

            m_nextDynamicPopulationMaintenanceUtc = nowUtc.AddSeconds(10);

            foreach (var subAreaId in m_populationActivityWindow.GetTrackedSubAreaIds())
            {
                var subArea = World.Instance.GetSubArea(subAreaId);
                if (subArea == null)
                {
                    ForgetDynamicSubArea(subAreaId);
                    continue;
                }

                if (KeepPopulationAliveWithoutPlayers || HasRealPlayer(subArea))
                {
                    ActivateDynamicPopulationSubArea(subArea, null, nowUtc);
                    continue;
                }

                if (!m_populationActivityWindow.IsExpired(
                    subAreaId,
                    nowUtc,
                    InactiveSubAreaDespawnDelaySeconds))
                    continue;

                foreach (var map in subArea.Maps.Where(map => GetTrackedPopulationCount(map.Id) > 0))
                {
                    var capturedMap = map;
                    capturedMap.Area.ExecuteInContext(() => DespawnInactiveDynamicMap(capturedMap));
                }

                if (GetTrackedPopulationCount(subAreaId, m_populationBySubArea) == 0 &&
                    GetPendingPopulationCount(subAreaId) == 0)
                    ForgetDynamicSubArea(subAreaId);
            }
        }

        private void MaintainGhostLodPopulation(DateTime nowUtc)
        {
            if (nowUtc < m_nextDynamicPopulationMaintenanceUtc)
                return;

            m_nextDynamicPopulationMaintenanceUtc = nowUtc.AddSeconds(10);

            foreach (var subAreaId in m_populationActivityWindow.GetTrackedSubAreaIds())
            {
                var subArea = World.Instance.GetSubArea(subAreaId);
                if (subArea == null)
                {
                    ForgetDynamicSubArea(subAreaId);
                    continue;
                }

                if (HasRealPlayer(subArea))
                {
                    foreach (var map in subArea.Maps.Where(map => HasRealPlayer(map) && !IsMapExcluded(map)))
                        MaterializeGhostsForMap(map);
                    continue;
                }

                if (m_populationActivityWindow.IsExpired(
                    subAreaId,
                    nowUtc,
                    InactiveSubAreaDespawnDelaySeconds))
                {
                    foreach (var map in subArea.Maps.Where(map => GetTrackedPopulationCount(map.Id) > 0))
                    {
                        var capturedMap = map;
                        capturedMap.Area.ExecuteInContext(() => DematerializeInactiveMap(capturedMap));
                    }
                }

                if (GetTrackedPopulationCount(subAreaId, m_populationBySubArea) == 0)
                    ForgetDynamicSubArea(subAreaId);
            }
        }

        private void MaintainWorldPopulation(DateTime nowUtc)
        {
            if (nowUtc < m_nextDynamicPopulationMaintenanceUtc)
                return;

            m_nextDynamicPopulationMaintenanceUtc = nowUtc.AddSeconds(10);
            var queued = 0;

            var refillBudget = Math.Max(1, ProgressiveSpawnBatchSize);
            int mapId;
            while (queued < refillBudget && m_worldPopulationRefillQueue.TryDequeue(out mapId))
            {
                m_worldPopulationRefillQueuedMaps.TryRemove(mapId, out _);

                Map map;
                if (!m_worldPopulationMaps.TryGetValue(mapId, out map))
                    continue;

                queued += QueueWorldPopulationRefill(map);
            }

            if (queued > 0)
            {
                logger.Info(
                    "Population world refill queued - maps={0}, queued={1}, current={2}, pending={3}",
                    m_worldPopulationMaps.Count,
                    queued,
                    GetTotalPopulationCount(),
                    m_pendingDynamicPopulation);
            }
        }

        private int QueueWorldPopulationRefill(Map map)
        {
            if (!IsEligibleWorldPopulationMap(map))
                return 0;

            lock (m_dynamicSpawnSync)
            {
                int pendingOnMap;
                m_pendingPopulationByMap.TryGetValue(map.Id, out pendingOnMap);

                var currentOnMap = GetTrackedPopulationCount(map.Id);
                var reservedArrivals = m_mapArrivalCapacity.GetReservedCount(map.Id);
                var missing = PopulationWorldRefillPolicy.CalculateMissingActors(
                    GetWorldPopulationTargetForMap(map),
                    currentOnMap,
                    pendingOnMap,
                    reservedArrivals,
                    maxPerPass: 1);
                if (missing <= 0)
                    return 0;

                // A refill is intentionally limited to one actor per maintenance pass.
                var request = new PopulationSpawnRequest(map.SubArea, map, true);
                m_progressiveSpawnQueue.Enqueue(request);
                m_pendingPopulationByMap.AddOrUpdate(map.Id, 1, (_, count) => count + 1);
                m_pendingPopulationBySubArea.AddOrUpdate(map.SubArea.Id, 1, (_, count) => count + 1);
                m_pendingDynamicPopulation++;
                Interlocked.Increment(ref m_populationRefillsQueued);
                return 1;
            }
        }

        private void RequestWorldPopulationRefill(Map map)
        {
            if (!SpawnEverywhereOnServerStart || !IsEligibleWorldPopulationMap(map))
                return;

            if (!m_worldPopulationMaps.ContainsKey(map.Id))
                return;

            if (m_worldPopulationRefillQueuedMaps.TryAdd(map.Id, 0))
            {
                m_worldPopulationRefillQueue.Enqueue(map.Id);
                logger.Debug(
                    "Population refill delayed - map={0}, current={1}, pending={2}",
                    map.Id,
                    GetTrackedPopulationCount(map.Id),
                    GetPendingPopulationCount(map.SubArea.Id));
            }
        }

        private bool DespawnInactiveDynamicMap(Map map)
        {
            List<PopulationCharacter> population;
            if (!m_populationByMap.TryGetValue(map.Id, out population))
                return true;

            PopulationCharacter[] removable;
            lock (population)
            {
                var batchSize = PopulationDespawnBudget.CalculateBatchSize(population.Count);
                removable = population
                    .Where(actor => !actor.IsInTemporaryFight && !actor.IsChallengePending && !actor.IsMapChangePending)
                    .Take(batchSize)
                    .ToArray();
            }

            foreach (var actor in removable)
                DespawnCharacter(actor);

            return GetTrackedPopulationCount(map.Id) == 0;
        }

        private int GetPendingPopulationCount(int subAreaId)
        {
            int pending;
            return m_pendingPopulationBySubArea.TryGetValue(subAreaId, out pending) ? pending : 0;
        }

        private int GetPendingPopulationCountByMap(int mapId)
        {
            int pending;
            return m_pendingPopulationByMap.TryGetValue(mapId, out pending) ? pending : 0;
        }

        private void ForgetDynamicSubArea(int subAreaId)
        {
            m_populationActivityWindow.Forget(subAreaId);
            byte ignored;
            m_plannedSubAreas.TryRemove(subAreaId, out ignored);
            int ignoredTarget;
            m_dynamicPopulationTargetBySubArea.TryRemove(subAreaId, out ignoredTarget);

            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return;

            DateTime ignoredFightDate;
            foreach (var map in subArea.Maps)
                m_nextPopulationPvmFightByMap.TryRemove(map.Id, out ignoredFightDate);
        }

        private static bool HasRealPlayer(Map map)
        {
            return map != null && map.GetActors<Character>().Any(IsRealPlayer);
        }

        private static bool IsRealPlayer(Character character)
        {
            return character != null && !(character is BotCharacter) && character.Client != null;
        }

        private static bool HasRealPlayer(SubArea subArea)
        {
            return subArea != null && subArea.Maps.Any(HasRealPlayer);
        }

        private bool IsMapPopulationActive(int mapId, DateTime nowUtc)
        {
            var map = World.Instance.GetMap(mapId);
            if (map?.SubArea == null)
                return false;

            if (HasRealPlayer(map.SubArea))
                return true;

            return !m_populationActivityWindow.IsExpired(
                map.SubArea.Id,
                nowUtc,
                InactiveSubAreaDespawnDelaySeconds);
        }

        private bool CanReserveGlobalPopulationSlot(int count = 1)
        {
            lock (m_dynamicSpawnSync)
            {
                var globalRoom = Math.Max(
                    0,
                    MaxDynamicPopulationGlobal - GetTotalPopulationCount() - m_pendingDynamicPopulation);
                return globalRoom >= count;
            }
        }

        #endregion

        #region Spawn / Despawn

        private int QueuePopulationInSubArea(SubArea subArea, List<Map> eligibleMaps, int budget)
        {
            if (subArea == null || eligibleMaps == null || eligibleMaps.Count == 0 || budget <= 0)
                return 0;
            if (!m_plannedSubAreas.TryAdd(subArea.Id, 0))
                return 0;

            var allocation = new int[eligibleMaps.Count];
            var remaining = budget;
            var maxIterations = budget * 4;

            for (var iteration = 0; iteration < maxIterations && remaining > 0; iteration++)
            {
                var candidates = new List<int>();
                for (var index = 0; index < eligibleMaps.Count; index++)
                {
                    if (allocation[index] < MaxPerSingleMap)
                        candidates.Add(index);
                }

                if (candidates.Count == 0)
                    break;

                var selected = candidates[s_random.Next(candidates.Count)];
                allocation[selected]++;
                remaining--;
            }

            var queued = 0;
            for (var mapIndex = 0; mapIndex < eligibleMaps.Count; mapIndex++)
            {
                for (var actorIndex = 0; actorIndex < allocation[mapIndex]; actorIndex++)
                {
                    if (!CanReserveGlobalPopulationSlot())
                        break;

                    m_progressiveSpawnQueue.Enqueue(new PopulationSpawnRequest(subArea, eligibleMaps[mapIndex], true));
                    m_pendingPopulationByMap.AddOrUpdate(eligibleMaps[mapIndex].Id, 1, (_, count) => count + 1);
                    m_pendingPopulationBySubArea.AddOrUpdate(subArea.Id, 1, (_, count) => count + 1);
                    m_pendingDynamicPopulation++;
                    queued++;
                }
            }

            logger.Info("Population queued - subArea={0}, actors={1}", subArea.Id, queued);
            return queued;
        }

        private sealed class PopulationSpawnRequest
        {
            private int m_pendingReleased;

            public PopulationSpawnRequest(SubArea subArea, Map map, bool isDynamic = false)
            {
                SubArea = subArea;
                Map = map;
                IsDynamic = isDynamic;
            }

            public SubArea SubArea { get; }
            public Map Map { get; }
            public bool IsDynamic { get; }

            public bool TryMarkPendingReleased()
            {
                return Interlocked.Exchange(ref m_pendingReleased, 1) == 0;
            }
        }

        /// <summary>
        /// Distribue <paramref name="budget"/> PNJ sur les maps éligibles de la SubArea.
        /// Retourne le nombre réel de PNJ créés.
        /// </summary>
        private int SpawnPopulationInSubArea(SubArea subArea, List<Map> eligibleMaps, int budget)
        {
            // Tableau d'allocation : alloc[i] = nb de PNJ à spawner sur eligibleMaps[i]
            var alloc = new int[eligibleMaps.Count];
            int remaining = budget;

            // Garde-fou : on ne tente pas plus de budget*4 itérations
            int maxIter = budget * 4;
            for (int iter = 0; iter < maxIter && remaining > 0; iter++)
            {
                // Maps qui n'ont pas encore atteint le plafond individuel
                var candidates = new List<int>();
                for (int i = 0; i < eligibleMaps.Count; i++)
                {
                    if (alloc[i] < MaxPerSingleMap)
                        candidates.Add(i);
                }

                if (candidates.Count == 0)
                    break; // toutes les maps sont au plafond

                int pick = candidates[s_random.Next(candidates.Count)];
                alloc[pick]++;
                remaining--;
            }

            var subAreaList = m_populationBySubArea.GetOrAdd(subArea.Id, _ => new List<PopulationCharacter>());
            int totalSpawned = 0;

            for (int i = 0; i < eligibleMaps.Count; i++)
            {
                if (alloc[i] == 0)
                    continue;

                var spawned = SpawnOnMap(eligibleMaps[i], alloc[i]);
                if (spawned.Count > 0)
                {
                    lock (subAreaList)
                        subAreaList.AddRange(spawned);
                    totalSpawned += spawned.Count;
                }
            }

            logger.Debug("SpawnPopulationInSubArea — subArea={0}, budget={1}, spawned={2}, maps={3}",
                subArea.Id, budget, totalSpawned, eligibleMaps.Count);

            return totalSpawned;
        }

        /// <summary>
        /// Crée <paramref name="count"/> PNJ sur <paramref name="map"/> et les enregistre.
        /// Retourne la liste des PNJ effectivement créés.
        /// </summary>
        private List<PopulationCharacter> SpawnOnMap(Map map, int count)
        {
            var result = new List<PopulationCharacter>(count);
            var mapList = m_populationByMap.GetOrAdd(map.Id, _ => new List<PopulationCharacter>());

            bool isFirstOnMap = mapList.Count == 0;

            for (int i = 0; i < count; i++)
            {
                var popChar = CreateRandomPopulationCharacter(map);
                if (popChar == null)
                    continue;

                popChar.ProfileType = RollProfileForMap(map);
                AssignActivityForProfile(popChar);
                map.Enter(popChar);

                lock (mapList)
                    mapList.Add(popChar);

                result.Add(popChar);
            }

            if (result.Count > 0 && isFirstOnMap)
                map.Area.EnterPopulationMode();

            return result;
        }

        private void DespawnSubArea(SubArea subArea)
        {
            byte ignored;
            m_plannedSubAreas.TryRemove(subArea.Id, out ignored);

            if (!m_populationBySubArea.TryRemove(subArea.Id, out var subAreaPop))
                return;

            foreach (var popChar in subAreaPop.ToList())
                DespawnCharacter(popChar);

            logger.Debug("Despawned population AI on subArea {0}", subArea.Id);
        }

        private void DespawnPopulation(Map map)
        {
            if (!m_populationByMap.TryRemove(map.Id, out var mapPop))
                return;

            foreach (var popChar in mapPop.ToList())
            {
                // Retirer du tracking SubArea aussi
                if (map.SubArea != null &&
                    m_populationBySubArea.TryGetValue(map.SubArea.Id, out var subAreaPop))
                {
                    lock (subAreaPop)
                        subAreaPop.Remove(popChar);
                }

                popChar.CurrentActivity = null;
                if (map.IsActor(popChar))
                    map.Leave(popChar);
            }

            map.Area.LeavePopulationMode();
            RequestWorldPopulationRefill(map);
            logger.Debug("Despawned population AI on map {0}", map.Id);
        }

        /// <summary>
        /// Évince un PNJ du monde proprement : le retire de ses deux listes de tracking
        /// et le fait quitter sa map. Utilisé lors de l'overflow de budget SubArea.
        /// </summary>
        private void EvictFromSubArea(PopulationCharacter popChar)
        {
            var map = popChar.Map;
            if (map == null)
                return;

            // Retirer du tracking map
            if (m_populationByMap.TryGetValue(map.Id, out var mapList))
            {
                lock (mapList)
                    mapList.Remove(popChar);

                if (mapList.Count == 0)
                {
                    m_populationByMap.TryRemove(map.Id, out _);
                    map.Area.LeavePopulationMode();
                }
            }

            // Retirer du tracking SubArea
            if (map.SubArea != null &&
                m_populationBySubArea.TryGetValue(map.SubArea.Id, out var subAreaList))
            {
                lock (subAreaList)
                    subAreaList.Remove(popChar);
            }

            // Faire quitter la map proprement
            popChar.CancelPendingVisualActions();
            popChar.CurrentActivity = null;
            if (map.IsActor(popChar))
            {
                map.Area.ExecuteInContext(() =>
                {
                    if (map.IsActor(popChar))
                        map.Leave(popChar);
                });
            }

            RequestWorldPopulationRefill(map);

            logger.Trace("Evicted population AI {0} from subArea {1} (map {2})",
                popChar.Id, map.SubArea?.Id, map.Id);
        }

        private void DespawnCharacter(PopulationCharacter popChar)
        {
            if (UseGhostLod)
            {
                DematerializeToGhost(popChar);
                return;
            }

            var map = popChar.Map;
            if (map == null)
                return;

            if (m_populationByMap.TryGetValue(map.Id, out var mapList))
            {
                lock (mapList)
                    mapList.Remove(popChar);

                if (mapList.Count == 0)
                {
                    m_populationByMap.TryRemove(map.Id, out _);
                    map.Area.LeavePopulationMode();
                }
            }

            if (map.SubArea != null &&
                m_populationBySubArea.TryGetValue(map.SubArea.Id, out var subAreaList))
            {
                lock (subAreaList)
                {
                    subAreaList.Remove(popChar);
                    if (subAreaList.Count == 0)
                        m_populationBySubArea.TryRemove(map.SubArea.Id, out _);
                }
            }

            popChar.CancelPendingVisualActions();
            popChar.CurrentActivity = null;
            if (map.IsActor(popChar))
                map.Leave(popChar);

            RequestWorldPopulationRefill(map);
        }

        #endregion

        #region Map Change

        public void ScheduleMapChange(PopulationCharacter popChar)
        {
            var map = popChar.Map;
            if (map == null || popChar.IsMapChangePending ||
                popChar.IsChallengePending || popChar.IsInTemporaryFight)
                return;

            popChar.IsMapChangePending = true;
            popChar.NextMoveDate = DateTime.MaxValue;

            if (!TryBeginMapChange(popChar, map))
            {
                popChar.IsMapChangePending = false;
                ScheduleNextMove(popChar);
            }
        }

        private bool TryBeginMapChange(PopulationCharacter popChar, Map currentMap)
        {
            if (popChar == null)
                return false;

            var directions = new[] { MapNeighbour.Top, MapNeighbour.Bottom, MapNeighbour.Left, MapNeighbour.Right };

            // Mélange des directions pour exploration aléatoire
            for (int i = directions.Length - 1; i > 0; i--)
            {
                int j = s_random.Next(i + 1);
                var tmp = directions[i];
                directions[i] = directions[j];
                directions[j] = tmp;
            }

            foreach (var direction in directions)
            {
                var neighbour = currentMap.GetNeighbouringMap(direction);
                if (neighbour == null || !IsEligibleWorldPopulationMap(neighbour))
                    continue;
                if (PopulationTravelPolicy.IsReturnBlocked(
                    popChar.PreviousMapId,
                    popChar.PreviousMapBlockedUntilUtc,
                    neighbour.Id,
                    DateTime.UtcNow))
                {
                    Interlocked.Increment(ref m_populationMigrationsRejected);
                    logger.Trace(
                        "Population migration rejected - actor={0}, source={1}, destination={2}, reason=previous-map-cooldown",
                        popChar.Id,
                        currentMap.Id,
                        neighbour.Id);
                    continue;
                }
                if (!UseGhostLod &&
                    !SpawnEverywhereOnServerStart &&
                    (neighbour.SubArea == null ||
                     m_populationActivityWindow.IsExpired(
                         neighbour.SubArea.Id,
                         DateTime.UtcNow,
                         InactiveSubAreaDespawnDelaySeconds)))
                        continue;

                var path = BuildPathToBorder(currentMap, popChar, direction);
                if (path == null || path.IsEmpty())
                    continue;

                short destCellId = currentMap.GetCellAfterChangeMap(path.EndPathPosition.Cell.Id, direction);
                if (destCellId < 0 || destCellId >= 560)
                    continue;

                var destCell = neighbour.Cells[destCellId];
                if (destCell == null || !destCell.Walkable || destCell.NonWalkableDuringRP)
                    continue;

                var destDirection = DirectionForNeighbour(direction);

                var crossSubAreaMove = IsDynamicCrossSubAreaMove(currentMap, neighbour);
                var subAreaArrivalReserved = !crossSubAreaMove ||
                    TryReserveDynamicSubAreaArrival(neighbour.SubArea);
                if (!subAreaArrivalReserved)
                    continue;

                var destinationObserved = HasRealPlayer(neighbour);
                var arrivalCap = SpawnEverywhereOnServerStart && !UseGhostLod
                    ? GetWorldPopulationTargetForMap(neighbour)
                    : MaxPerSingleMap;
                var arrivalReserved = UseGhostLod && !destinationObserved ||
                    m_mapArrivalCapacity.TryReserve(
                        neighbour.Id,
                        GetTrackedPopulationCount(neighbour.Id) + GetPendingPopulationCountByMap(neighbour.Id),
                        arrivalCap);
                if (!arrivalReserved)
                {
                    Interlocked.Increment(ref m_populationMigrationsRejected);
                    logger.Trace(
                        "Population migration rejected - actor={0}, source={1}, destination={2}, reason=destination-capacity",
                        popChar.Id,
                        currentMap.Id,
                        neighbour.Id);
                    if (crossSubAreaMove)
                        m_subAreaArrivalCapacity.Release(neighbour.SubArea.Id);
                    continue;
                }

                m_populationMapChangeReservations[popChar.Id] = new PopulationMapChangeReservation(
                    neighbour.Id,
                    crossSubAreaMove ? neighbour.SubArea.Id : 0);

                var transitionStarted = popChar.BeginMapTransition(path, neighbour, destCellId, destDirection);
                if (!transitionStarted)
                {
                    ReleaseMapChangeReservation(popChar);
                }

                if (transitionStarted)
                {
                    Interlocked.Increment(ref m_populationMigrationsStarted);
                    logger.Trace(
                        "Population migration started - actor={0}, source={1}, destination={2}",
                        popChar.Id,
                        currentMap.Id,
                        neighbour.Id);
                }

                return transitionStarted;
            }

            return false;
        }

        public void CompleteMapChange(PopulationCharacter popChar, Map currentMap, Map neighbour,
            short destCellId, DirectionsEnum destDirection)
        {
            var crossSubAreaMove = IsDynamicCrossSubAreaMove(currentMap, neighbour);
            if (popChar == null || currentMap == null || neighbour == null)
            {
                if (popChar != null)
                    ReleaseMapChangeReservation(popChar);
                else if (neighbour != null)
                    m_mapArrivalCapacity.Release(neighbour.Id);
                if (popChar == null && crossSubAreaMove)
                    m_subAreaArrivalCapacity.Release(neighbour.SubArea.Id);
                return;
            }

            if (popChar.Map != currentMap || !currentMap.IsActor(popChar))
            {
                popChar.IsMapChangePending = false;
                ReleaseMapChangeReservation(popChar);
                return;
            }

            var destSubArea = neighbour.SubArea;
            var srcSubArea = currentMap.SubArea;

            if (UseGhostLod && !HasRealPlayer(neighbour))
            {
                popChar.IsMapChangePending = false;
                popChar.BlockPreviousMap(
                    currentMap.Id,
                    DateTime.UtcNow.AddSeconds(Math.Max(1, MapReturnCooldownSeconds)));
                popChar.SetPositionForMapTransfer(new ObjectPosition(neighbour, destCellId, destDirection));
                var actorId = popChar.Id;
                DematerializeToGhost(popChar, neighbour, destCellId);
                ReleaseMapChangeReservation(popChar);
                Interlocked.Increment(ref m_populationMigrationsCompleted);
                logger.Trace(
                    "Population migration dematerialized - actor={0}, source={1}, destination={2}",
                    actorId,
                    currentMap.Id,
                    neighbour.Id);
                return;
            }

            // --- Contrôle du budget SubArea destination ---
            if (!SpawnEverywhereOnServerStart &&
                destSubArea != null && srcSubArea != null && destSubArea.Id != srcSubArea.Id)
            {
                var eligibleMapCount = GetEligibleMapCount(destSubArea);
                var (_, maxBudget) = ComputeSubAreaBudget(destSubArea, eligibleMapCount);
                maxBudget = Math.Min(maxBudget, MaxDynamicPopulationPerSubArea);

                var destSubAreaPop = GetSubAreaPopulationList(destSubArea);
                if (destSubAreaPop.Count >= maxBudget)
                {
                    // SubArea destination pleine → tenter une éviction
                    PopulationCharacter evictCandidate;
                    lock (destSubAreaPop)
                    {
                        evictCandidate = destSubAreaPop
                            .Where(p => !p.IsMapChangePending && !p.IsInTemporaryFight && !p.IsChallengePending)
                            .OrderBy(_ => s_random.Next())
                            .FirstOrDefault();
                    }

                    if (evictCandidate != null)
                    {
                        EvictFromSubArea(evictCandidate);
                        logger.Trace("SubArea {0} full (max={1}), evicted AI {2} for incoming AI {3}",
                            destSubArea.Id, maxBudget, evictCandidate.Id, popChar.Id);
                    }
                    else
                    {
                        // Personne à évincer (tous occupés) → annuler la migration
                        popChar.IsMapChangePending = false;
                        ScheduleNextMove(popChar);
                        ReleaseMapChangeReservation(popChar);
                        return;
                    }
                }
            }

            // --- Retirer de l'ancienne map et SubArea ---
            if (m_populationByMap.TryGetValue(currentMap.Id, out var oldMapPop))
            {
                lock (oldMapPop)
                    oldMapPop.Remove(popChar);

                if (oldMapPop.Count == 0)
                    currentMap.Area.LeavePopulationMode();
            }

            if (srcSubArea != null && m_populationBySubArea.TryGetValue(srcSubArea.Id, out var oldSubAreaPop))
            {
                lock (oldSubAreaPop)
                    oldSubAreaPop.Remove(popChar);
            }

            RequestWorldPopulationRefill(currentMap);
            popChar.BlockPreviousMap(
                currentMap.Id,
                DateTime.UtcNow.AddSeconds(Math.Max(1, MapReturnCooldownSeconds)));
            currentMap.Leave(popChar);

            // --- Enregistrer sur la nouvelle map et SubArea ---
            if (!UseGhostLod && !neighbour.Area.IsRunning)
                neighbour.Area.Start();

            neighbour.Area.ExecuteInContext(() =>
            {
                try
                {
                    popChar.SetPositionForMapTransfer(new ObjectPosition(neighbour, destCellId, destDirection));
                    neighbour.Enter(popChar);

                    var newMapPop = m_populationByMap.GetOrAdd(neighbour.Id, _ => new List<PopulationCharacter>());
                    bool isFirstOnNewMap;
                    lock (newMapPop)
                    {
                        isFirstOnNewMap = newMapPop.Count == 0;
                        newMapPop.Add(popChar);
                    }
                    if (newMapPop.Count > MaxPerSingleMap)
                        Interlocked.Increment(ref m_populationCapacityViolations);
                    if (isFirstOnNewMap && !UseGhostLod)
                        neighbour.Area.EnterPopulationMode();

                    if (destSubArea != null)
                    {
                        var newSubAreaPop = m_populationBySubArea.GetOrAdd(destSubArea.Id, _ => new List<PopulationCharacter>());
                        lock (newSubAreaPop)
                            newSubAreaPop.Add(popChar);
                    }

                    popChar.IsMapChangePending = false;
                    AssignActivityForProfile(popChar);
                    ScheduleNextMove(popChar);
                    Interlocked.Increment(ref m_populationMigrationsCompleted);
                    logger.Trace(
                        "Population migration completed - actor={0}, source={1}, destination={2}",
                        popChar.Id,
                        currentMap.Id,
                        neighbour.Id);
                }
                finally
                {
                    ReleaseMapChangeReservation(popChar);
                }
            });
        }

        public void ReleaseMapChangeReservation(PopulationCharacter popChar)
        {
            if (popChar == null)
                return;

            PopulationMapChangeReservation reservation;
            if (!m_populationMapChangeReservations.TryRemove(popChar.Id, out reservation))
                return;

            m_mapArrivalCapacity.Release(reservation.MapId);
            if (reservation.SubAreaId > 0)
                m_subAreaArrivalCapacity.Release(reservation.SubAreaId);
        }

        private bool TryReserveDynamicSubAreaArrival(SubArea subArea)
        {
            if (subArea == null)
                return false;

            lock (m_dynamicSpawnSync)
            {
                int target;
                if (!m_dynamicPopulationTargetBySubArea.TryGetValue(subArea.Id, out target))
                    return false;

                int pendingSpawns;
                m_pendingPopulationBySubArea.TryGetValue(subArea.Id, out pendingSpawns);
                return m_subAreaArrivalCapacity.TryReserve(
                    subArea.Id,
                    GetTrackedPopulationCount(subArea.Id, m_populationBySubArea),
                    pendingSpawns,
                    target);
            }
        }

        private bool IsDynamicCrossSubAreaMove(Map currentMap, Map neighbour)
        {
            return !SpawnEverywhereOnServerStart &&
                   currentMap?.SubArea != null &&
                   neighbour?.SubArea != null &&
                   currentMap.SubArea.Id != neighbour.SubArea.Id;
        }

        private static Path BuildPathToBorder(Map currentMap, PopulationCharacter popChar, MapNeighbour direction)
        {
            if (currentMap == null || popChar == null)
                return null;

            var borderCells = MapPoint.GetBorderCells(direction)
                .Select(x => currentMap.GetCell(x.CellId))
                .Where(x => x != null && x.Walkable && !x.NonWalkableDuringRP)
                .OrderBy(x => popChar.Position.Point.EuclideanDistanceTo(new MapPoint(x)))
                .ToArray();

            if (borderCells.Length == 0)
                return null;

            var pathfinder = new Pathfinder(currentMap.CellsInfoProvider);

            foreach (var borderCell in borderCells)
            {
                var path = pathfinder.FindPath(popChar.Cell.Id, borderCell.Id, false);
                if (path != null && !path.IsEmpty())
                    return path;
            }

            return null;
        }

        private static DirectionsEnum DirectionForNeighbour(MapNeighbour direction)
        {
            switch (direction)
            {
                case MapNeighbour.Top: return DirectionsEnum.DIRECTION_NORTH;
                case MapNeighbour.Bottom: return DirectionsEnum.DIRECTION_SOUTH;
                case MapNeighbour.Left: return DirectionsEnum.DIRECTION_WEST;
                case MapNeighbour.Right: return DirectionsEnum.DIRECTION_EAST;
                default: return DirectionsEnum.DIRECTION_SOUTH;
            }
        }

        #endregion

        #region Profiles / Activities

        private PopulationProfileType RollProfileForMap(Map map)
        {
            int idleWeight = System.Math.Max(0, IdleProfilePercent);
            int travellerWeight = System.Math.Max(0, TravellerProfilePercent);
            int gathererWeight = EnableGatherActivity && HasAvailableGatherTarget(map)
                ? System.Math.Max(0, GathererProfilePercent)
                : 0;

            int totalWeight = idleWeight + travellerWeight + gathererWeight;
            if (totalWeight <= 0)
                return PopulationProfileType.Idle;

            int roll = s_random.Next(totalWeight);
            if (roll < idleWeight)
                return PopulationProfileType.Idle;

            roll -= idleWeight;
            if (roll < travellerWeight)
                return PopulationProfileType.Traveller;

            return PopulationProfileType.Gatherer;
        }

        private void AssignActivityForProfile(PopulationCharacter popChar)
        {
            if (popChar == null)
                return;

            popChar.ProfileType = PopulationActivityPolicy.GetProfileForPopulationActor(
                isWorldBootstrapActor: popChar.IsDynamicPopulation,
                requestedProfile: popChar.ProfileType);

            switch (popChar.ProfileType)
            {
                case PopulationProfileType.Gatherer:
                    // Gather stays in code for compatibility but is never assigned at runtime.
                    popChar.ProfileType = PopulationProfileType.Idle;
                    popChar.CurrentActivity = new IdleActivity();
                    ScheduleNextMove(popChar);
                    break;

                case PopulationProfileType.Traveller:
                    popChar.CurrentActivity = new TravellerActivity();
                    ScheduleNextMove(popChar);
                    break;

                default:
                    popChar.CurrentActivity = new IdleActivity();
                    ScheduleNextMove(popChar);
                    break;
            }
        }

        private bool HasAvailableGatherTarget(Map map)
        {
            if (!EnableGatherActivity || map == null)
                return false;

            return map.GetInteractiveObjects()
                .SelectMany(x => x.GetSkills())
                .OfType<SkillHarvest>()
                .Any(IsGatherTargetAvailable);
        }

        #endregion

        #region Factory

        private PopulationCharacter CreateRandomPopulationCharacter(Map map)
        {
            var breed = PopulationLookBuilder.GetRandomBreed();
            if (breed == null)
                return null;

            var sex = PopulationLookBuilder.GetRandomSex();
            var subAreaLevel = map.SubArea?.Record?.Level ?? 0;
            var level = PopulationLookBuilder.GetRandomLevelForSubArea((int)subAreaLevel, MinLevel, MaxLevel);
            var preferredElement = PopulationLookBuilder.GetRandomPreferredElement();
            var paletteIndex = PopulationLookBuilder.RollPaletteIndex();
            var headSkinIndex = PopulationLookBuilder.RollHeadIndex(breed, sex);
            var look = PopulationLookBuilder.BuildLookFromRecipe(
                (sbyte)breed.Id,
                sex,
                level,
                preferredElement,
                paletteIndex,
                headSkinIndex);
            var name = CharacterManager.Instance.GenerateName();

            var cell = map.GetRandomFreeCell();
            if (cell == null)
                return null;

            var direction = (DirectionsEnum)s_random.Next(0, 8);
            var position = new ObjectPosition(map, cell.Id, direction);
            var guildName = PopulationGuildPolicy.ResolveGuildName(
                PopulationGuildName,
                PopulationGuildChancePercent,
                s_random.Next(100));

            return new PopulationCharacter(name, look, sex, level, (sbyte)breed.Id, position, preferredElement, guildName, paletteIndex, headSkinIndex);
        }

        #endregion

        #region Budget SubArea

        private int ResolveDensityBasedMapTarget(Map map)
        {
            float minD;
            float maxD;
            if (map?.SubArea != null && m_subAreaProfiles.TryGetValue(map.SubArea.Id, out var profile))
            {
                minD = profile.MinDensity;
                maxD = profile.MaxDensity;
            }
            else
            {
                minD = DefaultMinDensity;
                maxD = DefaultMaxDensity;
            }

            return PopulationMapDensityTarget.Resolve(
                minD,
                maxD,
                MaxPerSingleMap,
                DynamicPopulationTargetPerMap);
        }

        private int GetWorldPopulationTargetForMap(Map map)
        {
            if (map == null)
                return 0;

            return m_worldPopulationTargetByMap.GetOrAdd(map.Id, _ => ResolveDensityBasedMapTarget(map));
        }

        /// <summary>
        /// Calcule le budget [min, max] pour une SubArea en fonction de la densité configurée
        /// et du nombre de maps éligibles.
        /// </summary>
        private (int min, int max) ComputeSubAreaBudget(SubArea subArea, int eligibleMapCount)
        {
            if (eligibleMapCount <= 0)
                return (0, 0);

            float minD, maxD;
            if (m_subAreaProfiles.TryGetValue(subArea.Id, out var profile))
            {
                minD = profile.MinDensity;
                maxD = profile.MaxDensity;
            }
            else
            {
                minD = DefaultMinDensity;
                maxD = DefaultMaxDensity;
            }

            int min = (int)Math.Floor(minD * eligibleMapCount);
            int max = (int)Math.Ceiling(maxD * eligibleMapCount);

            // S'assurer que max ne dépasse pas (MaxPerSingleMap * nbMaps)
            int absoluteCap = MaxPerSingleMap * eligibleMapCount;
            max = Math.Min(max, absoluteCap);
            min = Math.Min(min, max);

            return (Math.Max(0, min), Math.Max(0, max));
        }

        private int GetEligibleMapCount(SubArea subArea)
        {
            return subArea.Maps.Count(m => !IsMapExcluded(m));
        }

        private List<PopulationCharacter> GetSubAreaPopulationList(SubArea subArea)
        {
            return m_populationBySubArea.GetOrAdd(subArea.Id, _ => new List<PopulationCharacter>());
        }

        #endregion

        #region Exclusions

        private bool IsMapExcluded(Map map)
        {
            // World eligibility adds the sub-area and dungeon checks. Here we
            // reject unusable, instanced, disabled, or explicitly excluded maps.
            if (map == null)
                return true;
            if (map.Record == null || map.Record.SpawnDisabled || map.IsInstantiated)
                return true;
            if (m_excludedMapIds.Contains(map.Id))
                return true;
            if (map.SubArea != null && m_excludedSubAreaIds.Contains(map.SubArea.Id))
                return true;
            if (map.GetRandomFreeCell() == null)
                return true;

            return false;
        }

        private bool IsEligibleWorldPopulationMap(Map map)
        {
            return map != null &&
                   map.SubArea != null &&
                   !map.IsDungeon() &&
                   !IsMapExcluded(map);
        }

        private bool IsSubAreaExcluded(SubArea subArea)
        {
            return subArea == null || m_excludedSubAreaIds.Contains(subArea.Id);
        }

        public void AddExcludedMapId(int mapId) => m_excludedMapIds.Add(mapId);
        public void AddExcludedSubAreaId(int subAreaId) => m_excludedSubAreaIds.Add(subAreaId);

        #endregion

        #region Stats

        public int GetPopulationCount(Map map)
            => m_populationByMap.TryGetValue(map.Id, out var pop) ? pop.Count : 0;

        public int GetPopulationCount(SubArea subArea)
            => m_populationBySubArea.TryGetValue(subArea.Id, out var pop) ? pop.Count : 0;

        public int GetTotalPopulationCount()
            => m_populationBySubArea.Values.Sum(p => p.Count);

        public int GetPopulatedMapCount()
            => m_populationByMap.Count;

        public int GetPopulatedSubAreaCount()
            => m_populationBySubArea.Count(kv => kv.Value.Count > 0);

        public PopulationRuntimeStats GetPopulationRuntimeStats()
        {
            var currentActors = GetTotalPopulationCount();
            var targetActors = m_worldPopulationTargetByMap.Values.Sum(value => Math.Max(0, value));
            if (targetActors == 0 && m_worldPopulationMaps.Count > 0)
                targetActors = m_worldPopulationMaps.Values.Sum(GetWorldPopulationTargetForMap);

            return new PopulationRuntimeStats
            {
                EligibleMapCount = m_worldPopulationMaps.Count,
                TargetActorCount = targetActors > int.MaxValue ? int.MaxValue : (int)targetActors,
                CurrentActorCount = currentActors,
                PendingActorCount = Math.Max(0, m_pendingDynamicPopulation),
                CreatedActorCount = Math.Max(0, m_populationCompletedSpawns),
                QueuedRefillCount = Math.Max(0, m_populationRefillsQueued),
                ReservedArrivalCount = m_mapArrivalCapacity.GetTotalReservedCount(),
                ActiveMigrationCount = GetActivePopulationMigrationCount(),
                MigrationsStarted = Math.Max(0, m_populationMigrationsStarted),
                MigrationsCompleted = Math.Max(0, m_populationMigrationsCompleted),
                MigrationsRejected = Math.Max(0, m_populationMigrationsRejected),
                SafetyPauseCount = Math.Max(0, m_populationSafetyPauses),
                CapacityViolationCount = Math.Max(0, m_populationCapacityViolations),
                CreationPaused = m_populationCreationPaused,
                ObservedLoadPercent = Math.Max(0, m_populationLoadPercent),
                SpawnQueueLength = m_progressiveSpawnQueue.Count,
                PopulatedMapCount = GetPopulatedMapCount(),
                ActivePopulationPvmFights = m_populationPvmFights.Count,
                GhostActorCount = m_ghostStore.Count,
                LiveActorCap = MaxLivePopulationGlobal,
                GhostActorCap = MaxGhostPopulationGlobal,
            };
        }

        private int GetActivePopulationMigrationCount()
        {
            return m_populationByMap.Values
                .SelectMany(population =>
                {
                    lock (population)
                        return population.ToArray();
                })
                .Count(popChar => popChar.IsMapChangePending);
        }

        #endregion
    }

    public sealed class PopulationRuntimeStats
    {
        public int EligibleMapCount { get; set; }
        public int TargetActorCount { get; set; }
        public int CurrentActorCount { get; set; }
        public int PendingActorCount { get; set; }
        public int CreatedActorCount { get; set; }
        public int QueuedRefillCount { get; set; }
        public int ReservedArrivalCount { get; set; }
        public int ActiveMigrationCount { get; set; }
        public int MigrationsStarted { get; set; }
        public int MigrationsCompleted { get; set; }
        public int MigrationsRejected { get; set; }
        public int SafetyPauseCount { get; set; }
        public int CapacityViolationCount { get; set; }
        public bool CreationPaused { get; set; }
        public int ObservedLoadPercent { get; set; }
        public int SpawnQueueLength { get; set; }
        public int PopulatedMapCount { get; set; }
        public int ActivePopulationPvmFights { get; set; }
        public int GhostActorCount { get; set; }
        public int LiveActorCap { get; set; }
        public int GhostActorCap { get; set; }
    }

    internal static class PopulationActivityPolicy
    {
        public static PopulationProfileType GetProfileForPopulationActor(
            bool isWorldBootstrapActor,
            PopulationProfileType requestedProfile)
        {
            // World actors keep their rolled Idle/Traveller mix. Gatherer is never live.
            if (requestedProfile == PopulationProfileType.Gatherer)
                return PopulationProfileType.Idle;

            return requestedProfile;
        }
    }

    internal static class PopulationGuildPolicy
    {
        public static string ResolveGuildName(string configuredGuildName, int guildChancePercent, int rollPercent)
        {
            if (string.IsNullOrWhiteSpace(configuredGuildName))
                return null;

            var chance = Math.Max(0, Math.Min(100, guildChancePercent));
            return rollPercent < chance ? configuredGuildName : null;
        }
    }

    internal static class PopulationMapDensityTarget
    {
        public static int Resolve(float minDensity, float maxDensity, int maxPerSingleMap, int fallbackCap)
        {
            var minD = Math.Max(0f, minDensity);
            var maxD = Math.Max(minD, maxDensity);
            var mid = (minD + maxD) / 2f;
            var rounded = (int)Math.Round(mid, MidpointRounding.AwayFromZero);
            var cap = Math.Max(0, Math.Min(maxPerSingleMap, fallbackCap));
            return Math.Min(cap, Math.Max(0, rounded));
        }
    }

    internal static class PopulationTravelPolicy
    {
        public static bool IsReturnBlocked(
            int previousMapId,
            DateTime blockedUntilUtc,
            int destinationMapId,
            DateTime nowUtc)
        {
            return previousMapId > 0 &&
                   previousMapId == destinationMapId &&
                   blockedUntilUtc > nowUtc;
        }
    }

    internal static class PopulationWorldRefillPolicy
    {
        public static int CalculateMissingActors(
            int targetPerMap,
            int currentOnMap,
            int pendingOnMap,
            int reservedArrivals,
            int maxPerPass)
        {
            var missing = Math.Max(
                0,
                Math.Max(0, targetPerMap) -
                Math.Max(0, currentOnMap) -
                Math.Max(0, pendingOnMap) -
                Math.Max(0, reservedArrivals));

            return Math.Min(missing, Math.Max(0, maxPerPass));
        }
    }

    internal static class PopulationLoadGuard
    {
        public static bool ShouldPause(
            int observedLoadPercent,
            int pauseThresholdPercent,
            int resumeThresholdPercent,
            bool currentlyPaused)
        {
            var load = Math.Max(0, Math.Min(100, observedLoadPercent));
            var pauseThreshold = Math.Max(0, Math.Min(100, pauseThresholdPercent));
            var resumeThreshold = Math.Max(0, Math.Min(pauseThreshold, resumeThresholdPercent));

            return currentlyPaused
                ? load > resumeThreshold
                : load >= pauseThreshold;
        }
    }

    internal sealed class PopulationMapChangeReservation
    {
        public PopulationMapChangeReservation(int mapId, int subAreaId)
        {
            MapId = mapId;
            SubAreaId = subAreaId;
        }

        public int MapId { get; }
        public int SubAreaId { get; }
    }

    internal sealed class PopulationActivityWindow
    {
        private readonly ConcurrentDictionary<int, DateTime> m_lastInterestBySubArea =
            new ConcurrentDictionary<int, DateTime>();

        public void Touch(int subAreaId, DateTime nowUtc)
        {
            m_lastInterestBySubArea.AddOrUpdate(subAreaId, nowUtc, (_, __) => nowUtc);
        }

        public bool IsExpired(int subAreaId, DateTime nowUtc, int graceSeconds)
        {
            DateTime lastInterest;
            return !m_lastInterestBySubArea.TryGetValue(subAreaId, out lastInterest) ||
                   nowUtc >= lastInterest.AddSeconds(Math.Max(0, graceSeconds));
        }

        public void Forget(int subAreaId)
        {
            DateTime ignored;
            m_lastInterestBySubArea.TryRemove(subAreaId, out ignored);
        }

        public int[] GetTrackedSubAreaIds()
        {
            return m_lastInterestBySubArea.Keys.ToArray();
        }
    }

    internal sealed class PopulationBootstrapAllocation
    {
        public PopulationBootstrapAllocation(int mapId, int round)
        {
            MapId = mapId;
            Round = round;
        }

        public int MapId { get; }
        public int Round { get; }
    }

    internal static class PopulationBootstrapPlanner
    {
        public static IReadOnlyList<PopulationBootstrapAllocation> Plan(
            IEnumerable<int> eligibleMapIds,
            int targetPerMap)
        {
            var targets = (eligibleMapIds ?? Enumerable.Empty<int>())
                .Where(mapId => mapId > 0)
                .Distinct()
                .Select(mapId => new KeyValuePair<int, int>(mapId, targetPerMap));
            return Plan(targets);
        }

        public static IReadOnlyList<PopulationBootstrapAllocation> Plan(
            IEnumerable<KeyValuePair<int, int>> mapTargets)
        {
            var targets = (mapTargets ?? Enumerable.Empty<KeyValuePair<int, int>>())
                .Where(entry => entry.Key > 0 && entry.Value > 0)
                .GroupBy(entry => entry.Key)
                .Select(group => new KeyValuePair<int, int>(group.Key, group.Max(entry => entry.Value)))
                .OrderBy(entry => entry.Key)
                .ToArray();

            var maxRounds = targets.Length == 0 ? 0 : targets.Max(entry => entry.Value);
            var result = new List<PopulationBootstrapAllocation>();

            for (var round = 0; round < maxRounds; round++)
            {
                foreach (var entry in targets)
                {
                    if (round < entry.Value)
                        result.Add(new PopulationBootstrapAllocation(entry.Key, round));
                }
            }

            return result;
        }
    }

    internal static class PopulationMapBudget
    {
        public static int CalculateMissingActors(
            int targetPerMap,
            int currentOnMap,
            int pendingOnMap,
            int currentGlobal,
            int pendingGlobal,
            int maxGlobal)
        {
            var mapMissing = Math.Max(
                0,
                Math.Max(0, targetPerMap) - Math.Max(0, currentOnMap) - Math.Max(0, pendingOnMap));
            var globalRoom = Math.Max(
                0,
                Math.Max(0, maxGlobal) - Math.Max(0, currentGlobal) - Math.Max(0, pendingGlobal));
            return Math.Min(mapMissing, globalRoom);
        }
    }

    internal static class PopulationSubAreaBudget
    {
        public static int CalculateAvailableActors(
            int requested,
            int currentInSubArea,
            int pendingInSubArea,
            int maxPerSubArea,
            int currentGlobal,
            int pendingGlobal,
            int maxGlobal)
        {
            var subAreaRoom = Math.Max(
                0,
                maxPerSubArea - Math.Max(0, currentInSubArea) - Math.Max(0, pendingInSubArea));
            var globalRoom = Math.Max(0, maxGlobal - Math.Max(0, currentGlobal) - Math.Max(0, pendingGlobal));
            return Math.Min(Math.Max(0, requested), Math.Min(subAreaRoom, globalRoom));
        }
    }

    internal static class PopulationSubAreaDistribution
    {
        public static IReadOnlyDictionary<int, int> Allocate(
            IEnumerable<int> orderedMapIds,
            IEnumerable<int> excludedMapIds,
            int budget,
            int maxPerMap)
        {
            var result = new Dictionary<int, int>();
            if (orderedMapIds == null || budget <= 0 || maxPerMap <= 0)
                return result;

            var excluded = new HashSet<int>(excludedMapIds ?? Enumerable.Empty<int>());
            var candidates = orderedMapIds
                .Distinct()
                .Where(mapId => !excluded.Contains(mapId))
                .ToList();
            if (candidates.Count == 0)
                return result;

            var remaining = budget;
            while (remaining > 0)
            {
                var added = false;
                foreach (var mapId in candidates)
                {
                    int count;
                    result.TryGetValue(mapId, out count);
                    if (count >= maxPerMap)
                        continue;

                    result[mapId] = count + 1;
                    remaining--;
                    added = true;
                    if (remaining == 0)
                        break;
                }

                if (!added)
                    break;
            }

            return result;
        }
    }

    internal sealed class PopulationMapArrivalCapacity
    {
        private readonly object m_sync = new object();
        private readonly Dictionary<int, int> m_reservedByMap = new Dictionary<int, int>();

        public bool TryReserve(int mapId, int currentOnMap, int maxPerMap)
        {
            lock (m_sync)
            {
                int reserved;
                m_reservedByMap.TryGetValue(mapId, out reserved);
                if (Math.Max(0, currentOnMap) + reserved >= Math.Max(0, maxPerMap))
                    return false;

                m_reservedByMap[mapId] = reserved + 1;
                return true;
            }
        }

        public void Release(int mapId)
        {
            lock (m_sync)
            {
                int reserved;
                if (!m_reservedByMap.TryGetValue(mapId, out reserved))
                    return;

                if (reserved <= 1)
                    m_reservedByMap.Remove(mapId);
                else
                    m_reservedByMap[mapId] = reserved - 1;
            }
        }

        public int GetReservedCount(int mapId)
        {
            lock (m_sync)
            {
                int reserved;
                return m_reservedByMap.TryGetValue(mapId, out reserved) ? reserved : 0;
            }
        }

        public int GetTotalReservedCount()
        {
            lock (m_sync)
                return m_reservedByMap.Values.Sum();
        }
    }

    internal sealed class PopulationSubAreaArrivalCapacity
    {
        private readonly object m_sync = new object();
        private readonly Dictionary<int, int> m_reservedBySubArea = new Dictionary<int, int>();

        public bool TryReserve(int subAreaId, int currentInSubArea, int pendingSpawns, int target)
        {
            lock (m_sync)
            {
                int reserved;
                m_reservedBySubArea.TryGetValue(subAreaId, out reserved);
                if (Math.Max(0, currentInSubArea) + Math.Max(0, pendingSpawns) + reserved >= Math.Max(0, target))
                    return false;

                m_reservedBySubArea[subAreaId] = reserved + 1;
                return true;
            }
        }

        public int GetReservedCount(int subAreaId)
        {
            lock (m_sync)
            {
                int reserved;
                return m_reservedBySubArea.TryGetValue(subAreaId, out reserved) ? reserved : 0;
            }
        }

        public void Release(int subAreaId)
        {
            lock (m_sync)
            {
                int reserved;
                if (!m_reservedBySubArea.TryGetValue(subAreaId, out reserved))
                    return;

                if (reserved <= 1)
                    m_reservedBySubArea.Remove(subAreaId);
                else
                    m_reservedBySubArea[subAreaId] = reserved - 1;
            }
        }
    }

    internal static class PopulationDespawnBudget
    {
        public static int CalculateBatchSize(int currentPopulation)
        {
            return currentPopulation > 0 ? 1 : 0;
        }
    }

    internal sealed class PopulationFightCapacity
    {
        private readonly object m_sync = new object();
        private readonly Dictionary<int, int> m_byMap = new Dictionary<int, int>();
        private readonly Dictionary<int, int> m_bySubArea = new Dictionary<int, int>();
        private int m_total;

        public bool TryReserve(int mapId, int subAreaId, int maxGlobal, int maxPerMap, int maxPerSubArea)
        {
            lock (m_sync)
            {
                if (maxGlobal <= 0 || maxPerMap <= 0 || maxPerSubArea <= 0 ||
                    m_total >= maxGlobal ||
                    GetCount(m_byMap, mapId) >= maxPerMap ||
                    GetCount(m_bySubArea, subAreaId) >= maxPerSubArea)
                    return false;

                m_total++;
                Increment(m_byMap, mapId);
                Increment(m_bySubArea, subAreaId);
                return true;
            }
        }

        public void Release(int mapId, int subAreaId)
        {
            lock (m_sync)
            {
                if (GetCount(m_byMap, mapId) <= 0 || GetCount(m_bySubArea, subAreaId) <= 0)
                    return;

                m_total = Math.Max(0, m_total - 1);
                Decrement(m_byMap, mapId);
                Decrement(m_bySubArea, subAreaId);
            }
        }

        private static int GetCount(IDictionary<int, int> counts, int id)
        {
            int count;
            return counts.TryGetValue(id, out count) ? count : 0;
        }

        private static void Increment(IDictionary<int, int> counts, int id)
        {
            counts[id] = GetCount(counts, id) + 1;
        }

        private static void Decrement(IDictionary<int, int> counts, int id)
        {
            var next = GetCount(counts, id) - 1;
            if (next <= 0)
                counts.Remove(id);
            else
                counts[id] = next;
        }
    }
}
