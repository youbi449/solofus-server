using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerPrepPlacementPlannerTests
    {
        private static short Cell(int x, int y) => new MapPoint(x, y).CellId;

        [Fact]
        public void Plan_AssignsMeleeCloserToEnemyThanRanged()
        {
            var enemy = Cell(10, 10);
            var near = Cell(10, 8);
            var far = Cell(10, 2);
            var playerCell = Cell(8, 5);

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { near, far },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, playerCell, AdventurerPrepRole.Melee),
                    Companion(2, far, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 3, maxRange: 1, mp: 3),
                    Companion(3, near, AdventurerPrepRole.Ranged, preferredMin: 6, preferredMax: 10, maxRange: 8, mp: 3)
                }
            });

            Assert.Equal(near, plan.CompanionAssignments.Single(a => a.FighterId == 2).CellId);
            Assert.Equal(far, plan.CompanionAssignments.Single(a => a.FighterId == 3).CellId);
            Assert.All(plan.CompanionAssignments, a => Assert.False(a.UsedFallback));
        }

        [Fact]
        public void Plan_KeepsLockedCompanionCellAndDoesNotStealIt()
        {
            var enemy = Cell(12, 10);
            var lockedCell = Cell(10, 8);
            var freeCell = Cell(10, 2);
            var playerCell = Cell(8, 5);

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { lockedCell, freeCell },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, playerCell, AdventurerPrepRole.Melee),
                    Companion(2, lockedCell, AdventurerPrepRole.Ranged, preferredMin: 6, preferredMax: 10, maxRange: 8, mp: 3,
                        isLocked: true),
                    Companion(3, freeCell, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 3, maxRange: 1, mp: 3)
                }
            });

            Assert.Equal(lockedCell, plan.CompanionAssignments.Single(a => a.FighterId == 2).CellId);
            Assert.Equal(freeCell, plan.CompanionAssignments.Single(a => a.FighterId == 3).CellId);
        }

        [Fact]
        public void Plan_MarksFallbackWhenNoFreePlacementCellRemains()
        {
            var only = Cell(10, 5);
            var playerCell = Cell(8, 5);

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { only },
                EnemyCellIds = new[] { Cell(12, 10) },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, playerCell, AdventurerPrepRole.Melee),
                    Companion(2, only, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 3, maxRange: 1, mp: 3,
                        isLocked: true),
                    Companion(3, Cell(9, 5), AdventurerPrepRole.Ranged, preferredMin: 6, preferredMax: 10, maxRange: 8, mp: 3)
                }
            });

            var fallback = plan.CompanionAssignments.Single(a => a.FighterId == 3);
            Assert.True(fallback.UsedFallback);
            Assert.Equal(Cell(9, 5), fallback.CellId);
        }

        [Fact]
        public void Plan_ComputesPlayerSuggestionAndLowestIdSpeakerOnce()
        {
            // Valid MapPoint coords (map width 14): keep X in a safe band.
            var enemy = Cell(10, 10);
            var close = Cell(10, 9);
            var mid = Cell(10, 4);
            var freeMid = Cell(10, 5);
            var playerCell = Cell(8, 6);

            Assert.Equal(1, Dist(close, enemy));
            Assert.Equal(6, Dist(mid, enemy));
            Assert.Equal(5, Dist(freeMid, enemy));

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { close, mid, freeMid },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = false,
                Fighters = new[]
                {
                    Player(10, playerCell, AdventurerPrepRole.Ranged, preferredMin: 5, preferredMax: 8, maxRange: 8, mp: 0),
                    Companion(5, close, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 2, maxRange: 1, mp: 0),
                    Companion(2, freeMid, AdventurerPrepRole.Ranged, preferredMin: 5, preferredMax: 8, maxRange: 8, mp: 0)
                }
            });

            Assert.Equal(2, plan.SpeakerId);
            Assert.Equal(freeMid, plan.PlayerSuggestionCellId);
            Assert.DoesNotContain(plan.PlayerSuggestionCellId.Value,
                plan.CompanionAssignments.Select(a => a.CellId));
        }

        [Fact]
        public void Plan_PlayerSuggestionNeverUsesCompanionOccupiedCell()
        {
            var enemy = Cell(10, 10);
            var close = Cell(10, 9);
            var mid = Cell(10, 4);
            var playerCell = Cell(8, 6);

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { close, mid },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = false,
                Fighters = new[]
                {
                    Player(10, playerCell, AdventurerPrepRole.Ranged, preferredMin: 5, preferredMax: 8, maxRange: 8, mp: 0),
                    Companion(5, close, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 2, maxRange: 1, mp: 0),
                    Companion(2, mid, AdventurerPrepRole.Ranged, preferredMin: 5, preferredMax: 8, maxRange: 8, mp: 0)
                }
            });

            // Both placement cells are taken by companions → no free suggestion.
            Assert.Null(plan.PlayerSuggestionCellId);
            Assert.Equal(2, plan.SpeakerId);
        }

        [Fact]
        public void Plan_PlacesPandawaCloserThanEcaflipCloserThanSadida()
        {
            var enemy = Cell(10, 10);
            var close = Cell(10, 8); // dist 2
            var mid = Cell(10, 5);   // dist 5
            var far = Cell(10, 2);   // dist 8
            var playerCell = Cell(8, 6);

            Assert.Equal(2, Dist(close, enemy));
            Assert.Equal(5, Dist(mid, enemy));
            Assert.Equal(8, Dist(far, enemy));

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { close, mid, far },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, playerCell, AdventurerPrepRole.Ranged, preferredMin: 5, preferredMax: 8, maxRange: 8, mp: 0),
                    // Start everyone on far so greedy role order decides.
                    Companion(11, far, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 4, maxRange: 1, mp: 0),
                    Companion(12, far, AdventurerPrepRole.Ranged, preferredMin: 3, preferredMax: 5, maxRange: 5, mp: 0),
                    Companion(13, far, AdventurerPrepRole.RangedSupport, preferredMin: 4, preferredMax: 6, maxRange: 6, mp: 0)
                }
            });

            Assert.Equal(close, plan.CompanionAssignments.Single(a => a.FighterId == 11).CellId);
            Assert.Equal(mid, plan.CompanionAssignments.Single(a => a.FighterId == 12).CellId);
            Assert.Equal(far, plan.CompanionAssignments.Single(a => a.FighterId == 13).CellId);
        }

        [Fact]
        public void Plan_DoesNotReuseAnotherCompanionsCurrentCell()
        {
            var enemy = Cell(10, 10);
            var near = Cell(10, 9);
            var far = Cell(10, 2);
            var playerCell = Cell(8, 5);

            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { near, far },
                EnemyCellIds = new[] { enemy },
                PlayerCellId = playerCell,
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, playerCell, AdventurerPrepRole.Ranged),
                    Companion(2, near, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 2, maxRange: 1, mp: 3),
                    // Both companions start on the same cell. The second one
                    // may keep its own current cell only if the first one did
                    // not already reserve it.
                    Companion(3, near, AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 2, maxRange: 1, mp: 3)
                }
            });

            Assert.Equal(2, plan.CompanionAssignments.Count);
            Assert.Equal(
                plan.CompanionAssignments.Count,
                plan.CompanionAssignments.Select(assignment => assignment.CellId).Distinct().Count());
            Assert.Contains(plan.CompanionAssignments, assignment => assignment.CellId == near);
            Assert.Contains(plan.CompanionAssignments, assignment => assignment.CellId == far);
        }

        private static int Dist(short a, short b) =>
            (int)new MapPoint(a).ManhattanDistanceTo(new MapPoint(b));

        [Fact]
        public void Plan_SkipsSuggestionWhenAlreadySent()
        {
            var plan = new AdventurerPrepPlacementPlanner().Plan(new PrepPlacementSnapshot
            {
                PlacementCellIds = new[] { Cell(10, 5) },
                EnemyCellIds = new[] { Cell(12, 10) },
                PlayerCellId = Cell(8, 5),
                SuggestionAlreadySent = true,
                Fighters = new[]
                {
                    Player(1, Cell(8, 5), AdventurerPrepRole.Melee),
                    Companion(2, Cell(10, 5), AdventurerPrepRole.Melee, preferredMin: 1, preferredMax: 3, maxRange: 1, mp: 3)
                }
            });

            Assert.Null(plan.PlayerSuggestionCellId);
            Assert.Null(plan.SpeakerId);
        }

        private static PrepPlacementFighterSnapshot Player(
            int id,
            short cellId,
            AdventurerPrepRole role,
            int preferredMin = 1,
            int preferredMax = 3,
            int maxRange = 1,
            int mp = 3) =>
            new PrepPlacementFighterSnapshot
            {
                Id = id,
                CellId = cellId,
                Role = role,
                PreferredMinRange = preferredMin,
                PreferredMaxRange = preferredMax,
                MaxOffensiveRange = maxRange,
                MP = mp,
                IsPlayer = true,
                IsCompanion = false
            };

        private static PrepPlacementFighterSnapshot Companion(
            int id,
            short cellId,
            AdventurerPrepRole role,
            int preferredMin,
            int preferredMax,
            int maxRange,
            int mp,
            bool isLocked = false) =>
            new PrepPlacementFighterSnapshot
            {
                Id = id,
                CellId = cellId,
                Role = role,
                PreferredMinRange = preferredMin,
                PreferredMaxRange = preferredMax,
                MaxOffensiveRange = maxRange,
                MP = mp,
                IsPlayer = false,
                IsCompanion = true,
                IsLocked = isLocked
            };
    }
}
