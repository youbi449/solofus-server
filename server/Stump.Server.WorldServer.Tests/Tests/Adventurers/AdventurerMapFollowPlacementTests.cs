using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class AdventurerMapFollowPlacementTests
    {
        private const short OwnerCellId = 300;

        [Fact]
        public void Crown_NeverReturnsOwnerCell()
        {
            var reserved = new HashSet<short>();

            for (var index = 0; index < 4; index++)
            {
                var cell = AdventurerMapFollowPlacement.ResolveCrownCell(
                    OwnerCellId, index, _ => true, reserved);

                Assert.True(cell.HasValue);
                Assert.NotEqual(OwnerCellId, cell.Value);
            }
        }

        [Fact]
        public void Crown_AssignsDistinctCellsAcrossIndexesWhenFree()
        {
            var reserved = new HashSet<short>();
            var assigned = new HashSet<short>();

            for (var index = 0; index < 4; index++)
            {
                var cell = AdventurerMapFollowPlacement.ResolveCrownCell(
                    OwnerCellId, index, _ => true, reserved);

                Assert.True(cell.HasValue);
                Assert.True(assigned.Add(cell.Value));
            }
        }

        [Fact]
        public void Crown_SkipsOccupiedAndBlockedCells()
        {
            var owner = new MapPoint(OwnerCellId);
            var blocked = owner.GetNearestCellInDirection(DirectionsEnum.DIRECTION_SOUTH_EAST).CellId;
            var reserved = new HashSet<short>();

            Func<short, bool> available = id => id != blocked;

            var cell = AdventurerMapFollowPlacement.ResolveCrownCell(
                OwnerCellId, 0, available, reserved);

            Assert.True(cell.HasValue);
            Assert.NotEqual(blocked, cell.Value);
            Assert.NotEqual(OwnerCellId, cell.Value);
        }

        [Theory]
        [InlineData(DirectionsEnum.DIRECTION_EAST)]
        [InlineData(DirectionsEnum.DIRECTION_SOUTH)]
        [InlineData(DirectionsEnum.DIRECTION_WEST)]
        [InlineData(DirectionsEnum.DIRECTION_NORTH)]
        [InlineData(DirectionsEnum.DIRECTION_SOUTH_EAST)]
        public void Battalion_PlacesAlternatingLeftRightPerpendicularToFacing(DirectionsEnum facing)
        {
            var reserved = new HashSet<short>();
            var owner = new MapPoint(OwnerCellId);
            var left = AdventurerMapFollowPlacement.RotateLeft90(facing);
            var right = AdventurerMapFollowPlacement.RotateRight90(facing);

            var first = AdventurerMapFollowPlacement.ResolveBattalionCell(
                OwnerCellId, facing, 0, _ => true, reserved);
            var second = AdventurerMapFollowPlacement.ResolveBattalionCell(
                OwnerCellId, facing, 1, _ => true, reserved);
            var third = AdventurerMapFollowPlacement.ResolveBattalionCell(
                OwnerCellId, facing, 2, _ => true, reserved);

            Assert.Equal(owner.GetCellInDirection(left, 1).CellId, first);
            Assert.Equal(owner.GetCellInDirection(right, 1).CellId, second);
            Assert.Equal(owner.GetCellInDirection(left, 2).CellId, third);
        }

        [Fact]
        public void Battalion_NeverReturnsOwnerCell_EvenWhenSlotBlocked()
        {
            var owner = new MapPoint(OwnerCellId);
            var facing = DirectionsEnum.DIRECTION_EAST;
            var left = AdventurerMapFollowPlacement.RotateLeft90(facing);
            var blockedSlot = owner.GetCellInDirection(left, 1).CellId;
            var reserved = new HashSet<short>();

            Func<short, bool> available = id => id != blockedSlot;

            var cell = AdventurerMapFollowPlacement.ResolveBattalionCell(
                OwnerCellId, facing, 0, available, reserved);

            Assert.True(cell.HasValue);
            Assert.NotEqual(OwnerCellId, cell.Value);
            Assert.NotEqual(blockedSlot, cell.Value);
        }

        [Fact]
        public void Battalion_BlockedSlot_FallsBackOnSameSideWhenPossible()
        {
            var owner = new MapPoint(OwnerCellId);
            var facing = DirectionsEnum.DIRECTION_EAST;
            var left = AdventurerMapFollowPlacement.RotateLeft90(facing);
            var blockedSlot = owner.GetCellInDirection(left, 1).CellId;
            var sameSideFurther = owner.GetCellInDirection(left, 2).CellId;
            var reserved = new HashSet<short>();

            Func<short, bool> available = id => id != blockedSlot;

            var cell = AdventurerMapFollowPlacement.ResolveBattalionCell(
                OwnerCellId, facing, 0, available, reserved);

            Assert.Equal(sameSideFurther, cell);
        }
    }
}
