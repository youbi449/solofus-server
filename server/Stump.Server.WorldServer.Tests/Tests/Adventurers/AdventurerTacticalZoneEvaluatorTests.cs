using System;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTacticalZoneEvaluatorTests
    {
        [Fact]
        public void PushStopsOnTheFirstAlliedHazardItActuallyCrosses()
        {
            var zones = new[]
            {
                new AdventurerTacticalZoneSnapshot(8, AdventurerTacticalZoneKind.Trap, 0, new short[] { 103 }, true),
                new AdventurerTacticalZoneSnapshot(9, AdventurerTacticalZoneKind.BombWall, 0, new short[] { 104 }, true)
            };

            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                actorTeamId: 1,
                pathCellIds: new short[] { 102, 103, 104 },
                zones: zones);

            Assert.True(result.Accepted);
            Assert.Equal((short)103, result.FinalCellId);
            Assert.Equal((short)8, result.TriggerId);
            Assert.Equal(AdventurerTacticalZoneKind.Trap, result.TriggerKind);
        }

        [Fact]
        public void EnemyHazardDoesNotCountAsTeamSynergy()
        {
            var enemyTrap = new AdventurerTacticalZoneSnapshot(
                8,
                AdventurerTacticalZoneKind.Trap,
                casterTeamId: 1,
                cellIds: new short[] { 103 },
                stopsMovement: true);

            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                actorTeamId: 1,
                pathCellIds: new short[] { 102, 103 },
                zones: new[] { enemyTrap });

            Assert.False(result.Accepted);
        }

        [Fact]
        public void AZoneNearThePathButNotCrossedGetsNoBonus()
        {
            var nearbyWall = new AdventurerTacticalZoneSnapshot(
                9,
                AdventurerTacticalZoneKind.BombWall,
                casterTeamId: 0,
                cellIds: new short[] { 110 },
                stopsMovement: true);

            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                actorTeamId: 1,
                pathCellIds: new short[] { 102, 103, 104 },
                zones: new[] { nearbyWall });

            Assert.False(result.Accepted);
        }

        [Theory]
        [InlineData(MovementType.Teleport)]
        [InlineData(MovementType.Throw)]
        public void CarriedEnemyIsPlacedOnTheCastCell(MovementType movementType)
        {
            var zone = Zone(cellId: 140, expectedDamage: 80d);

            var result = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: movementType,
                carriesEnemy: true,
                casterStartCellId: 100,
                castCellId: 140,
                movedTargetPathCellIds: Array.Empty<short>(),
                movedCasterPathCellIds: Array.Empty<short>(),
                targetLifePoints: 120,
                zones: new[] { zone });

            Assert.True(result.Accepted);
            Assert.Equal((short)140, result.FinalCellId);
            Assert.Equal(80d, result.PayoffScore);
        }

        [Fact]
        public void CarryDoesNotProduceAnOffensiveZoneGain()
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: MovementType.Carry,
                carriesEnemy: false,
                casterStartCellId: 100,
                castCellId: 100,
                movedTargetPathCellIds: new short[] { 140 },
                movedCasterPathCellIds: Array.Empty<short>(),
                targetLifePoints: 120,
                zones: new[] { Zone(cellId: 140, expectedDamage: 80d) });

            Assert.False(result.Accepted);
            Assert.Equal(0d, result.PayoffScore);
        }

        [Theory]
        [InlineData(MovementType.Advance)]
        [InlineData(MovementType.Retreat)]
        public void AdvanceOrRetreatOnlyScoresWhenItDropsACarriedEnemy(MovementType movementType)
        {
            var zone = Zone(cellId: 100, expectedDamage: 70d);

            var withoutCarriedEnemy = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: movementType,
                carriesEnemy: false,
                casterStartCellId: 100,
                castCellId: 150,
                movedTargetPathCellIds: Array.Empty<short>(),
                movedCasterPathCellIds: new short[] { 101 },
                targetLifePoints: 120,
                zones: new[] { zone });
            var withCarriedEnemy = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: movementType,
                carriesEnemy: true,
                casterStartCellId: 100,
                castCellId: 150,
                movedTargetPathCellIds: Array.Empty<short>(),
                movedCasterPathCellIds: new short[] { 101 },
                targetLifePoints: 120,
                zones: new[] { zone });

            Assert.False(withoutCarriedEnemy.Accepted);
            Assert.True(withCarriedEnemy.Accepted);
            Assert.Equal((short)100, withCarriedEnemy.FinalCellId);
            Assert.Equal(70d, withCarriedEnemy.PayoffScore);
        }

        [Theory]
        [InlineData(MovementType.Advance)]
        [InlineData(MovementType.Retreat)]
        public void BlockedAdvanceOrRetreatDoesNotDropTheCarriedEnemy(MovementType movementType)
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: movementType,
                carriesEnemy: true,
                casterStartCellId: 100,
                castCellId: 150,
                movedTargetPathCellIds: Array.Empty<short>(),
                movedCasterPathCellIds: Array.Empty<short>(),
                targetLifePoints: 120,
                zones: new[] { Zone(cellId: 100, expectedDamage: 70d) });

            Assert.False(result.Accepted);
            Assert.Equal(0d, result.PayoffScore);
        }

        [Fact]
        public void EmptyMovementDoesNotHitAZoneOnCellZero()
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateMovementProjection(
                actorTeamId: 1,
                movementType: MovementType.Carry,
                carriesEnemy: false,
                casterStartCellId: 0,
                castCellId: 0,
                movedTargetPathCellIds: Array.Empty<short>(),
                movedCasterPathCellIds: Array.Empty<short>(),
                targetLifePoints: 120,
                zones: new[] { Zone(cellId: 0, expectedDamage: 70d) });

            Assert.False(result.Accepted);
        }

        [Fact]
        public void TriggerDamageRatherThanZoneKindSetsThePayoff()
        {
            var weak = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                1,
                new short[] { 103 },
                new[] { Zone(cellId: 103, expectedDamage: 25d) },
                targetLifePoints: 200);
            var strong = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                1,
                new short[] { 103 },
                new[] { Zone(cellId: 103, expectedDamage: 90d) },
                targetLifePoints: 200);

            Assert.Equal(25d, weak.PayoffScore);
            Assert.Equal(90d, strong.PayoffScore);
        }

        [Fact]
        public void PayoffIsBoundedByRemainingTargetLife()
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                1,
                new short[] { 103 },
                new[] { Zone(cellId: 103, expectedDamage: 200d) },
                targetLifePoints: 55);

            Assert.Equal(55d, result.PayoffScore);
        }

        [Fact]
        public void DeadTargetHasNoTacticalZonePayoff()
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                1,
                new short[] { 103 },
                new[] { Zone(cellId: 103, expectedDamage: 200d) },
                targetLifePoints: 0);

            Assert.Equal(0d, result.PayoffScore);
        }

        [Fact]
        public void AllySafetyPenaltyCanCancelTheWholeGain()
        {
            var result = AdventurerTacticalZoneEvaluator.EvaluateProjectedPath(
                1,
                new short[] { 103 },
                new[] { Zone(cellId: 103, expectedDamage: 100d, allySafetyPenalty: 120d) },
                targetLifePoints: 200);

            Assert.True(result.Accepted);
            Assert.Equal(0d, result.PayoffScore);
        }

        private static AdventurerTacticalZoneSnapshot Zone(
            short cellId,
            double expectedDamage,
            double allySafetyPenalty = 0d)
        {
            return new AdventurerTacticalZoneSnapshot(
                triggerId: 8,
                kind: AdventurerTacticalZoneKind.Trap,
                casterTeamId: 0,
                cellIds: new[] { cellId },
                stopsMovement: true,
                expectedDamage: expectedDamage,
                allySafetyPenalty: allySafetyPenalty);
        }
    }
}
