using System.Linq;
using Moq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.Server.WorldServer.Game.Fights;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTeamCoordinatorTests
    {
        [Fact]
        public void RefreshingTheBoardInvalidatesAnIntentFromThePreviousBoard()
        {
            var coordinator = new AdventurerTeamCoordinator();

            coordinator.RefreshBoard("fight=1;team=0;turn=1;board=A");
            coordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 500d,
                reason: "ally can finish target"));

            Assert.Single(coordinator.Snapshot.Intents);

            coordinator.RefreshBoard("fight=1;team=0;turn=1;board=B");

            Assert.Empty(coordinator.Snapshot.Intents);
        }

        [Fact]
        public void RefreshingTheBoardInvalidatesOnlyTheIntentWhoseTargetMoved()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 500, cellId: 123),
                Actor(99, alive: true, lifePoints: 500, cellId: 222)));
            coordinator.Publish(FocusIntent(targetId: 42, targetCellId: 123));
            coordinator.Publish(FocusIntent(targetId: 99, targetCellId: 222));

            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 500, cellId: 124),
                Actor(99, alive: true, lifePoints: 450, cellId: 222)));

            var remaining = Assert.Single(coordinator.Snapshot.Intents);
            Assert.Equal(99d, remaining.TargetId);
        }

        [Fact]
        public void TerrainIntentSurvivesActorDamageButNotATerrainChange()
        {
            var coordinator = new AdventurerTeamCoordinator();
            var glyph = TacticalObject("Glyph", id: 7, cellId: 123);
            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 500, cellId: 123),
                glyph));
            coordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.MoveIntoTacticalZone,
                producerId: 10,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 300d,
                reason: "move enemy into glyph"));

            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 450, cellId: 123),
                glyph));

            Assert.Single(coordinator.Snapshot.Intents);

            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 450, cellId: 123),
                TacticalObject("Glyph", id: 7, cellId: 124)));

            Assert.Empty(coordinator.Snapshot.Intents);
        }

        [Fact]
        public void RuntimeRejectionInvalidatesOnlyTheMatchingConsumerAndTarget()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 500, cellId: 123),
                Actor(99, alive: true, lifePoints: 500, cellId: 222)));
            coordinator.Publish(FocusIntent(targetId: 42, targetCellId: 123));
            coordinator.Publish(FocusIntent(targetId: 99, targetCellId: 222));

            coordinator.Observe(Observation(
                AdventurerTeamObservationKind.RuntimeRejected,
                actorId: 11,
                targetId: 42,
                targetCellId: 123));

            var remaining = Assert.Single(coordinator.Snapshot.Intents);
            Assert.Equal(99d, remaining.TargetId);
            Assert.Equal(
                AdventurerTeamObservationKind.RuntimeRejected,
                Assert.Single(coordinator.Snapshot.Observations).Kind);
        }

        [Fact]
        public void OnlyAnActualCellChangeIsObservedAsUsefulMovement()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard(Board(
                Actor(11, alive: true, lifePoints: 500, cellId: 123)));

            coordinator.Observe(Observation(
                AdventurerTeamObservationKind.UsefulMovement,
                actorId: 11,
                targetId: 0,
                targetCellId: 0,
                sourceCellId: 123,
                destinationCellId: 123));

            Assert.Empty(coordinator.Snapshot.Observations);

            coordinator.Observe(Observation(
                AdventurerTeamObservationKind.UsefulMovement,
                actorId: 11,
                targetId: 0,
                targetCellId: 0,
                sourceCellId: 123,
                destinationCellId: 124));

            var movement = Assert.Single(coordinator.Snapshot.Observations);
            Assert.Equal((short)124, movement.DestinationCellId);
        }

        [Fact]
        public void PolicyRejectionsAreBoundedAndDoNotInvalidateIntentions()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard(Board(
                Actor(42, alive: true, lifePoints: 500, cellId: 123)));
            coordinator.Publish(FocusIntent(targetId: 42, targetCellId: 123));

            for (var index = 0; index < 40; index++)
            {
                coordinator.Observe(new AdventurerTeamObservation(
                    AdventurerTeamObservationKind.PolicyRejected,
                    actorId: 11,
                    spellId: index,
                    targetId: 42,
                    targetCellId: 123,
                    sourceCellId: -1,
                    destinationCellId: -1,
                    reason: "policy rejection"));
            }

            Assert.Single(coordinator.Snapshot.Intents);
            Assert.Equal(32, coordinator.Snapshot.Observations.Count);
            Assert.Equal(8, coordinator.Snapshot.Observations.First().SpellId);
            Assert.Equal(39, coordinator.Snapshot.Observations.Last().SpellId);
        }

        [Fact]
        public void RegistrySharesByFightAndTeamThenReleasesAtFightEnd()
        {
            var registry = new AdventurerTeamCoordinatorRegistry();
            var fight = new Mock<IFight>();

            var first = registry.GetOrCreate(fight.Object, TeamEnum.TEAM_CHALLENGER);
            var sameTeam = registry.GetOrCreate(fight.Object, TeamEnum.TEAM_CHALLENGER);
            var otherTeam = registry.GetOrCreate(fight.Object, TeamEnum.TEAM_DEFENDER);

            Assert.Same(first, sameTeam);
            Assert.NotSame(first, otherTeam);

            fight.Raise(instance => instance.FightEnded += null, fight.Object);

            var afterFight = registry.GetOrCreate(fight.Object, TeamEnum.TEAM_CHALLENGER);
            Assert.NotSame(first, afterFight);
        }

        [Fact]
        public void ASecondEquivalentProtectionOnTheSameAllyIsPenalized()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard("fight=1;team=0;turn=1;board=A");
            coordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 10,
                consumerId: 10,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 300d,
                reason: "shield already covers ally",
                purposeKey: "shield"));

            var evaluation = coordinator.Evaluate(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 11,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 180d,
                reason: "second shield",
                purposeKey: "shield"));

            Assert.True(evaluation.Score < 0d);
            Assert.Equal("equivalent support already reserved", evaluation.Reason);
        }

        [Fact]
        public void APlannedAttackOnTheSharedFocusTargetIsRewarded()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard("fight=1;team=0;turn=1;board=A");
            coordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 240d,
                reason: "team can finish target"));

            var evaluation = coordinator.Evaluate(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 11,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 160d,
                reason: "attack focused target"));

            Assert.True(evaluation.Score > 0d);
            Assert.Equal("supports shared focus target", evaluation.Reason);
        }

        [Fact]
        public void EmergencyProtectionIsNotBlockedByAnExistingReservation()
        {
            var coordinator = new AdventurerTeamCoordinator();
            coordinator.RefreshBoard("fight=1;team=0;turn=1;board=A");
            coordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 10,
                consumerId: 10,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 120d,
                reason: "small shield reserved",
                purposeKey: "shield"));

            var evaluation = coordinator.Evaluate(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 11,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 500d,
                reason: "ally in immediate danger",
                purposeKey: "shield",
                isEmergency: true));

            Assert.Equal(0d, evaluation.Score);
            Assert.Equal("emergency bypasses support reservation", evaluation.Reason);
        }

        private static AdventurerTeamIntent FocusIntent(int targetId, short targetCellId)
        {
            return new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 11,
                targetId: targetId,
                targetCellId: targetCellId,
                expectedValue: 200d,
                reason: "focus target");
        }

        private static string Board(params string[] entries)
        {
            return string.Concat(entries ?? new string[0]);
        }

        private static string Actor(int id, bool alive, int lifePoints, short cellId)
        {
            return $"actor:{id}:TestActor:1:{(alive ? 1 : 0)}:{lifePoints}:{cellId}:0:0:|";
        }

        private static string TacticalObject(string kind, int id, short cellId)
        {
            return $"object:{kind}:{id}:10:1:{cellId}:6:1:2:{cellId},|";
        }

        private static AdventurerTeamObservation Observation(
            AdventurerTeamObservationKind kind,
            int actorId,
            int targetId,
            short targetCellId,
            short sourceCellId = -1,
            short destinationCellId = -1)
        {
            return new AdventurerTeamObservation(
                kind,
                actorId,
                spellId: 70001,
                targetId: targetId,
                targetCellId: targetCellId,
                sourceCellId: sourceCellId,
                destinationCellId: destinationCellId,
                reason: "test observation");
        }
    }
}
