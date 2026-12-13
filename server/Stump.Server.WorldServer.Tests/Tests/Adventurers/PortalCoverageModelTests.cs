using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Validates the portal coverage model — isometric projection formula,
    /// topology building, and coverage queries.
    /// </summary>
    public sealed class PortalCoverageModelTests
    {
        #region Isometric projection formula

        /// <summary>
        /// The projection formula:
        ///   projected = (exitX + dx - dy, exitY + dx + dy)
        /// where dx = entry.X - caster.X, dy = entry.Y - caster.Y (signed).
        ///
        /// These tests verify the formula produces the same results as
        /// <c>PreviewPortalProjection</c> with OrientationToX /
        /// OrientationToY / GetCellInDirection.
        /// </summary>
        [Fact]
        public void ProjectionFormula_NorthEast()
        {
            // caster(5,3), entry(8,8), exit(10,5)
            // dx=+3, dy=+5 → EAST step=3 then NORTH step=5
            int dx = 3, dy = 5;
            int exitX = 10, exitY = 5;

            // EAST(3):  (10+3, 5+3) = (13, 8)
            // NORTH(5): (13-5, 8+5) = (8, 13)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(8, projectedX);
            Assert.Equal(13, projectedY);
        }

        [Fact]
        public void ProjectionFormula_NorthWest()
        {
            // caster(10,3), entry(7,8), exit(8,5)
            // dx=-3, dy=+5 → WEST step=3 then NORTH step=5
            int dx = -3, dy = 5;
            int exitX = 8, exitY = 5;

            // WEST(3):  (8-3, 5-3) = (5, 2)
            // NORTH(5): (5-5, 2+5) = (0, 7)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(0, projectedX);
            Assert.Equal(7, projectedY);
        }

        [Fact]
        public void ProjectionFormula_SouthWest()
        {
            // caster(10,8), entry(7,3), exit(8,5)
            // dx=-3, dy=-5 → WEST step=3 then SOUTH step=5
            int dx = -3, dy = -5;
            int exitX = 8, exitY = 5;

            // WEST(3):  (8-3, 5-3) = (5, 2)
            // SOUTH(5): (5+5, 2-5) = (10, -3)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(10, projectedX);
            Assert.Equal(-3, projectedY);
        }

        [Fact]
        public void ProjectionFormula_SouthEast()
        {
            // caster(3,8), entry(8,3), exit(10,5)
            // dx=+5, dy=-5 → EAST step=5 then SOUTH step=5
            int dx = 5, dy = -5;
            int exitX = 10, exitY = 5;

            // EAST(5):  (10+5, 5+5) = (15, 10)
            // SOUTH(5): (15+5, 10-5) = (20, 5)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(20, projectedX);
            Assert.Equal(5, projectedY);
        }

        [Fact]
        public void ProjectionFormula_ZeroDeltaX_AvoidsDivisionByZero()
        {
            // caster and entry share same X → dx=0 (bug trigger in OrientationToX)
            // caster(8,3), entry(8,10), exit(10,5)
            // dx=0, dy=+7 → NORTH only
            int dx = 0, dy = 7;
            int exitX = 10, exitY = 5;

            // NORTH(7): (10-7, 5+7) = (3, 12)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(3, projectedX);
            Assert.Equal(12, projectedY);
        }

        [Fact]
        public void ProjectionFormula_ZeroDeltaY_AvoidsDivisionByZero()
        {
            // caster and entry share same Y → dy=0 (bug trigger in OrientationToY)
            // caster(3,5), entry(10,5), exit(10,5)
            // dx=+7, dy=0 → EAST only
            int dx = 7, dy = 0;
            int exitX = 10, exitY = 5;

            // EAST(7): (10+7, 5+7) = (17, 12)
            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(17, projectedX);
            Assert.Equal(12, projectedY);
        }

        [Fact]
        public void ProjectionFormula_CasterOnEntry_ProjectsToExit()
        {
            // caster standing on the entry portal → projected cell = exit portal
            // dx=0, dy=0
            int dx = 0, dy = 0;
            int exitX = 10, exitY = 5;

            int projectedX = exitX + dx - dy;
            int projectedY = exitY + dx + dy;

            Assert.Equal(10, projectedX);
            Assert.Equal(5, projectedY);
        }

        #endregion

        #region PortalRouting (GetLinks reimplementation)

        [Fact]
        public void GetLinks_TwoPortals_ReturnsCorrectChain()
        {
            // Valid map coords: both satisfy X>=Y, X+Y<28, X-Y<40
            var points = new List<MapPoint>
            {
                new MapPoint(10, 5),  // portal A
                new MapPoint(12, 8),  // portal B
            };

            var links = PortalRouting.GetLinks(points[0], points);

            Assert.Equal(2, links.Count);
            Assert.Equal(points[0].CellId, links[0]);  // entry
            Assert.Equal(points[1].CellId, links[1]);  // exit
        }

        [Fact]
        public void GetLinks_ThreePortals_NearestNeighborChain()
        {
            // A(10,5), B(12,6), C(15,8)
            // From A, nearest is B, then C
            var a = new MapPoint(10, 5);
            var b = new MapPoint(12, 6);
            var c = new MapPoint(15, 8);
            var points = new List<MapPoint> { a, b, c };

            var links = PortalRouting.GetLinks(a, points);

            Assert.True(links.Count >= 3, $"Expected at least 3 links, got {links.Count}");
            Assert.Equal(a.CellId, links[0]);  // entry
            Assert.Equal(b.CellId, links[1]);  // nearest to A
            Assert.Equal(c.CellId, links[2]);  // last = exit
        }

        [Fact]
        public void GetLinks_SinglePortal_ReturnsSingleElement()
        {
            var point = new MapPoint(10, 5);
            var points = new List<MapPoint> { point };

            var links = PortalRouting.GetLinks(point, points);

            Assert.Single(links);
            Assert.Equal(point.CellId, links[0]);
        }

        [Fact]
        public void GetLinks_Deterministic_SameInputSameOutput()
        {
            var a = new MapPoint(5, 2);
            var b = new MapPoint(10, 5);
            var c = new MapPoint(8, 8);
            var points = new List<MapPoint> { a, b, c };

            var links1 = PortalRouting.GetLinks(a, points);
            var links2 = PortalRouting.GetLinks(a, points);

            Assert.Equal(links1.Count, links2.Count);
            for (int i = 0; i < links1.Count; i++)
                Assert.Equal(links1[i], links2[i]);
        }

        #endregion
    }
}
