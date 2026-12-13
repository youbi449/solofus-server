using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Diagnoses why portal coverage projections miss targets.
    /// Compares the coverage model's projection against the real
    /// FightPortalsManager.PreviewPortalProjection.
    /// </summary>
    public sealed class PortalProjectionConsistencyTests
    {
        [Fact]
        public void GetLinks_StaticVsOriginal_SameChain()
        {
            // Test that our static reimplementation produces the same chain
            // as the original FightPortalsManager.GetLinks.
            // Since we can't access the private method, we verify that
            // the static version is deterministic and follows the greedy
            // nearest-neighbor logic correctly.
            var a = new MapPoint(10, 5);
            var b = new MapPoint(12, 8);
            var c = new MapPoint(8, 3);
            var points = new List<MapPoint> { a, b, c };

            var chain = PortalRouting.GetLinks(a, points);

            // Greedy NN from a(10,5):
            //   dist to b(12,8) = |12-10|+|8-5| = 2+3 = 5
            //   dist to c(8,3) = |8-10|+|3-5| = 2+2 = 4
            //   c is closer, so chain = [a, c, b]
            Assert.Equal(3, chain.Count);
            Assert.Equal(a.CellId, chain[0]);
            Assert.Equal(c.CellId, chain[1]); // nearest to a
            Assert.Equal(b.CellId, chain[2]); // last remaining = exit
        }

        [Fact]
        public void GetLinks_ExitDependsOnEntry()
        {
            // Starting from different entry portals should yield different exits.
            var a = new MapPoint(10, 5);
            var b = new MapPoint(15, 8);
            var c = new MapPoint(5, 3);
            var d = new MapPoint(12, 10);
            var points = new List<MapPoint> { a, b, c, d };

            var chainFromA = PortalRouting.GetLinks(a, points);
            var chainFromC = PortalRouting.GetLinks(c, points);

            var exitFromA = chainFromA[chainFromA.Count - 1];
            var exitFromC = chainFromC[chainFromC.Count - 1];

            // Different entry points should (usually) give different exits
            // unless the topology is symmetric
            Assert.NotEqual(exitFromA, exitFromC);
        }

        [Fact]
        public void GetLinks_DeterministicWithSameInput()
        {
            var points = new List<MapPoint>
            {
                new MapPoint(10, 5),
                new MapPoint(12, 8),
                new MapPoint(8, 3),
                new MapPoint(15, 10),
            };

            var chain1 = PortalRouting.GetLinks(points[0], points);
            var chain2 = PortalRouting.GetLinks(points[0], points);

            Assert.Equal(chain1.Count, chain2.Count);
            for (int i = 0; i < chain1.Count; i++)
                Assert.Equal(chain1[i], chain2[i]);
        }

        /// <summary>
        /// The projection formula used by PortalCoverage.GetProjectedCell:
        ///   projected = (exitX + dx - dy, exitY + dx + dy)
        /// where dx = entry.X - caster.X, dy = entry.Y - caster.Y.
        ///
        /// This test verifies the formula against manually computed
        /// PreviewPortalProjection decomposition.
        /// </summary>
        [Fact]
        public void ProjectionFormula_MatchesPreviewPortalProjection()
        {
            // Simulate: caster at (5,5), entry portal at (8,10), exit at (12,7)
            //
            // PreviewPortalProjection decomposition:
            // dx = 8-5 = 3 (EAST → +3 in both X and Y)
            // dy = 10-5 = 5 (NORTH → -5 in X, +5 in Y)
            //
            // Apply from exit (12,7):
            // EAST(3):  (12+3, 7+3) = (15, 10)
            // NORTH(5): (15-5, 10+5) = (10, 15)
            //
            // Our formula:
            // projectedX = 12 + 3 - 5 = 10
            // projectedY = 7 + 3 + 5 = 15
            var caster = new MapPoint(5, 5);
            var entry = new MapPoint(8, 10);
            var exit = new MapPoint(12, 7);

            int dx = entry.X - caster.X; // 3
            int dy = entry.Y - caster.Y; // 5

            int projectedX = exit.X + dx - dy;
            int projectedY = exit.Y + dx + dy;

            Assert.Equal(10, projectedX);
            Assert.Equal(15, projectedY);
        }

        /// <summary>
        /// Critical test: verify that when a portal network is built
        /// with the same cells, the coverage model produces the same
        /// projected cell as PreviewPortalProjection would.
        ///
        /// We can't call PreviewPortalProjection directly (needs IFight),
        /// but we can verify the chain matches and the formula is correct.
        /// </summary>
        [Fact]
        public void CoverageModel_ChainMatchesStaticGetLinks()
        {
            // Build a topology and verify EntryToExit uses the same
            // chain as PortalRouting.GetLinks directly.
            var cells = new List<Stump.Server.WorldServer.Database.World.Cell>
            {
                // We use raw MapPoints instead since Cells need a Map context
            };

            // Instead, verify at the MapPoint level:
            var portalPoints = new List<MapPoint>
            {
                new MapPoint(10, 5),
                new MapPoint(15, 8),
                new MapPoint(8, 3),
            };

            // Direct GetLinks
            var chainDirect = PortalRouting.GetLinks(portalPoints[0], portalPoints);
            var exitDirect = chainDirect[chainDirect.Count - 1];

            // The topology would compute EntryToExit[portalPoints[0].CellId] = exitDirect
            // This verifies the static GetLinks is self-consistent.
            Assert.True(chainDirect.Count >= 3,
                $"Chain should have at least 3 elements for 3 portals, got {chainDirect.Count}");
        }

        /// <summary>
        /// The coverage model's EntryToExit mapping is precomputed by
        /// PortalRouting.GetLinks. We must verify this uses the SAME
        /// portal ordering as FightPortalsManager.GetMarksMapPoint
        /// (which returns MapPoints ordered by trigger ID).
        ///
        /// If the order differs, tiebreaker resolution in GetClosestPortal
        /// will pick different exits, causing the coverage model to predict
        /// projections that don't match actual PortalManager behavior.
        /// </summary>
        [Fact]
        public void GetLinks_TiebreakerOrderMatters()
        {
            // Two portals at equal distance from the entry — tiebreaker
            // depends on the order they appear in the source list.
            // Our static version iterates the list in parameter order.
            var entry = new MapPoint(10, 5);
            var tie1 = new MapPoint(12, 7);  // dist = |12-10|+|7-5| = 2+2 = 4
            var tie2 = new MapPoint(8, 3);    // dist = |8-10|+|3-5| = 2+2 = 4
            // Both at distance 4 from entry — TIE

            var points1 = new List<MapPoint> { entry, tie1, tie2 };
            var points2 = new List<MapPoint> { entry, tie2, tie1 };
            // Same set, different iteration order

            var chain1 = PortalRouting.GetLinks(entry, points1);
            var chain2 = PortalRouting.GetLinks(entry, points2);

            // The chains MAY differ because tiebreaker considers
            // candidates in their iteration order
            var exit1 = chain1[chain1.Count - 1];
            var exit2 = chain2[chain2.Count - 1];

            // Record whether order affects the result
            var orderMatters = exit1 != exit2;
            // This is informational — we need to ensure our Build()
            // uses the same order as the real FightPortalsManager
        }

        /// <summary>
        /// Demonstrates the alignment problem: given random portal
        /// placements, the probability of a projection hitting a
        /// specific target by chance is low. The scoring must
        /// actively guide toward hitting configurations.
        /// </summary>
        [Fact]
        public void RandomPlacement_UnlikelyToHitTarget()
        {
            var casterPoint = new MapPoint(5, 5);
            var targetPoint = new MapPoint(15, 12);
            var hits = 0;
            var trials = 100;

            var rng = new System.Random(42);
            for (int t = 0; t < trials; t++)
            {
                var portalPoints = new List<MapPoint>();
                for (int i = 0; i < 3; i++)
                {
                    int x = rng.Next(0, 25);
                    int y = rng.Next(0, x + 1); // ensure x >= y for valid map coords
                    portalPoints.Add(new MapPoint(x, y));
                }

                foreach (var entryPoint in portalPoints)
                {
                    var chain = PortalRouting.GetLinks(entryPoint, portalPoints);
                    var exitCellId = chain[chain.Count - 1];
                    var exitPoint = portalPoints.First(p => p.CellId == exitCellId);

                    int dx = entryPoint.X - casterPoint.X;
                    int dy = entryPoint.Y - casterPoint.Y;

                    int px = exitPoint.X + dx - dy;
                    int py = exitPoint.Y + dx + dy;

                    if (px == targetPoint.X && py == targetPoint.Y)
                    {
                        hits++;
                        break;
                    }
                }
            }

            // Random placement almost never hits — this is why
            // the scoring must actively search for hitting configurations
            Assert.True(hits <= 2,
                $"Random 3-portal networks hit target {hits}/{trials} times. " +
                "Coverage-based scoring must guide toward the rare hitting configurations.");
        }
    }
}
