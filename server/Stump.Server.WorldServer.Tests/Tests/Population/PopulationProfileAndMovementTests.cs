using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Population;
using Stump.Server.WorldServer.Game.Population.Activities;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Population
{
    public sealed class PopulationProfileAndMovementTests
    {
        [Fact]
        public void DefaultConfiguration_IsFailClosedAndPlayerCentric()
        {
            var configuration = new PopulationConfiguration();

            Assert.False(configuration.Enabled);
            Assert.False(configuration.SpawnEverywhereOnServerStart);
            Assert.False(configuration.KeepPopulationAliveWithoutPlayers);
            Assert.False(configuration.EnablePopulationPvmFights);
            Assert.Equal(350, configuration.MaxDynamicPopulationGlobal);
            Assert.Equal(40, configuration.MaxDynamicPopulationPerSubArea);
            Assert.Equal(90, configuration.InactiveSubAreaDespawnDelaySeconds);
            Assert.Equal(60, configuration.MinMoveDelaySeconds);
            Assert.Equal(180, configuration.MaxMoveDelaySeconds);
            Assert.Equal(5000, configuration.MovementTickIntervalMs);
        }

        [Fact]
        public void DefaultConfiguration_DisablesGatherProfilesAndLegacyAmbientFights()
        {
            var configuration = new PopulationConfiguration();

            Assert.Equal(0, configuration.GathererProfilePercent);
            Assert.False(configuration.EnableGatherActivity);
            Assert.False(configuration.EnableAmbientPopulationFights);
        }

        [Fact]
        public void DefaultConfiguration_DisablesPopulationPvmFights()
        {
            var configuration = new PopulationConfiguration();

            Assert.False(configuration.EnablePopulationPvmFights);
        }

        [Fact]
        public void DefaultConfiguration_UsesBoundedSubAreaPopulationLifecycle()
        {
            var configuration = new PopulationConfiguration();

            Assert.False(configuration.SpawnEverywhereOnServerStart);
            Assert.False(configuration.KeepPopulationAliveWithoutPlayers);
            Assert.Equal(1, configuration.ProgressiveSpawnBatchSize);
            Assert.Equal(750, configuration.ProgressiveSpawnIntervalMs);
            Assert.Equal(0.3f, configuration.DefaultMinDensity);
            Assert.Equal(0.8f, configuration.DefaultMaxDensity);
            Assert.Equal(40, configuration.MaxDynamicPopulationPerSubArea);
            Assert.Equal(90, configuration.InactiveSubAreaDespawnDelaySeconds);
            Assert.Equal(350, configuration.MaxDynamicPopulationGlobal);
            Assert.Equal(3, configuration.MaxPerSingleMap);
            Assert.Equal(3, configuration.DynamicPopulationTargetPerMap);
            Assert.Equal(60, configuration.MinMoveDelaySeconds);
            Assert.Equal(180, configuration.MaxMoveDelaySeconds);
            Assert.Equal(60, configuration.MapReturnCooldownSeconds);
            Assert.True(configuration.PopulationLoadGuardEnabled);
            Assert.Equal(85, configuration.PopulationLoadPauseThresholdPercent);
            Assert.Equal(70, configuration.PopulationLoadResumeThresholdPercent);
        }

        [Fact]
        public void DefaultConfiguration_UsesAdventurerGuildForPopulation()
        {
            var configuration = new PopulationConfiguration();

            Assert.Equal("Aventuriers", configuration.PopulationGuildName);
            Assert.Equal(40, configuration.PopulationGuildChancePercent);
        }

        [Fact]
        public void DefaultConfiguration_UsesIdleMajorityProfileMix()
        {
            var configuration = new PopulationConfiguration();

            Assert.Equal(60, configuration.IdleProfilePercent);
            Assert.Equal(40, configuration.TravellerProfilePercent);
            Assert.Equal(0, configuration.GathererProfilePercent);
            Assert.False(configuration.EnableGatherActivity);
        }

        [Fact]
        public void ProgressiveSpawnQueue_OnlyTakesConfiguredBatch()
        {
            var queue = new ConcurrentQueue<int>();
            queue.Enqueue(1);
            queue.Enqueue(2);
            queue.Enqueue(3);

            var batch = PopulationManager.DequeueSpawnBatch(queue, 1);

            Assert.Single(batch);
            Assert.Equal(1, batch[0]);
            Assert.Equal(2, queue.Count);
        }

        [Fact]
        public void PopulationBootstrapPlanner_DistributesThreeRoundsAcrossEligibleMaps()
        {
            var plan = PopulationBootstrapPlanner.Plan(
                new[] { 30, 10, 20, 20 },
                targetPerMap: 3);

            Assert.Equal(
                new[] { 10, 20, 30, 10, 20, 30, 10, 20, 30 },
                plan.Select(entry => entry.MapId).ToArray());
            Assert.Equal(
                new[] { 0, 0, 0, 1, 1, 1, 2, 2, 2 },
                plan.Select(entry => entry.Round).ToArray());
        }

        [Fact]
        public void PopulationBootstrapPlanner_EmptyInputProducesNoRequests()
        {
            var plan = PopulationBootstrapPlanner.Plan(null, targetPerMap: 3);

            Assert.Empty(plan);
        }

        [Fact]
        public void PopulationActivityPolicy_KeepsRolledIdleForWorldActors()
        {
            Assert.Equal(
                PopulationProfileType.Idle,
                PopulationActivityPolicy.GetProfileForPopulationActor(
                    isWorldBootstrapActor: true,
                    requestedProfile: PopulationProfileType.Idle));
            Assert.Equal(
                PopulationProfileType.Traveller,
                PopulationActivityPolicy.GetProfileForPopulationActor(
                    isWorldBootstrapActor: true,
                    requestedProfile: PopulationProfileType.Traveller));
            Assert.Equal(
                PopulationProfileType.Idle,
                PopulationActivityPolicy.GetProfileForPopulationActor(
                    isWorldBootstrapActor: true,
                    requestedProfile: PopulationProfileType.Gatherer));
        }

        [Fact]
        public void PopulationGuildPolicy_LeavesMostActorsWithoutGuildTag()
        {
            Assert.Null(PopulationGuildPolicy.ResolveGuildName("Aventuriers", 40, 40));
            Assert.Null(PopulationGuildPolicy.ResolveGuildName("Aventuriers", 40, 99));
            Assert.Equal("Aventuriers", PopulationGuildPolicy.ResolveGuildName("Aventuriers", 40, 0));
            Assert.Equal("Aventuriers", PopulationGuildPolicy.ResolveGuildName("Aventuriers", 40, 39));
            Assert.Null(PopulationGuildPolicy.ResolveGuildName(" ", 100, 0));
        }

        [Fact]
        public void PopulationMapDensityTarget_MapsHubStartAndQuietZones()
        {
            Assert.Equal(3, PopulationMapDensityTarget.Resolve(2.0f, 3.5f, maxPerSingleMap: 3, fallbackCap: 3));
            Assert.Equal(2, PopulationMapDensityTarget.Resolve(1.0f, 2.0f, maxPerSingleMap: 3, fallbackCap: 3));
            Assert.Equal(1, PopulationMapDensityTarget.Resolve(0.3f, 0.8f, maxPerSingleMap: 3, fallbackCap: 3));
            Assert.Equal(0, PopulationMapDensityTarget.Resolve(0.1f, 0.3f, maxPerSingleMap: 3, fallbackCap: 3));
        }

        [Fact]
        public void PopulationBootstrapPlanner_HonorsPerMapDensityTargets()
        {
            var plan = PopulationBootstrapPlanner.Plan(new[]
            {
                new KeyValuePair<int, int>(10, 3),
                new KeyValuePair<int, int>(20, 1),
                new KeyValuePair<int, int>(30, 0),
            });

            Assert.Equal(
                new[] { 10, 20, 10, 10 },
                plan.Select(entry => entry.MapId).ToArray());
            Assert.Equal(
                new[] { 0, 0, 1, 2 },
                plan.Select(entry => entry.Round).ToArray());
        }

        [Fact]
        public void PopulationTravelPolicy_BlocksOnlyThePreviousMapDuringCooldown()
        {
            var nowUtc = new DateTime(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);
            var blockedUntilUtc = nowUtc.AddSeconds(60);

            Assert.True(PopulationTravelPolicy.IsReturnBlocked(20, blockedUntilUtc, 20, nowUtc));
            Assert.False(PopulationTravelPolicy.IsReturnBlocked(20, blockedUntilUtc, 21, nowUtc));
            Assert.False(PopulationTravelPolicy.IsReturnBlocked(20, blockedUntilUtc, 20, blockedUntilUtc));
        }

        [Fact]
        public void PopulationWorldRefillPolicy_CountsCurrentPendingAndArrivals()
        {
            Assert.Equal(1, PopulationWorldRefillPolicy.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 1,
                pendingOnMap: 0,
                reservedArrivals: 1,
                maxPerPass: 1));
            Assert.Equal(0, PopulationWorldRefillPolicy.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 2,
                pendingOnMap: 0,
                reservedArrivals: 1,
                maxPerPass: 1));
        }

        [Fact]
        public void PopulationLoadGuard_UsesHysteresisBeforeResumingCreation()
        {
            Assert.True(PopulationLoadGuard.ShouldPause(90, 85, 70, currentlyPaused: false));
            Assert.True(PopulationLoadGuard.ShouldPause(75, 85, 70, currentlyPaused: true));
            Assert.False(PopulationLoadGuard.ShouldPause(70, 85, 70, currentlyPaused: true));
            Assert.False(PopulationLoadGuard.ShouldPause(70, 85, 70, currentlyPaused: false));
        }

        [Fact]
        public void DynamicPopulationTarget_IsSharedByPlayersOnTheSameMap()
        {
            Assert.Equal(3, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 0,
                pendingOnMap: 0,
                currentGlobal: 0,
                pendingGlobal: 0,
                maxGlobal: 350));
            Assert.Equal(1, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 2,
                pendingOnMap: 0,
                currentGlobal: 0,
                pendingGlobal: 0,
                maxGlobal: 350));
            Assert.Equal(0, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 0,
                pendingOnMap: 3,
                currentGlobal: 0,
                pendingGlobal: 3,
                maxGlobal: 350));
            Assert.Equal(0, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 3,
                pendingOnMap: 0,
                currentGlobal: 0,
                pendingGlobal: 0,
                maxGlobal: 350));
        }

        [Fact]
        public void DynamicPopulationTarget_RespectsGlobalCap()
        {
            Assert.Equal(2, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 3,
                currentOnMap: 0,
                pendingOnMap: 0,
                currentGlobal: 348,
                pendingGlobal: 0,
                maxGlobal: 350));
            Assert.Equal(0, PopulationMapBudget.CalculateMissingActors(
                targetPerMap: 6,
                currentOnMap: 0,
                pendingOnMap: 0,
                currentGlobal: 350,
                pendingGlobal: 0,
                maxGlobal: 350));
        }

        [Fact]
        public void DynamicSubAreaPopulationWindow_ExpiresAfterConfiguredGrace()
        {
            var window = new PopulationActivityWindow();
            var lastSeen = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc);

            window.Touch(100, lastSeen);

            Assert.False(window.IsExpired(100, lastSeen.AddSeconds(89), 90));
            Assert.True(window.IsExpired(100, lastSeen.AddSeconds(90), 90));
        }

        [Fact]
        public void DynamicPopulationDespawn_RemovesOnlyOneActorPerMaintenanceTick()
        {
            Assert.Equal(1, PopulationDespawnBudget.CalculateBatchSize(3));
            Assert.Equal(0, PopulationDespawnBudget.CalculateBatchSize(0));
        }

        [Fact]
        public void SubAreaPopulationDistribution_DoesNotSpawnOnTheMapThatActivatedTheZone()
        {
            var allocation = PopulationSubAreaDistribution.Allocate(
                new[] { 100, 101, 102, 103 },
                excludedMapIds: new[] { 100 },
                budget: 6,
                maxPerMap: 2);

            Assert.False(allocation.ContainsKey(100));
            Assert.Equal(6, allocation.Values.Sum());
            Assert.All(allocation.Values, count => Assert.InRange(count, 1, 2));
        }

        [Fact]
        public void SubAreaPopulationDistribution_LeavesASingleActivatingMapEmpty()
        {
            var allocation = PopulationSubAreaDistribution.Allocate(
                new[] { 100 },
                excludedMapIds: new[] { 100 },
                budget: 4,
                maxPerMap: 4);

            Assert.Empty(allocation);
        }

        [Fact]
        public void SubAreaPopulationBudget_LeavesRoomForOtherActiveZones()
        {
            var budget = PopulationSubAreaBudget.CalculateAvailableActors(
                requested: 40,
                currentInSubArea: 0,
                pendingInSubArea: 0,
                maxPerSubArea: 24,
                currentGlobal: 50,
                pendingGlobal: 2,
                maxGlobal: 80);

            Assert.Equal(24, budget);
            Assert.Equal(4, PopulationSubAreaBudget.CalculateAvailableActors(
                requested: 40,
                currentInSubArea: 18,
                pendingInSubArea: 2,
                maxPerSubArea: 24,
                currentGlobal: 74,
                pendingGlobal: 2,
                maxGlobal: 80));
        }

        [Fact]
        public void SubAreaPopulationBudget_RefillsOnlyWhatTheStableTargetIsMissing()
        {
            const int target = 10;
            const int current = 8;
            const int pending = 1;
            var missing = target - current - pending;

            Assert.Equal(1, PopulationSubAreaBudget.CalculateAvailableActors(
                requested: missing,
                currentInSubArea: current,
                pendingInSubArea: pending,
                maxPerSubArea: 24,
                currentGlobal: 30,
                pendingGlobal: pending,
                maxGlobal: 80));
        }

        [Fact]
        public void PopulationMapArrivalCapacity_ReservesTheLastSlotOnlyOnce()
        {
            var capacity = new PopulationMapArrivalCapacity();

            Assert.True(capacity.TryReserve(100, currentOnMap: 3, maxPerMap: 4));
            Assert.Equal(1, capacity.GetReservedCount(100));
            Assert.False(capacity.TryReserve(100, currentOnMap: 3, maxPerMap: 4));

            capacity.Release(100);

            Assert.Equal(0, capacity.GetReservedCount(100));
            Assert.True(capacity.TryReserve(100, currentOnMap: 3, maxPerMap: 4));
        }

        [Fact]
        public void PopulationSubAreaArrivalCapacity_ProtectsTheStableTargetAcrossMigrations()
        {
            var capacity = new PopulationSubAreaArrivalCapacity();

            Assert.True(capacity.TryReserve(10, currentInSubArea: 7, pendingSpawns: 0, target: 8));
            Assert.False(capacity.TryReserve(10, currentInSubArea: 7, pendingSpawns: 0, target: 8));

            capacity.Release(10);

            Assert.False(capacity.TryReserve(10, currentInSubArea: 8, pendingSpawns: 0, target: 8));
        }

        [Fact]
        public void PopulationFightCapacity_ReservesAndReleasesLimitsAtomically()
        {
            var capacity = new PopulationFightCapacity();

            Assert.True(capacity.TryReserve(100, 10, 2, 1, 1));
            Assert.False(capacity.TryReserve(100, 10, 2, 1, 1));
            Assert.False(capacity.TryReserve(101, 10, 2, 1, 1));
            Assert.True(capacity.TryReserve(101, 11, 2, 1, 1));
            Assert.False(capacity.TryReserve(102, 12, 2, 1, 1));

            capacity.Release(100, 10);

            Assert.True(capacity.TryReserve(102, 12, 2, 1, 1));
        }

        [Fact]
        public void SubAreaLevel_UsesSmallLocalLevelGap()
        {
            for (var i = 0; i < 30; i++)
            {
                var level = PopulationLookBuilder.GetRandomLevelForSubArea(80, 1, 200);
                Assert.InRange(level, (ushort)72, (ushort)88);
            }
        }

        [Fact]
        public void MissingSubAreaLevel_FallsBackToConfiguredRange()
        {
            for (var i = 0; i < 30; i++)
            {
                var level = PopulationLookBuilder.GetRandomLevelForSubArea(0, 40, 45);
                Assert.InRange(level, (ushort)40, (ushort)45);
            }
        }

        [Fact]
        public void PreferredElement_IsAlwaysAnOffensiveElement()
        {
            for (var i = 0; i < 30; i++)
            {
                var element = PopulationLookBuilder.GetRandomPreferredElement();
                Assert.Contains(element, new[]
                {
                    ElementType.Fire,
                    ElementType.Water,
                    ElementType.Earth,
                    ElementType.Air,
                });
            }
        }

        [Fact]
        public void DefaultConfiguration_UsesGhostLodCaps()
        {
            var configuration = new PopulationConfiguration();

            Assert.Equal(120, configuration.MaxLivePopulationGlobal);
            Assert.Equal(8000, configuration.MaxGhostPopulationGlobal);
            Assert.Equal(80, configuration.GhostMovementBudgetPerTick);
        }

        [Fact]
        public void PopulationGhostMaterializePolicy_RespectsMapAndGlobalLiveCaps()
        {
            Assert.Equal(2, PopulationGhostMaterializePolicy.CalculateMaterializeCount(
                ghostCountOnMap: 3,
                liveCountOnMap: 1,
                targetPerMap: 3,
                liveGlobalCount: 118,
                maxLiveGlobal: 120));
            Assert.Equal(0, PopulationGhostMaterializePolicy.CalculateMaterializeCount(
                ghostCountOnMap: 3,
                liveCountOnMap: 0,
                targetPerMap: 3,
                liveGlobalCount: 120,
                maxLiveGlobal: 120));
            Assert.Equal(0, PopulationGhostMaterializePolicy.CalculateMaterializeCount(
                ghostCountOnMap: 0,
                liveCountOnMap: 0,
                targetPerMap: 3,
                liveGlobalCount: 0,
                maxLiveGlobal: 120));
        }

        [Fact]
        public void PopulationGhostTickPolicy_SchedulesFutureMoves()
        {
            var nowUtc = new DateTime(2026, 8, 12, 12, 0, 0, DateTimeKind.Utc);
            var nextMove = PopulationGhostTickPolicy.ScheduleNextMoveUtc(nowUtc, 60, 180, new Random(7));

            Assert.True(nextMove > nowUtc);
            Assert.InRange((nextMove - nowUtc).TotalSeconds, 60, 180);
        }

        [Fact]
        public void PopulationLookPool_ReusesCachedLookForSameRecipe()
        {
            PopulationLookPool.ClearCacheForTests();

            var ghost = new PopulationGhost
            {
                BreedId = 1,
                Sex = Stump.DofusProtocol.Enums.SexTypeEnum.SEX_MALE,
                Level = 50,
                PreferredElement = ElementType.Fire,
                PaletteIndex = 2,
                HeadSkinIndex = 1,
            };

            var firstKey = PopulationLookPool.BuildCacheKey(ghost);
            var secondKey = PopulationLookPool.BuildCacheKey(ghost);

            Assert.Equal(firstKey, secondKey);
        }

        [Theory]
        [InlineData(1.9, false)]
        [InlineData(2, true)]
        [InlineData(4, true)]
        [InlineData(6, true)]
        [InlineData(6.1, false)]
        public void IdleActivity_OnlyTargetsShortLocalDistances(double distance, bool expected)
        {
            Assert.Equal(expected, IdleActivity.IsLocalDistance(distance));
        }
    }
}
