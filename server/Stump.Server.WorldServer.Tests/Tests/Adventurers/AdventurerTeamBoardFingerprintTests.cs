using System;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTeamBoardFingerprintTests
    {
        [Fact]
        public void CurrentActionAndMovementPointsDoNotChangeTheFingerprint()
        {
            var beforeReset = Actor(actionPoints: 12, movementPoints: 6);
            var afterReset = Actor(actionPoints: 0, movementPoints: 0);

            var before = AdventurerTeamBoardFingerprint.Capture(
                new[] { beforeReset },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());
            var after = AdventurerTeamBoardFingerprint.Capture(
                new[] { afterReset },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());

            Assert.Equal(before, after);
        }

        [Fact]
        public void ActorInputOrderDoesNotChangeTheFingerprint()
        {
            var first = Actor(id: 10, cellId: 123);
            var second = Actor(id: 20, cellId: 321);

            var forward = AdventurerTeamBoardFingerprint.Capture(
                new[] { first, second },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());
            var reverse = AdventurerTeamBoardFingerprint.Capture(
                new[] { second, first },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());

            Assert.Equal(forward, reverse);
        }

        [Fact]
        public void LifeCellAndStatesDoChangeTheFingerprint()
        {
            var baseline = AdventurerTeamBoardFingerprint.Capture(
                new[] { Actor() },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());

            var damaged = AdventurerTeamBoardFingerprint.Capture(
                new[] { Actor(lifePoints: 450) },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());
            var moved = AdventurerTeamBoardFingerprint.Capture(
                new[] { Actor(cellId: 124) },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());
            var stateChanged = AdventurerTeamBoardFingerprint.Capture(
                new[] { Actor(stateId: 43) },
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());

            Assert.NotEqual(baseline, damaged);
            Assert.NotEqual(baseline, moved);
            Assert.NotEqual(baseline, stateChanged);
        }

        [Fact]
        public void TacticalBoardObjectsAreIncludedAndInputOrderIsStable()
        {
            var objects = new[]
            {
                BoardObject("Portal", id: 1, active: true, status: 1),
                BoardObject("Trap", id: 2, active: true, status: 2),
                BoardObject("Glyph", id: 3, active: true, status: 3),
                BoardObject("Bomb", id: 4, active: true, status: 2)
            };

            var empty = AdventurerTeamBoardFingerprint.Capture(
                Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                Array.Empty<AdventurerTeamBoardObjectSnapshot>());
            var forward = AdventurerTeamBoardFingerprint.Capture(
                Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                objects);
            var reverse = AdventurerTeamBoardFingerprint.Capture(
                Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                objects.Reverse());

            Assert.NotEqual(empty, forward);
            Assert.Equal(forward, reverse);
            foreach (var boardObject in objects)
            {
                Assert.NotEqual(
                    forward,
                    AdventurerTeamBoardFingerprint.Capture(
                        Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                        objects.Where(candidate => candidate != boardObject)));
            }
        }

        [Fact]
        public void PortalActivationChangesTheFingerprint()
        {
            var active = AdventurerTeamBoardFingerprint.Capture(
                Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                new[] { BoardObject("Portal", id: 1, active: true, status: 1) });
            var inactive = AdventurerTeamBoardFingerprint.Capture(
                Array.Empty<AdventurerTeamBoardActorSnapshot>(),
                new[] { BoardObject("Portal", id: 1, active: false, status: 1) });

            Assert.NotEqual(active, inactive);
        }

        private static AdventurerTeamBoardActorSnapshot Actor(
            int id = 10,
            int lifePoints = 900,
            short cellId = 123,
            int actionPoints = 12,
            int movementPoints = 6,
            int stateId = 42)
        {
            return new AdventurerTeamBoardActorSnapshot(
                id: id,
                kind: "CompanionActor",
                teamId: 0,
                alive: true,
                lifePoints: lifePoints,
                cellId: cellId,
                actionPoints: actionPoints,
                movementPoints: movementPoints,
                visibleState: 0,
                summonerId: 0,
                states: new[]
                {
                    new AdventurerTeamBoardActorStateSnapshot(stateId, disabled: false)
                });
        }

        private static AdventurerTeamBoardObjectSnapshot BoardObject(
            string kind,
            int id,
            bool active,
            int status)
        {
            return new AdventurerTeamBoardObjectSnapshot(
                kind,
                id,
                ownerId: 10,
                teamId: 0,
                cellId: (short)(100 + id),
                spellOrTemplateId: 9000 + id,
                active: active,
                status: status,
                cells: new[] { (short)(100 + id), (short)(110 + id) });
        }
    }
}
