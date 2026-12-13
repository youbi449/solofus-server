using System.Linq;
using Xunit;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    /// <summary>
    /// Pure tests for the Eliotrope chain blueprint. Cell coordinates come
    /// from the real grid (InitializeStaticGrid): 120=(12,4), 130=(9,0),
    /// 165=(17,6), 210=(8,-7), 280=(10,-10). Manhattan distances used by the
    /// cases: 120→210=15, 130→210=8, 280→210=5, 165→210=22, 120→130=7,
    /// 130→280=11, 120→280=16.
    /// </summary>
    public sealed class EliotropeChainBlueprintTests
    {
        [Fact]
        public void GeometricFacts_CellCoordinatesMatchTheRealGrid()
        {
            Assert.Equal(12, new MapPoint(120).X);
            Assert.Equal(4, new MapPoint(120).Y);
            Assert.Equal(9, new MapPoint(130).X);
            Assert.Equal(0, new MapPoint(130).Y);
            Assert.Equal(8, new MapPoint(210).X);
            Assert.Equal(-7, new MapPoint(210).Y);
        }

        [Fact]
        public void PrefixStability_TwoCellsIsAlwaysStable()
        {
            Assert.True(EliotropeChainBlueprint.IsPrefixStable(new[] { (short)120, (short)210 }, 2));
            Assert.True(EliotropeChainBlueprint.IsPrefixStable(new[] { (short)210, (short)120 }, 2));
        }

        [Fact]
        public void PrefixStability_AppendTowardTheTargetKeepsTheAnchorFirst()
        {
            // 120(12,4) -> 130(9,0) -> 280(10,-10), target 210(8,-7).
            // From 120 the nearest is 130 (7) before 280 (16); from 130 the
            // nearest remaining is 280 (11). Every prefix walks in order.
            var chain = new[] { (short)120, (short)130, (short)280 };
            Assert.True(EliotropeChainBlueprint.IsPrefixStable(chain, 2), "prefix 2");
            Assert.True(EliotropeChainBlueprint.IsPrefixStable(chain, 3), "prefix 3");
        }

        [Fact]
        public void PrefixStability_AnchorAdjacentCellAppendedLastBreaksTheChain()
        {
            // 130(9,0) is adjacent to the anchor 120: appending it after 280
            // makes the greedy walk from 120 visit 130 first, not 280.
            var chain = new[] { (short)120, (short)280, (short)130 };
            Assert.False(EliotropeChainBlueprint.IsPrefixStable(chain, 3));
        }

        [Fact]
        public void EnumerateChainAppends_OnlyKeepsCellsCloserToTheTargetAndStable()
        {
            // Chain 120(12,4) -> 130(9,0), target 210(8,-7): the end is 8
            // cells away. 280 is 5 away and stable; 165 is 22 away (backward);
            // 120 is already in the chain.
            var appends = EliotropeChainBlueprint
                .EnumerateChainAppends(
                    new[] { (short)120, (short)130 },
                    new[] { (short)280, (short)165, (short)120 },
                    210)
                .ToArray();

            Assert.Contains((short)280, appends);
            Assert.DoesNotContain((short)165, appends);
            Assert.DoesNotContain((short)120, appends);
        }

        [Fact]
        public void EnumerateChainAppends_StopsAtMaxChainLength()
        {
            var full = new short[] { 1, 2, 3, 4 };
            var appends = EliotropeChainBlueprint
                .EnumerateChainAppends(
                    full,
                    new short[] { 500, 600 },
                    600)
                .ToArray();

            Assert.Empty(appends);
        }

        [Fact]
        public void OrderAnchors_PrefersFarFromTarget()
        {
            // Target 210(8,-7): 165 is 22 away, 120 is 15, 280 is 5. The
            // anchor must be the farthest cell, never the target-side one.
            var ordered = EliotropeChainBlueprint
                .OrderAnchors(
                    new[] { (short)120, (short)165, (short)280 },
                    casterCellId: 120,
                    targetCellId: 210)
                .ToArray();

            Assert.Equal(3, ordered.Length);
            Assert.Equal((short)165, ordered[0]);
            Assert.Equal((short)280, ordered[2]);
        }

        [Fact]
        public void ScoreChainProgress_PrefersChainCloserToTheTarget()
        {
            // [165,210] contains the target cell (distance 0); [120,165] is
            // 15 away at best.
            var near = EliotropeChainBlueprint.ScoreChainProgress(new[] { (short)165, (short)210 }, 210);
            var far = EliotropeChainBlueprint.ScoreChainProgress(new[] { (short)120, (short)165 }, 210);

            Assert.True(near > far);
        }

        [Fact]
        public void ShouldLockChainAgainstSpiral_RequiresTwoPlacementTurnsOnAFullNetwork()
        {
            Assert.True(EliotropeChainBlueprint.ShouldLockChainAgainstSpiral(
                lastTurnPlacedWithoutRoutedDamage: true,
                turnBeforePlacedWithoutRoutedDamage: true,
                isAtServerLimit: true));

            // Opening builds (network still growing) are exempt.
            Assert.False(EliotropeChainBlueprint.ShouldLockChainAgainstSpiral(
                lastTurnPlacedWithoutRoutedDamage: true,
                turnBeforePlacedWithoutRoutedDamage: true,
                isAtServerLimit: false));

            Assert.False(EliotropeChainBlueprint.ShouldLockChainAgainstSpiral(
                lastTurnPlacedWithoutRoutedDamage: true,
                turnBeforePlacedWithoutRoutedDamage: false,
                isAtServerLimit: true));

            Assert.False(EliotropeChainBlueprint.ShouldLockChainAgainstSpiral(
                lastTurnPlacedWithoutRoutedDamage: false,
                turnBeforePlacedWithoutRoutedDamage: true,
                isAtServerLimit: true));
        }
    }
}
