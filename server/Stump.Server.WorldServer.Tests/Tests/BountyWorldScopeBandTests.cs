using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyWorldScopeBandTests
    {
        private static BountySlotManager.BountySubAreaLevel Zone(int subAreaId, int level)
        {
            return new BountySlotManager.BountySubAreaLevel(subAreaId, level);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(20, 1)]
        [InlineData(21, 21)]
        [InlineData(40, 21)]
        [InlineData(41, 41)]
        [InlineData(50, 41)]
        [InlineData(60, 41)]
        [InlineData(61, 61)]
        [InlineData(200, 181)]
        [InlineData(250, 181)]
        [InlineData(0, 1)]
        [InlineData(-5, 1)]
        public void ResolveBountyLevelBracketMin_UsesTwentyLevelBrackets(int level, int expected)
        {
            Assert.Equal(expected, BountySlotManager.ResolveBountyLevelBracketMin(level));
        }

        [Fact]
        public void ResolveEligibleBountyZoneLevel_AlwaysAssumesFullTeam()
        {
            Assert.Equal(100, BountySlotManager.ResolveEligibleBountyZoneLevel(50, 0));
            Assert.Equal(200, BountySlotManager.ResolveEligibleBountyZoneLevel(150, 4));
        }

        [Fact]
        public void FilterWorldScopeBand_FloorExcludesTrivialZones()
        {
            var candidates = new[]
            {
                Zone(101, 5),
                Zone(102, 25),
                Zone(103, 45),
                Zone(104, 70),
                Zone(105, 90)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 50, maxEligibleLevel: 100);

            Assert.Equal(new[] { 103, 104, 105 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_CeilingCapsAboveTeamEligibleLevel()
        {
            var candidates = new[]
            {
                Zone(101, 5),
                Zone(102, 25),
                Zone(103, 45),
                Zone(104, 55),
                Zone(105, 70),
                Zone(106, 90)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 50, maxEligibleLevel: 60);

            Assert.Equal(new[] { 103, 104 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_IncludesExactBracketAndCeilingEdges()
        {
            var candidates = new[]
            {
                Zone(101, 41),
                Zone(102, 60),
                Zone(103, 61),
                Zone(104, 100),
                Zone(105, 101)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 50, maxEligibleLevel: 100);

            Assert.Equal(new[] { 101, 102, 103, 104 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_LevelOneCharacterSeesOnlyItsBracket()
        {
            var candidates = new[]
            {
                Zone(101, 1),
                Zone(102, 2),
                Zone(103, 3),
                Zone(104, 25)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 1, maxEligibleLevel: 2);

            Assert.Equal(new[] { 101, 102 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_WithoutEligibleLevel_DefaultsToPlayerBracket()
        {
            var candidates = new[]
            {
                Zone(101, 45),
                Zone(102, 60),
                Zone(103, 61),
                Zone(104, 90)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 50, maxEligibleLevel: 0);

            Assert.Equal(new[] { 101, 102 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_EmptyBand_FallsBackOneBracketDown()
        {
            var candidates = new[]
            {
                Zone(101, 170)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 190, maxEligibleLevel: 200);

            Assert.Equal(new[] { 101 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_FallbackDisabled_LeavesBandEmpty()
        {
            var candidates = new[]
            {
                Zone(101, 170)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 190, maxEligibleLevel: 200, maxDownwardBrackets: 0);

            Assert.Empty(filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_FallbackStopsAtFirstNonEmptyBracket()
        {
            var candidates = new[]
            {
                Zone(101, 150),
                Zone(102, 170)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 190, maxEligibleLevel: 200);

            Assert.Equal(new[] { 102 }, filtered);
        }

        [Fact]
        public void FilterWorldScopeBand_NullOrEmptyCandidates_ReturnsEmpty()
        {
            Assert.Empty(BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                null, characterLevel: 50, maxEligibleLevel: 100));
            Assert.Empty(BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                new BountySlotManager.BountySubAreaLevel[0], characterLevel: 50, maxEligibleLevel: 100));
        }

        [Fact]
        public void FilterWorldScopeBand_IgnoresInvalidSubAreaIdsAndClampsLevels()
        {
            var candidates = new[]
            {
                Zone(0, 50),
                Zone(102, -3),
                Zone(103, 50)
            };

            var filtered = BountySlotManager.FilterSubAreaIdsInWorldScopeBand(
                candidates, characterLevel: 50, maxEligibleLevel: 100);

            // Zone 102 has invalid level data: clamped to 1, which falls below the
            // player's bracket floor, so it is correctly excluded.
            Assert.Equal(new[] { 103 }, filtered);
        }
    }
}
