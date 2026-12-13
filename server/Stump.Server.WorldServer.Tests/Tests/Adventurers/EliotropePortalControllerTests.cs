using System;
using System.Collections.Generic;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class EliotropePortalControllerTests
    {
        [Fact]
        public void SharedPlanningBudgetStopsBeforeTheGlobalTurnLimit()
        {
            Assert.False(EliotropePortalController.IsPlanningBudgetExceeded(179));
            Assert.True(EliotropePortalController.IsPlanningBudgetExceeded(180));
        }

        [Theory]
        [InlineData(14629)]
        [InlineData(29098)]
        [InlineData(14598)]
        public void TriggeredChildSpellsInheritTheirParentPortalRoute(int spellId)
        {
            Assert.True(EliotropePortalController.IsPortalRoutingExempt(spellId));
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void MeleeDangerTriggersEscapeBeforePortalSetup(int distance, bool expected)
        {
            Assert.Equal(expected, EliotropePortalController.IsMeleeDangerDistance(distance));
        }

        [Theory]
        [InlineData(5, 4, true)]
        [InlineData(9, 4, true)]
        [InlineData(4, 4, false)]
        [InlineData(3, 4, false)]
        [InlineData(10, 0, false)]
        [InlineData(5, -1, false)]
        public void ShortKitApproachOnlyTriggersBeyondKitRange(int foeDist, int kitRange, bool expected)
        {
            Assert.Equal(expected, EliotropePortalController.ShouldApproachShortKit(foeDist, kitRange));
        }

        [Fact]
        public void EmergencyEscapeAcceptsAPortalExitThatImprovesDistanceEvenWhenStillThreatened()
        {
            Assert.True(EliotropePortalController.IsImprovingEmergencyPortalExit(
                currentEnemyDistance: 1,
                exitEnemyDistance: 4));
        }

        [Theory]
        [InlineData(12, true, false, true)]
        [InlineData(12, true, true, false)]
        [InlineData(12, false, false, false)]
        [InlineData(0, true, false, false)]
        public void MovementTackleGuardOnlyBlocksWhenThePathIsActuallyRisky(
            int remainingAp,
            bool currentCellHasTackleRisk,
            bool allowTackleRiskWithRemainingAp,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.BlocksWalkWhileLockedWithRemainingAp(
                    remainingAp,
                    currentCellHasTackleRisk,
                    allowTackleRiskWithRemainingAp));
        }

        [Fact]
        public void DecisionModule_EmergencyEscapeMovesOntoPortalWithTraversalEnabled()
        {
            var decision = new EliotropePortalDecisionModule().Plan(new EliotropeTurnSnapshot
            {
                EmergencyPortalEntryCellId = 203
            });

            Assert.Equal(EliotropeTurnDecisionKind.TraversePortalEscape, decision.Kind);
            Assert.Equal((short)203, decision.DestinationCellId);
            Assert.True(decision.AllowTeamPortalTraversal);
        }

        [Theory]
        [InlineData(0, 1, false)]
        [InlineData(1, 0, false)]
        [InlineData(1, 1, false)]
        [InlineData(1, 2, false)]
        [InlineData(1, 3, true)]
        public void EndTurnNeutralKeepsTheTwoPortalNetworkOnline(
            int remainingAp,
            int ownedActivePortals,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalController.ShouldCloseOwnedPortalAtEnd(
                    remainingAp,
                    ownedActivePortals));
        }

        [Theory]
        [InlineData(true, 2, false)]
        [InlineData(true, 3, true)]
        [InlineData(false, 4, false)]
        public void PortalRules_CloseOnlyWhenNetworkHasSparePortals(
            bool damageSucceeded,
            int activePortalCount,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldClosePortalAtTurnEnd(
                    damageSucceeded,
                    activePortalCount));
        }

        [Fact]
        public void SpecializedPortalActionMarksTheTurnAsAlreadyUseful()
        {
            var trace = new AdventurerDecisionTrace("Eliotrope", AdventurerElement.Air);

            trace.CastSucceeded(14574, "Portail", "cell", "opening");

            Assert.True(trace.HasMarker(AdventurerDecisionMarker.ActionSucceeded));
        }

        [Fact]
        public void NetworkState_CountsNeutralPortalButDoesNotExposeItAsUsable()
        {
            var state = EliotropePortalNetworkState.FromSnapshots(new[]
            {
                Portal(1, 100, owned: true, active: true),
                Portal(2, 101, owned: true, active: false, neutral: true),
                Portal(3, 102, owned: false, active: true),
                Portal(4, 103, owned: true, active: true, occupied: true),
            });

            Assert.Equal(4, state.TotalTeamPortalCount);
            Assert.Equal(2, state.UsablePortals.Count);
            Assert.Single(state.OwnedUsablePortals);
            Assert.Equal(1, state.OwnedUsablePortals[0].PortalId);
            Assert.True(state.IsAtServerLimit);
        }

        [Fact]
        public void NetworkState_RefusesReplacementWhenServerWouldRemoveAlliedPortal()
        {
            var state = EliotropePortalNetworkState.FromSnapshots(new[]
            {
                Portal(10, 100, owned: false, active: true),
                Portal(11, 101, owned: true, active: true),
                Portal(12, 102, owned: true, active: true),
                Portal(13, 103, owned: true, active: true),
            });

            Assert.Equal(10, state.ServerRemovalCandidate.PortalId);
            Assert.True(state.ReplacementWouldRemoveAlliedPortal);
            Assert.False(state.CanReplaceServerRemovalCandidate);
        }

        [Fact]
        public void NetworkState_SeparatesEnemyPortalsFromTeamLimit()
        {
            var state = EliotropePortalNetworkState.FromSnapshots(new[]
            {
                Portal(1, 100, owned: true, active: true),
                Portal(2, 101, owned: false, active: true, team: false),
            });

            Assert.Single(state.TeamPortals);
            Assert.Single(state.EnemyPortals);
            Assert.Equal(1, state.TotalTeamPortalCount);
            Assert.Equal(2, state.EnemyPortals[0].PortalId);
        }

        [Fact]
        public void TargetSelector_KeepsCurrentTargetUntilChallengerIsTwentyFivePercentBetter()
        {
            var candidates = new List<EliotropeTargetCandidate>
            {
                new EliotropeTargetCandidate(1, tacticalScore: 100d),
                new EliotropeTargetCandidate(2, tacticalScore: 124d),
            };

            var selected = EliotropeTargetSelector.Select(candidates, currentTargetId: 1);

            Assert.Equal(1, selected.TargetId);
        }

        [Fact]
        public void TargetSelector_SwitchesForLargeGainOrGuaranteedKill()
        {
            var largeGain = EliotropeTargetSelector.Select(new[]
            {
                new EliotropeTargetCandidate(1, tacticalScore: 100d),
                new EliotropeTargetCandidate(2, tacticalScore: 126d),
            }, currentTargetId: 1);

            var lethal = EliotropeTargetSelector.Select(new[]
            {
                new EliotropeTargetCandidate(1, tacticalScore: 200d),
                new EliotropeTargetCandidate(2, tacticalScore: 20d, guaranteedLethal: true),
            }, currentTargetId: 1);

            Assert.Equal(2, largeGain.TargetId);
            Assert.Equal(2, lethal.TargetId);
        }

        [Theory]
        [InlineData(0, 1.25d)]
        [InlineData(5, 1.35d)]
        [InlineData(10, 1.45d)]
        public void PortalRules_UseExactServerDamageMultiplier(int castDistance, double expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ComputeDamageMultiplier(castDistance), 6);
        }

        [Fact]
        public void PortalRules_ContinueSetupWhenOnlyTheFollowingPlacementImprovesTheNetwork()
        {
            var shouldContinue = EliotropePortalRules.ShouldContinueSetup(
                activePortalCount: 2,
                hasImmediateShot: false,
                improvesCurrentPlacement: false,
                hasFutureShot: false,
                improvesFollowingPlacement: true);

            Assert.True(shouldContinue);
        }

        [Fact]
        public void CombatMemory_RejectsAVisitedCellUntilTargetOrNetworkChanges()
        {
            var memory = new EliotropeCombatMemory();

            memory.RecordMovement(42, "p1,p2", 318, 275);
            memory.RecordMovement(42, "p1,p2", 275, 290);
            memory.RecordMovement(42, "p1,p2", 290, 303);

            Assert.False(memory.CanVisitPosition(42, "p1,p2", 318));
            Assert.True(memory.CanVisitPosition(42, "p1,p2,p3", 318));
            Assert.True(memory.CanVisitPosition(84, "p1,p2", 318));
        }

        [Fact]
        public void CombatMemory_RejectsRuntimeRefusedDestinationOnlyForSameTargetAndNetwork()
        {
            var memory = new EliotropeCombatMemory();

            memory.RecordRejectedMovement(42, "p1,p2", 275);

            Assert.False(memory.CanVisitPosition(42, "p1,p2", 275));
            Assert.True(memory.CanVisitPosition(42, "p1,p2", 290));
            Assert.True(memory.CanVisitPosition(42, "p1,p2,p3", 275));
            Assert.True(memory.CanVisitPosition(84, "p1,p2", 275));
        }

        [Fact]
        public void CombatMemory_AllowsTwoPositionOnlyMovesUntilProgress()
        {
            var memory = new EliotropeCombatMemory();

            Assert.True(memory.CanUsePositionOnlyMovement(42, "p1,p2"));
            memory.RecordPositionOnlyMovement(42, "p1,p2", 318, 275);

            Assert.True(memory.CanUsePositionOnlyMovement(42, "p1,p2"));
            memory.RecordPositionOnlyMovement(42, "p1,p2", 275, 290);
            Assert.False(memory.CanUsePositionOnlyMovement(42, "p1,p2"));
            Assert.True(memory.CanUsePositionOnlyMovement(42, "p1,p2,p3"));

            memory.RecordMovement(42, "p1,p2,p3", 290, 303);
            Assert.True(memory.CanUsePositionOnlyMovement(42, "p1,p2,p3"));
        }

        [Fact]
        public void CombatMemory_PlannedEmergencyTraversalIsNotCompletedBeforeTheExitIsObserved()
        {
            var memory = new EliotropeCombatMemory();
            memory.PlanEmergencyTraversal(
                entryCellId: 260,
                exitCellId: 358,
                networkSignature: "260:active,358:active",
                targetId: 42,
                exitEnemyDistance: 6);

            var status = memory.ObserveEmergencyTraversal(
                currentCellId: 318,
                networkSignature: "260:active,358:active",
                targetId: 42,
                activePortalCellIds: new short[] { 260, 358 },
                currentEnemyDistance: 1,
                exitEnemyDistance: 6);

            Assert.Equal(EliotropeEmergencyTraversalStatus.Pending, status);
            Assert.True(memory.HasEmergencyTraversal);
        }

        [Theory]
        [InlineData(331, "network-a", 42d, true, true, 1, 6, EliotropeEmergencyTraversalStatus.Pending, true)]
        [InlineData(358, "disabled-network", 84d, false, false, 6, 0, EliotropeEmergencyTraversalStatus.Traversed, false)]
        [InlineData(331, "network-b", 42d, true, true, 1, 6, EliotropeEmergencyTraversalStatus.Invalidated, false)]
        [InlineData(331, "network-a", 42d, false, true, 1, 6, EliotropeEmergencyTraversalStatus.Invalidated, false)]
        [InlineData(331, "network-a", 42d, true, false, 1, 6, EliotropeEmergencyTraversalStatus.Invalidated, false)]
        [InlineData(331, "network-a", 42d, true, true, 6, 6, EliotropeEmergencyTraversalStatus.Invalidated, false)]
        [InlineData(331, "network-a", 84d, true, true, 1, 6, EliotropeEmergencyTraversalStatus.Invalidated, false)]
        public void CombatMemory_EmergencyTraversalKeepsItsRouteUntilExitOrInvalidation(
            short currentCellId,
            string networkSignature,
            double targetId,
            bool entryActive,
            bool exitActive,
            int currentEnemyDistance,
            int exitEnemyDistance,
            EliotropeEmergencyTraversalStatus expectedStatus,
            bool expectedIntent)
        {
            var memory = new EliotropeCombatMemory();
            memory.PlanEmergencyTraversal(
                entryCellId: 260,
                exitCellId: 358,
                networkSignature: "network-a",
                targetId: 42,
                exitEnemyDistance: 6);
            var activePortalCellIds = new List<short>();
            if (entryActive)
                activePortalCellIds.Add(260);
            if (exitActive)
                activePortalCellIds.Add(358);

            var status = memory.ObserveEmergencyTraversal(
                currentCellId,
                networkSignature,
                targetId,
                activePortalCellIds,
                currentEnemyDistance,
                exitEnemyDistance);

            Assert.Equal(expectedStatus, status);
            Assert.Equal(expectedIntent, memory.HasEmergencyTraversal);
            if (expectedIntent)
            {
                Assert.Equal((short)260, memory.EmergencyTraversal.EntryCellId);
                Assert.Equal((short)358, memory.EmergencyTraversal.ExitCellId);
                Assert.Equal("network-a", memory.EmergencyTraversal.NetworkSignature);
                Assert.Equal(42d, memory.EmergencyTraversal.TargetId);
                Assert.Equal(6, memory.EmergencyTraversal.ExitEnemyDistance);
            }
        }

        [Fact]
        public void CombatMemory_DoesNotNeutralizeTheSamePortalTwiceOnAnUnchangedNetwork()
        {
            var memory = new EliotropeCombatMemory();

            Assert.True(memory.CanNeutralizePortal(42, "p1,p2", 203));
            memory.RecordNeutralization(42, "p1,p2", 203);

            Assert.False(memory.CanNeutralizePortal(42, "p1,p2", 203));
            Assert.True(memory.CanNeutralizePortal(42, "p1,p2", 204));
            Assert.False(memory.CanNeutralizePortal(42, "p1,p2,p3", 203));
            Assert.True(memory.CanNeutralizePortal(84, "p1,p2", 203));
        }

        [Fact]
        public void DecisionModule_AllowsVerifiedLateralOrRetreatRebuild()
        {
            foreach (var destinationDistance in new[] { 8, 10 })
            {
                var decision = new EliotropePortalDecisionModule().Plan(new EliotropeTurnSnapshot
                {
                    MovementDestinationCellId = 204,
                    HasVerifiedRebuild = true,
                    CurrentTargetDistance = 8,
                    DestinationTargetDistance = destinationDistance
                });

                Assert.Equal(EliotropeTurnDecisionKind.MoveForVerifiedNextRoute, decision.Kind);
                Assert.Equal((short)204, decision.DestinationCellId);
                Assert.False(decision.AllowTeamPortalTraversal);
            }
        }

        [Fact]
        public void DecisionModule_RefusesApproachWithoutImmediateRoutedShot()
        {
            var decision = new EliotropePortalDecisionModule().Plan(new EliotropeTurnSnapshot
            {
                MovementDestinationCellId = 204,
                HasVerifiedRebuild = true,
                CurrentTargetDistance = 8,
                DestinationTargetDistance = 5
            });

            Assert.Equal(EliotropeTurnDecisionKind.HoldPosition, decision.Kind);
            Assert.Null(decision.DestinationCellId);
        }

        [Theory]
        [InlineData(true, true, 8, 5, true)]
        [InlineData(false, true, 8, 5, false)]
        [InlineData(false, true, 8, 8, true)]
        [InlineData(false, true, 8, 10, true)]
        [InlineData(false, false, 8, 10, false)]
        public void PortalRules_OnlyApproachWithoutAnImmediateRoutedShotIsRejected(
            bool hasRoutedShot,
            bool hasVerifiedRebuild,
            int currentTargetDistance,
            int destinationTargetDistance,
            bool expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ShouldMoveToNetworkPosition(
                hasRoutedShot,
                hasVerifiedRebuild,
                currentTargetDistance,
                destinationTargetDistance));
        }

        [Theory]
        [InlineData(1, false, 7, 8, 5, true)]
        [InlineData(2, false, 7, 8, 5, false)]
        [InlineData(2, false, 7, 16, 7, false)]
        [InlineData(2, false, 7, 8, 8, true)]
        [InlineData(2, false, 7, 8, 10, true)]
        [InlineData(2, true, 7, 8, 5, true)]
        public void PortalRules_SharedMovementDoesNotApproachBeforeNetworkDamage(
            int activePortalCount,
            bool damageSucceeded,
            int minimumNetworkDistance,
            int currentTargetDistance,
            int destinationTargetDistance,
            bool expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ShouldAllowSharedMovement(
                activePortalCount,
                damageSucceeded,
                minimumNetworkDistance,
                currentTargetDistance,
                destinationTargetDistance));
        }

        [Fact]
        public void PortalRules_RejectAlliedMovementPathThatTouchesAnActivePortal()
        {
            Assert.True(EliotropePortalRules.IsAlliedActivePortalCell(
                new short[] { 203, 202 },
                202));
            Assert.True(EliotropePortalRules.PathUsesAlliedActivePortal(
                new short[] { 218, 215, 202 },
                new short[] { 203, 202 }));
            Assert.False(EliotropePortalRules.PathUsesAlliedActivePortal(
                new short[] { 218, 215, 216 },
                new short[] { 203, 202 }));
        }

        [Fact]
        public void PortalRules_SetupRetreatUsesTheFarthestSafeCell()
        {
            var selected = EliotropePortalRules.SelectSetupRetreat(
                currentTargetDistance: 5,
                new[]
                {
                    new EliotropePortalRetreatCandidate("short", movementCost: 2, targetDistance: 7, nearestEnemyDistance: 7),
                    new EliotropePortalRetreatCandidate("max", movementCost: 3, targetDistance: 8, nearestEnemyDistance: 8),
                    new EliotropePortalRetreatCandidate("side", movementCost: 3, targetDistance: 5, nearestEnemyDistance: 9),
                });

            Assert.NotNull(selected);
            Assert.Equal("max", selected.Key);
        }

        [Fact]
        public void PortalRules_SetupRetreatDoesNotMoveSidewaysOrTowardTheTarget()
        {
            var selected = EliotropePortalRules.SelectSetupRetreat(
                currentTargetDistance: 5,
                new[]
                {
                    new EliotropePortalRetreatCandidate("side", movementCost: 3, targetDistance: 5, nearestEnemyDistance: 8),
                    new EliotropePortalRetreatCandidate("forward", movementCost: 3, targetDistance: 4, nearestEnemyDistance: 8),
                });

            Assert.Null(selected);
        }

        [Fact]
        public void PortalRules_PreferThePlacementThatNeedsFewerCastsBeforeDamage()
        {
            var selected = EliotropePortalRules.SelectProgressingPlacement(
                currentCastsToShot: 3,
                new[]
                {
                    new EliotropePortalProgress("pretty-network", castsToShot: 2, tacticalScore: 9000d),
                    new EliotropePortalProgress("attack-next", castsToShot: 1, tacticalScore: 100d),
                    new EliotropePortalProgress("no-progress", castsToShot: 3, tacticalScore: 20000d),
                });

            Assert.NotNull(selected);
            Assert.Equal("attack-next", selected.Key);
        }

        [Fact]
        public void PortalRules_RejectPlacementsThatDoNotGetCloserToDamage()
        {
            var selected = EliotropePortalRules.SelectProgressingPlacement(
                currentCastsToShot: 2,
                new[]
                {
                    new EliotropePortalProgress("same", castsToShot: 2, tacticalScore: 9000d),
                    new EliotropePortalProgress("worse", castsToShot: 3, tacticalScore: 20000d),
                });

            Assert.Null(selected);
        }

        [Fact]
        public void PortalRules_FullNetworkRejectsProjectionOnlyProgress()
        {
            Assert.False(EliotropePortalRules.ShouldUseStrictProgress(
                activePortalCount: 4,
                projectionGain: 4,
                targetDistanceGain: 0));
            Assert.False(EliotropePortalRules.ShouldUseStrictProgress(
                activePortalCount: 3,
                projectionGain: 4,
                targetDistanceGain: 0));
            Assert.False(EliotropePortalRules.ShouldUseStrictProgress(
                activePortalCount: 4,
                projectionGain: 0,
                targetDistanceGain: 1));
            Assert.True(EliotropePortalRules.ShouldUseStrictProgress(
                activePortalCount: 4,
                projectionGain: 1,
                targetDistanceGain: 1));
            Assert.True(EliotropePortalRules.ShouldUseStrictProgress(
                activePortalCount: 2,
                projectionGain: 1,
                targetDistanceGain: 0));
        }

        [Theory]
        [InlineData(false, false, false, false, false)]
        [InlineData(true, false, false, false, true)]
        [InlineData(false, true, false, false, true)]
        [InlineData(false, false, true, false, true)]
        [InlineData(false, false, false, true, true)]
        public void PortalRules_PortalSetupRequiresVerifiedPayoff(
            bool hasImmediateShot,
            bool hasNextTurnShot,
            bool hasFutureShot,
            bool projectedLineHitsTarget,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldAcceptVerifiedPortalSetup(
                    hasImmediateShot,
                    hasNextTurnShot,
                    hasFutureShot,
                projectedLineHitsTarget));
        }

        [Theory]
        [InlineData(0, false, true)]
        [InlineData(1, false, true)]
        [InlineData(2, false, false)]
        [InlineData(3, false, false)]
        [InlineData(4, false, false)]
        [InlineData(2, true, true)]
        [InlineData(3, true, true)]
        [InlineData(4, true, true)]
        public void PortalRules_FirstTwoPortalsBuildTheNetworkBeforePayoffIsRequired(
            int existingPortalCount,
            bool hasVerifiedPayoff,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldAcceptPortalSetup(
                    existingPortalCount,
                    hasVerifiedPayoff));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Eliotrope, true, false, false)]
        [InlineData(PlayableBreedEnum.Eliotrope, true, true, true)]
        [InlineData(PlayableBreedEnum.Ecaflip, true, false, false)]
        [InlineData(PlayableBreedEnum.Ecaflip, true, true, true)]
        [InlineData(PlayableBreedEnum.Iop, true, false, true)]
        public void PortalSetupAlone_DoesNotTriggerPostAttackFlee(
            PlayableBreedEnum breed,
            bool actionSucceeded,
            bool damageSucceeded,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerMovementPolicy.HasOffensiveProgressForFlee(
                    breed,
                    actionSucceeded,
                    damageSucceeded));
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, true)]
        [InlineData(true, true, true)]
        public void EliotropeDamage_IsPortalRoutedOnly(
            bool isPortalRouted,
            bool isLethal,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.CanUseEliotropeDamage(
                    isPortalRouted,
                    isLethal));
        }

        [Fact]
        public void EliotropeDamage_AllowsExplicitDirectRecoveryAfterPortalSearchFailed()
        {
            Assert.True(AdventurerActions.CanUseEliotropeDamage(
                isPortalRouted: false,
                isLethal: false,
                directFallbackAllowed: true));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Eliotrope, true, AdventurerActionExecutionResult.RuntimeRejected, true)]
        [InlineData(PlayableBreedEnum.Eliotrope, true, AdventurerActionExecutionResult.PolicyRejected, false)]
        [InlineData(PlayableBreedEnum.Eliotrope, false, AdventurerActionExecutionResult.RuntimeRejected, false)]
        [InlineData(PlayableBreedEnum.Iop, true, AdventurerActionExecutionResult.RuntimeRejected, false)]
        public void RuntimeRefusedPortalCast_UnlocksOnlyEliotropeDirectRecovery(
            PlayableBreedEnum breed,
            bool isPortalRouted,
            AdventurerActionExecutionResult executionResult,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalController.ShouldAllowDirectFallbackAfterRuntimeRefusal(
                    breed,
                    isPortalRouted,
                    executionResult));
        }

        [Fact]
        public void RuntimeRefusedPortalCast_MarksTheTurnForDirectRecovery()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eliotrope,
                AdventurerElement.Air);
            var candidate = new AdventurerCandidate
            {
                SpellId = 14610,
                IsPortalRouted = true
            };

            EliotropePortalController.MarkDirectFallbackAfterRuntimeRefusal(
                context,
                candidate);

            Assert.True(EliotropePortalController.AllowsDirectFallback(context));
            Assert.True(context.Trace.HasMarker(
                AdventurerDecisionMarker.EliotropeRuntimePortalCastRefused));
            Assert.Contains(
                context.Trace.Entries,
                entry => entry.Contains("runtime_routed_cast_refused spell#14610"));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Eliotrope, false, false, true, false)]
        [InlineData(PlayableBreedEnum.Eliotrope, false, true, true, false)]
        [InlineData(PlayableBreedEnum.Eliotrope, true, false, true, true)]
        [InlineData(PlayableBreedEnum.Cra, false, false, true, true)]
        [InlineData(PlayableBreedEnum.Cra, false, false, false, false)]
        public void DirectOpportunityCapture_OnlyReportsDamageTheBreedCanExecute(
            PlayableBreedEnum breed,
            bool isPortalRouted,
            bool isLethal,
            bool passesRuntimeChecks,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.IsExecutableDirectDamageOpportunity(
                    breed,
                    isPortalRouted,
                    isLethal,
                    passesRuntimeChecks));
        }

        [Fact]
        public void NeutralSelectionIsDefensivelyArbitrated()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "EliotropePortalController.cs");

            // Spec #159: the portal to close is arbitrated by threat
            // differential, not blindly the nearest. The recovery path keeps
            // nearest-first, the tactical path defaults to nearest when no
            // portal is a liability.
            Assert.Contains("var nearest = neutralTarget;", source);
            Assert.Contains("neutralTarget = ownedPortals[0];", source);
            Assert.Contains("defensive neutral selected portal=", source);
            Assert.Contains("EliotropeDefensiveNeutralRules.ShouldNeutralizePortal(", source);
            Assert.DoesNotContain("foreach (var nearest in ownedPortals)", source);
        }

        [Theory]
        [InlineData(false, 4, false)]
        [InlineData(true, 2, false)]
        [InlineData(true, 3, true)]
        public void Neutral_IsOnlyTheFinalActionAfterPortalDamage(
            bool damageSucceeded,
            int activePortalCount,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldClosePortalAtTurnEnd(
                    damageSucceeded,
                    activePortalCount));
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        [InlineData(4, false)]
        public void PortalRules_PreferShortRouteBeforeLocalProgress(int castsToShot, bool expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ShouldPreferPortalRoute(castsToShot));
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, true)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        public void PortalRules_LongRouteTriesAUsefulMoveFirst(int castsToShot, bool expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ShouldMoveBeforePortalRoute(castsToShot, maximumVerifiedCasts: 4));
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        public void PortalRules_OnlyExecutesRoutesThatReachVerifiedDamage(int castsToShot, bool expected)
        {
            Assert.Equal(expected, EliotropePortalRules.ShouldExecutePortalRoute(castsToShot, maximumVerifiedCasts: 4));
        }

        [Theory]
        [InlineData(false, false, false, false)]
        [InlineData(true, false, false, true)]
        [InlineData(false, true, false, true)]
        [InlineData(false, false, true, true)]
        public void PortalRules_FullNetworkReplacementRequiresAConcreteShot(
            bool hasImmediateShot,
            bool projectedLineHitsTarget,
            bool followingPlacementHasShot,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldReplaceFullNetworkPortal(
                    hasImmediateShot,
                    projectedLineHitsTarget,
                    followingPlacementHasShot));
        }

        [Fact]
        public void PortalRules_TargetProgressBeatsAProjectionOnlyGain()
        {
            var targetProgress = EliotropePortalRules.ScoreStrictProgress(
                projectionGain: 0,
                targetDistanceGain: 1,
                castThroughPortal: false);
            var projectionOnly = EliotropePortalRules.ScoreStrictProgress(
                projectionGain: 4,
                targetDistanceGain: 0,
                castThroughPortal: false);

            Assert.True(targetProgress > projectionOnly);
        }

        [Fact]
        public void OpeningPortalSearch_PrioritizesCellsReachableFromTheCaster()
        {
            var nearCaster = EliotropePortalRules.ScoreOpeningCandidateOrder(
                existingPortalCount: 0,
                casterDistance: 2,
                targetDistance: 20,
                nearestPortalDistance: 0);
            var nearTargetButUnreachable = EliotropePortalRules.ScoreOpeningCandidateOrder(
                existingPortalCount: 0,
                casterDistance: 18,
                targetDistance: 1,
                nearestPortalDistance: 0);

            Assert.True(nearCaster < nearTargetButUnreachable);
        }

        [Fact]
        public void SecondOpeningPortal_PrioritizesTargetProgressOverCasterProximity()
        {
            var towardTarget = EliotropePortalRules.ScoreOpeningCandidateOrder(
                existingPortalCount: 1,
                casterDistance: 8,
                targetDistance: 4,
                nearestPortalDistance: 3);
            var parkedNearCaster = EliotropePortalRules.ScoreOpeningCandidateOrder(
                existingPortalCount: 1,
                casterDistance: 2,
                targetDistance: 18,
                nearestPortalDistance: 2);

            Assert.True(towardTarget < parkedNearCaster);
        }

        [Theory]
        [InlineData(0, false, false, true)]
        [InlineData(1, false, false, true)]
        [InlineData(1, true, false, false)]
        [InlineData(1, true, true, true)]
        [InlineData(2, true, true, false)]
        public void BrokenActiveNetwork_CompletesWhenASlotOrReplacementExists(
            int activePortalCount,
            bool isAtServerLimit,
            bool canReplace,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldCompleteBrokenActiveNetwork(
                    activePortalCount,
                    isAtServerLimit,
                    canReplace));
        }

        [Theory]
        [InlineData(true, 0, false)]
        [InlineData(false, 0, false)]
        [InlineData(false, 3, true)]
        public void PortalDamageSearch_UsesMovementWhenStandingShotIsMissing(
            bool foundWithoutMovement,
            int remainingMp,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldSearchPortalDamageWithMovement(
                    foundWithoutMovement,
                    remainingMp));
        }

        [Theory]
        [InlineData(1, true, 2, true)]
        [InlineData(1, true, 1, false)]
        [InlineData(1, false, 4, false)]
        [InlineData(0, true, 4, false)]
        [InlineData(2, true, 4, false)]
        public void SecondOpeningPortal_PrefersVerifiedImmediateShotWhenApRemains(
            int existingPortalCount,
            bool hasImmediateShotCandidate,
            int remainingApAfterPlacement,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldPreferImmediateOpeningShot(
                    existingPortalCount,
                    hasImmediateShotCandidate,
                    remainingApAfterPlacement));
        }

        [Theory]
        [InlineData(0, false, 2, 4, 4)]
        [InlineData(2, false, 2, 4, 4)]
        [InlineData(4, false, 2, 4, 2)]
        [InlineData(2, true, 2, 4, 2)]
        public void PortalSetupCastLimit_AllowsFullBuildUntilRoutedDamageLands(
            int activePortalCount,
            bool damageSucceededThisTurn,
            int defaultLimit,
            int buildLimit,
            int expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.GetMaxPortalCastsPerTurn(
                    activePortalCount,
                    damageSucceededThisTurn,
                    defaultLimit,
                    buildLimit));
        }

        [Fact]
        public void FirstPortal_IsTheFarAnchorAndSecondPortalAdvancesTowardTheTarget()
        {
            Assert.True(
                EliotropePortalRules.ScoreOpeningAnchor(existingPortalCount: 0, targetDistance: 24)
                > EliotropePortalRules.ScoreOpeningAnchor(existingPortalCount: 0, targetDistance: 17));
            Assert.True(
                EliotropePortalRules.ScoreOpeningAnchor(existingPortalCount: 1, targetDistance: 17)
                > EliotropePortalRules.ScoreOpeningAnchor(existingPortalCount: 1, targetDistance: 24));
        }

        [Theory]
        [InlineData("1:100", "1:100", false)]
        [InlineData("1:100", "1:100,2:200", true)]
        public void PortalSearchBudget_RestartsWhenTheLiveNetworkChanges(
            string plannedSignature,
            string liveSignature,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalRules.ShouldRestartPlanningClock(
                    plannedSignature,
                    liveSignature));
        }

        [Fact]
        public void PortalRoutedDamageCanReverseAPathToReachItsVerifiedCastCell()
        {
            Assert.True(AdventurerActions.ShouldAllowTacticalDamageMove(
                isDamage: true,
                isPortalRouted: true,
                hasLowProgressionSpellbook: false,
                hasCurrentCellDirectDamage: true));
            Assert.False(AdventurerActions.ShouldAllowTacticalDamageMove(
                isDamage: true,
                isPortalRouted: false,
                hasLowProgressionSpellbook: false,
                hasCurrentCellDirectDamage: true));
        }

        [Fact]
        public void PortalRoutedDamage_KeepsThePortalEntryAsItsCastCell()
        {
            Assert.False(AdventurerActions.ShouldUseLiveActorTargetCell(
                isPortalRouted: true,
                hasLiveTargetCell: true,
                usesAreaCastCellSearch: false));
        }

        [Theory]
        [InlineData(true, true, false, true)]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, false, false)]
        [InlineData(true, true, true, false)]
        public void FullUnusableNetwork_IsRebuiltInsteadOfPassing(
            bool atServerLimit,
            bool canReplaceOwnPortal,
            bool hasPortalDamage,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalController.ShouldRebuildUnusableFullNetwork(
                    atServerLimit,
                    canReplaceOwnPortal,
                    hasPortalDamage));
        }

        [Theory]
        [InlineData(true, true, false, true, true)]
        [InlineData(true, true, false, false, false)]
        [InlineData(true, false, false, true, false)]
        [InlineData(true, true, true, true, false)]
        public void DeadlockReposition_IsOnlyAOneShotEscapeFromTheAntiSpiralLock(
            bool atServerLimit,
            bool canReplaceOwnPortal,
            bool hasPortalDamage,
            bool antiSpiralLockActive,
            bool expected)
        {
            Assert.Equal(
                expected,
                EliotropePortalController.ShouldTryDeadlockReposition(
                    atServerLimit,
                    canReplaceOwnPortal,
                    hasPortalDamage,
                    antiSpiralLockActive));
        }

        [Fact]
        public void NetworkState_RefusesAFollowingReplacementThatWouldRemoveAnAlliedPortal()
        {
            var state = EliotropePortalNetworkState.FromSnapshots(new[]
            {
                Portal(10, 100, owned: true, active: true),
                Portal(11, 101, owned: false, active: true),
                Portal(12, 102, owned: true, active: true),
                Portal(13, 103, owned: true, active: true),
            });

            Assert.True(state.CanRemoveTeamPortalAtCell(100));
            Assert.False(state.CanRemoveTeamPortalAtCell(101));
        }

        private static EliotropePortalSnapshot Portal(
            int id,
            short cellId,
            bool owned,
            bool active,
            bool neutral = false,
            bool occupied = false,
            bool team = true)
        {
            return new EliotropePortalSnapshot(
                id,
                cellId,
                casterId: owned ? -1 : -2,
                isOwned: owned,
                isActive: active,
                isNeutral: neutral,
                isOccupied: occupied,
                isTeamPortal: team);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);
                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}
