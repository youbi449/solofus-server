using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class RoublardTacticalEvaluatorTests
    {
        [Fact]
        public void T10_RealExplosionEstimateIsNotLethalAt528Hp()
        {
            var estimate = RoublardExplosionDamageRules.Calculate(
                new[]
                {
                    new RoublardExplosionEffectDamage(12, 13, true),
                    new RoublardExplosionEffectDamage(12, 13, false)
                },
                comboEfficiency: 6.4d,
                elementalStat: 200,
                damageBonusPercent: 0,
                flatDamageBonus: 2,
                zoneEfficiency: 1d,
                percentResistance: 5,
                fixedResistance: 0,
                criticalReduction: 0,
                receivedDamagePercent: 0d);

            Assert.Equal(1, estimate.ApplicableEffectCount);
            Assert.Equal(218, estimate.Minimum);
            Assert.Equal(238, estimate.Maximum);
            Assert.True(estimate.Maximum < 528);
        }

        [Fact]
        public void Detonation_IsLethalOnlyWhenMinimumDamageIsEnough()
        {
            var bomb = Bomb(1, 4, 329);
            bomb.ComboBonusPercent = 50;
            var enemy = Actor(30, AdjacentCell(bomb.CellId), 150);
            enemy.ExplosionDamageByBombId = new Dictionary<double, RoublardExplosionDamageProfile>
            {
                [bomb.Id] = DamageProfile(99, 220)
            };

            var uncertain = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { bomb },
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = bomb.Id
                });

            Assert.False(uncertain.Accepted);
            Assert.False(uncertain.IsLethal);
            Assert.Equal(148, uncertain.MinimumEstimatedDamage);

            enemy.ExplosionDamageByBombId[bomb.Id] = DamageProfile(100, 220);
            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { bomb },
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = bomb.Id
                });

            Assert.True(evaluation.Accepted);
            Assert.True(evaluation.IsLethal);
            Assert.Equal(150, evaluation.MinimumEstimatedDamage);
            Assert.Equal(new[] { enemy.Id }, evaluation.ThreatenedEnemyIds);
        }

        [Fact]
        public void Detonation_DoesNotThreatenEnemyRejectedByExplosionEffectMask()
        {
            var bomb = Bomb(1, 4, 329);
            var enemy = Actor(30, AdjacentCell(bomb.CellId), 1);
            enemy.ExplosionDamageByBombId = new Dictionary<double, RoublardExplosionDamageProfile>
            {
                [bomb.Id] = new RoublardExplosionDamageProfile
                {
                    Effects = new[] { new RoublardExplosionEffectDamage(100, 100, false) },
                    ZoneEfficiency = 1d
                }
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { bomb },
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = bomb.Id
                });

            Assert.False(evaluation.Accepted);
            Assert.Empty(evaluation.ThreatenedEnemyIds);
            Assert.Equal(0, evaluation.MinimumEstimatedDamage);
        }

        [Fact]
        public void FullBombReactionIsUsedWhenItsMinimumDamageBeatsTheDirectTurn()
        {
            var bombs = new[]
            {
                Bomb(1, 4, 329),
                Bomb(2, 4, 330),
                Bomb(3, 4, 331)
            };
            var enemy = Actor(30, 330, 1000);
            enemy.EstimatedDamageByBombId = bombs.ToDictionary(bomb => bomb.Id, bomb => 100);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = bombs,
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1,
                    BestDirectTurnDamage = 50
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.False(evaluation.IsLethal);
            Assert.Equal("bomb wall reaction beats direct fallback", evaluation.Reason);
        }

        [Fact]
        public void TwoBombWallIsUsedWhenItsMinimumDamageBeatsTheDirectTurn()
        {
            var bombs = new[]
            {
                Bomb(1, 4, 329),
                Bomb(2, 4, 330)
            };
            var enemy = Actor(30, 330, 1000);
            enemy.EstimatedDamageByBombId = bombs.ToDictionary(bomb => bomb.Id, bomb => 100);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = bombs,
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1,
                    BestDirectTurnDamage = 50
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.False(evaluation.IsLethal);
            Assert.Equal("bomb wall reaction beats direct fallback", evaluation.Reason);
        }

        [Fact]
        public void Detonation_WithoutGlyphIsRejectedWhenTheWallIsStillWorthKeeping()
        {
            var bombs = new[]
            {
                Bomb(1, 4, 329),
                Bomb(2, 4, 330)
            };
            var enemy = Actor(30, 330, 1000);
            enemy.EstimatedDamageByBombId = bombs.ToDictionary(bomb => bomb.Id, bomb => 100);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = bombs,
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1,
                    BestDirectTurnDamage = RoublardBombAdvisor.PreservedWallDetonationBar
                });

            Assert.False(evaluation.Accepted, evaluation.Reason);
            Assert.Equal("selected bomb reaction is not lethal", evaluation.Reason);
        }

        [Theory]
        [InlineData(3, 1, false, false, 0, 0, true)]
        [InlineData(2, 1, false, false, 0, 0, false)]
        [InlineData(3, 2, false, false, 0, 0, false)]
        [InlineData(3, 1, true, false, 0, 0, false)]
        [InlineData(3, 1, false, true, 0, 0, false)]
        [InlineData(3, 1, false, false, 1, 0, true)]
        [InlineData(3, 1, false, false, 2, 0, true)]
        [InlineData(3, 1, false, false, 0, 1, false)]
        public void StaleBombRecoveryRecyclesASafeIsolatedBombAtCap(
            int activeBombs,
            int reactionBombCount,
            bool selectedBombBuildsWall,
            bool protectedActorAtRisk,
            int threatenedEnemyCount,
            int reachableDirectTurnDamage,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardBombAdvisor.ShouldRecycleStaleBomb(
                    activeBombs,
                    reactionBombCount,
                    selectedBombBuildsWall,
                    protectedActorAtRisk,
                    threatenedEnemyCount,
                    reachableDirectTurnDamage));
        }

        [Fact]
        public void ShortWallGlyphCellIsAlsoADetonationCell()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var bombs = new[]
            {
                Bomb(1, 4, origin.CellId),
                Bomb(2, 4, far.CellId)
            };
            var wallCells = new HashSet<short> { wall.CellId };

            Assert.True(RoublardTacticalEvaluator.IsGlyphAndDetonationCell(wall.CellId, wallCells, bombs));
        }

        [Fact]
        public void LongWallMiddleCellIsGlyphOnly()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(6, out origin, out far, out wall));
            var bombs = new[]
            {
                Bomb(1, 4, origin.CellId),
                Bomb(2, 4, far.CellId)
            };
            var between = origin.GetCellsOnLineBetween(far);
            var middle = between[between.Length / 2];
            var wallCells = new HashSet<short>(between.Select(point => point.CellId));

            Assert.False(RoublardTacticalEvaluator.IsGlyphAndDetonationCell(middle.CellId, wallCells, bombs));
            Assert.True(RoublardTacticalEvaluator.IsGlyphAndDetonationCell(between[0].CellId, wallCells, bombs));
        }

        [Fact]
        public void Detonation_OnGlyphAndBlastIsAcceptedEvenWhenWeakerThanDirect()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var bombs = new[]
            {
                Bomb(1, 4, origin.CellId),
                Bomb(2, 4, far.CellId)
            };
            var enemy = Actor(30, wall.CellId, 5000);
            enemy.EstimatedDamageByBombId = bombs.ToDictionary(bomb => bomb.Id, bomb => 80);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = bombs,
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1,
                    BestDirectTurnDamage = 900
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.Equal("wall glyph detonation payoff", evaluation.Reason);
        }

        [Theory]
        [InlineData("enemy_into_wall", true, 3000)]
        [InlineData("enemy_into_wall", false, 2000)]
        [InlineData("wall_into_enemy", true, 2800)]
        [InlineData("wall_approaches_enemy", false, 1000)]
        public void WallControlPrefersAGlyphDetonationLanding(string reason, bool dualHit, int expected)
        {
            Assert.Equal(expected, RoublardTacticalEvaluator.ScoreWallControlPlan(reason, dualHit));
        }

        [Theory]
        [InlineData(2, 400)]
        [InlineData(1, 300)]
        [InlineData(3, 200)]
        [InlineData(9, 0)]
        public void FirstBombPrefersACellTwoStepsFromTheEnemy(int distance, int expected)
        {
            Assert.Equal(expected, RoublardTacticalEvaluator.ScoreFirstBombGlyphAnchor(distance));
        }

        [Fact]
        public void WallControl_RejectsAnImmediateWallThroughAnAlly()
        {
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    Bomb(1, 4, 300),
                    Bomb(2, 4, 314)
                },
                ProtectedActors = new[]
                {
                    Actor(20, 370)
                }
            };
            var proposal = new RoublardTacticalProposal
            {
                Kind = RoublardTacticalActionKind.WallControl,
                ProjectedBombs = new[]
                {
                    Bomb(1, 4, 329),
                    Bomb(2, 4, 410)
                }
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(snapshot, proposal);

            Assert.False(evaluation.Accepted);
            Assert.True(evaluation.ProtectedActorAtRisk);
            Assert.Contains((short)370, evaluation.ProjectedWallCellIds);
            Assert.Equal("projected bomb network risks self or ally", evaluation.Reason);
        }

        [Fact]
        public void SameBombTypeWithDifferentRuntimeTemplatesDoesNotShareWallOrReaction()
        {
            var firstBomb = Bomb(1, 3112, 329, 9001);
            var otherGrade = Bomb(2, 3112, 410, 9003);
            var enemy = Actor(30, AdjacentCell(firstBomb.CellId), 200);
            enemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [1] = 100,
                [2] = 100
            };
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[] { firstBomb, otherGrade },
                Enemies = new[] { enemy }
            };

            var wallEvaluation = RoublardTacticalEvaluator.Evaluate(
                snapshot,
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.WallControl,
                    ProjectedBombs = new[] { firstBomb, otherGrade }
                });
            var detonationEvaluation = RoublardTacticalEvaluator.Evaluate(
                snapshot,
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = firstBomb.Id
                });

            Assert.Empty(wallEvaluation.ProjectedWallCellIds);
            Assert.Equal(new[] { 1d }, detonationEvaluation.ReactionBombIds);
            Assert.Equal(100, detonationEvaluation.EstimatedDamage);
        }

        [Fact]
        public void WallControl_RejectsBotteWhenItDestroysTheLastRealWall()
        {
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    Bomb(1, 3112, 371, 9003),
                    Bomb(2, 3112, 330, 9001),
                    Bomb(3, 3112, 290, 9001)
                }
            };
            var proposal = new RoublardTacticalProposal
            {
                Kind = RoublardTacticalActionKind.WallControl,
                ProjectedBombs = new[]
                {
                    Bomb(1, 3112, 371, 9003),
                    Bomb(2, 3112, 301, 9001),
                    Bomb(3, 3112, 290, 9001)
                }
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(snapshot, proposal);

            Assert.False(evaluation.Accepted);
            Assert.Empty(evaluation.ProjectedWallCellIds);
            Assert.Equal("wall control destroys the last current wall", evaluation.Reason);
        }

        [Fact]
        public void Detonation_UsesOnlyTheSelectedBombReactionNetwork()
        {
            var targetBombCell = (short)329;
            var unrelatedBombCell = (short)500;
            var targetEnemy = Actor(30, AdjacentCell(targetBombCell), 500);
            targetEnemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [1] = 100
            };
            var weakUnrelatedEnemy = Actor(31, AdjacentCell(unrelatedBombCell), 50);
            weakUnrelatedEnemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [2] = 100
            };
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    Bomb(1, 4, targetBombCell),
                    Bomb(2, 4, unrelatedBombCell)
                },
                Enemies = new[] { targetEnemy, weakUnrelatedEnemy }
            };
            var proposal = new RoublardTacticalProposal
            {
                Kind = RoublardTacticalActionKind.Detonation,
                TargetBombId = 1
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(snapshot, proposal);

            Assert.False(evaluation.Accepted);
            Assert.Equal(new[] { 1d }, evaluation.ReactionBombIds);
            Assert.Equal(100, evaluation.EstimatedDamage);
            Assert.Equal("selected bomb reaction is not lethal", evaluation.Reason);
        }

        [Fact]
        public void Detonation_IgnoresAnAllyNearAnUnrelatedBomb()
        {
            var targetBombCell = (short)329;
            var unrelatedBombCell = (short)500;
            var enemy = Actor(30, AdjacentCell(targetBombCell), 50);
            enemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [1] = 100
            };
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    Bomb(1, 4, targetBombCell),
                    Bomb(2, 4, unrelatedBombCell)
                },
                Enemies = new[] { enemy },
                ProtectedActors = new[]
                {
                    Actor(20, AdjacentCell(unrelatedBombCell))
                }
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                snapshot,
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1
                });

            Assert.True(evaluation.Accepted);
            Assert.False(evaluation.ProtectedActorAtRisk);
            Assert.Equal(new[] { 1d }, evaluation.ReactionBombIds);
            Assert.Equal("detonation lethal", evaluation.Reason);
        }

        [Fact]
        public void Detonation_UsesTheSelectedBombsLinkedNetworkAndCombo()
        {
            var firstBomb = Bomb(1, 4, 329);
            firstBomb.ComboBonusPercent = 50;
            var linkedBomb = Bomb(2, 4, 410);
            linkedBomb.ComboBonusPercent = 50;
            var enemy = Actor(30, AdjacentCell(firstBomb.CellId), 150);
            enemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [1] = 100
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[]
                    {
                        firstBomb,
                        linkedBomb,
                        Bomb(3, 4, 500)
                    },
                    Enemies = new[] { enemy }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1
                });

            Assert.True(evaluation.Accepted);
            Assert.Equal(new[] { 1d, 2d }, evaluation.ReactionBombIds);
            Assert.Equal(200, evaluation.EstimatedDamage);
        }

        [Fact]
        public void Detonation_RejectsAnAllyNearTheSelectedReaction()
        {
            var targetBombCell = (short)329;
            var enemy = Actor(30, AdjacentCell(targetBombCell), 50);
            enemy.EstimatedDamageByBombId = new Dictionary<double, int>
            {
                [1] = 100
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, targetBombCell) },
                    Enemies = new[] { enemy },
                    ProtectedActors = new[]
                    {
                        Actor(20, AdjacentCell(targetBombCell, 1))
                    }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = 1
                });

            Assert.False(evaluation.Accepted);
            Assert.True(evaluation.ProtectedActorAtRisk);
            Assert.Equal("selected bomb reaction risks self or ally", evaluation.Reason);
        }

        [Fact]
        public void BombPlacement_WithDirectDamageStillBuildsTheBombGame()
        {
            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, 329) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 5,
                    PlacementCellId = 410,
                    HasCurrentDirectDamage = true
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.False(evaluation.CreatesWall);
            Assert.Equal("bomb setup allowed", evaluation.Reason);
        }

        [Fact]
        public void EmptyWall_IsRejectedWhenNoEnemyPayoffExists()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, origin.CellId) },
                    Enemies = new[] { Actor(30, 500) },
                    ProtectedActors = new[] { Actor(20, origin.CellId) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 4,
                    PlacementCellId = far.CellId,
                    CanDisplaceEnemyThisTurn = true
                });

            Assert.True(evaluation.CreatesWall, evaluation.Reason);
            Assert.False(evaluation.Accepted, evaluation.Reason);
            Assert.Equal("wall has no immediate payoff", evaluation.Reason);
        }

        [Fact]
        public void Wall_IsAcceptedWhenAnEnemyAlreadyStandsOnIt()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, origin.CellId) },
                    Enemies = new[] { Actor(30, wall.CellId) },
                    ProtectedActors = new[] { Actor(20, origin.CellId) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 4,
                    PlacementCellId = far.CellId
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.True(evaluation.CreatesWall);
            Assert.Equal("bomb creates first wall", evaluation.Reason);
        }

        [Fact]
        public void Wall_IsAcceptedWhenAnEnemyCanBePushedInThisTurn()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var adjacent = SideAdjacentToWall(origin, far, wall);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, origin.CellId) },
                    Enemies = new[] { Actor(30, adjacent.CellId) },
                    ProtectedActors = new[] { Actor(20, origin.CellId) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 4,
                    PlacementCellId = far.CellId,
                    CanDisplaceEnemyThisTurn = true
                });

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.Equal("bomb creates first wall", evaluation.Reason);
        }

        [Fact]
        public void AdjacentEnemyWithoutDisplacement_DoesNotCreateAnEmptyWall()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var adjacent = SideAdjacentToWall(origin, far, wall);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = new[] { Bomb(1, 4, origin.CellId) },
                    Enemies = new[] { Actor(30, adjacent.CellId) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 4,
                    PlacementCellId = far.CellId,
                    CanDisplaceEnemyThisTurn = false
                });

            Assert.False(evaluation.Accepted, evaluation.Reason);
            Assert.Equal("wall has no immediate payoff", evaluation.Reason);
        }

        [Fact]
        public void SetupBombOnEnemyMelee_IsRejected()
        {
            var bombCell = (short)329;
            var melee = AdjacentCell(bombCell);

            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Enemies = new[] { Actor(30, melee) }
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.BombPlacement,
                    PlacementFamilyId = 4,
                    PlacementCellId = bombCell
                });

            Assert.False(evaluation.Accepted);
            Assert.False(evaluation.CreatesWall);
            Assert.Equal("bomb sits on enemy melee", evaluation.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_UsefulBombMoveGeometryCreatesTheWall()
        {
            var caster = new MapPoint((short)215);
            var distance188 = (int)caster.ManhattanDistanceTo(new MapPoint((short)188));
            var distance230 = (int)caster.ManhattanDistanceTo(new MapPoint((short)230));
            var from188 = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { Bomb(1, 4, 188), Bomb(2, 4, 230) },
                MovedBombId = 1,
                CasterCellId = 215,
                BombCellId = 188,
                Enemies = new[] { Actor(30, 202, 800) },
                ProtectedActorsAfterSwap = new[] { Actor(1, 188, 500) },
                AvailableAp = 12,
                EntourloupeApCost = 3
            });
            var from230 = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { Bomb(1, 4, 188), Bomb(2, 4, 230) },
                MovedBombId = 2,
                CasterCellId = 215,
                BombCellId = 230,
                Enemies = new[] { Actor(30, 202, 800) },
                ProtectedActorsAfterSwap = new[] { Actor(1, 230, 500) },
                AvailableAp = 12,
                EntourloupeApCost = 3
            });

            Assert.True(distance188 <= 6, "d188=" + distance188);
            Assert.True(distance230 <= 6, "d230=" + distance230);
            Assert.False(from188.Accepted, from188.Reason);
            Assert.True(from230.Accepted, "swap 230 d=" + distance230 + " " + from230.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.OffensiveWall, from230.Kind);
        }

        [Fact]
        public void EvaluateEntourloupe_CreatesOffensiveWallWhenEnemyIsTrapped()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var misplaced = SideAdjacentToWall(origin, far, wall).CellId;
            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[]
                {
                    Bomb(1, 4, origin.CellId),
                    Bomb(2, 4, misplaced)
                },
                MovedBombId = 2,
                CasterCellId = far.CellId,
                BombCellId = misplaced,
                Enemies = new[] { Actor(30, wall.CellId, 800) },
                ProtectedActorsAfterSwap = new[] { Actor(1, misplaced, 500) },
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1
            });

            Assert.True(payoff.Accepted, payoff.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.OffensiveWall, payoff.Kind);
            Assert.Equal("entourloupe creates offensive wall", payoff.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_DetonatesWhenSwapDropsTheBombOnMelee()
        {
            short caster;
            short bomb;
            short enemy;
            Assert.True(TryDetonationSwapCells(out caster, out bomb, out enemy));
            var moved = Bomb(1, 4, bomb);
            var target = Actor(30, enemy, 120);
            target.ExplosionDamageByBombId = new Dictionary<double, RoublardExplosionDamageProfile>
            {
                [1] = DamageProfile(150, 180)
            };

            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { moved },
                MovedBombId = 1,
                CasterCellId = caster,
                BombCellId = bomb,
                Enemies = new[] { target },
                ProtectedActorsAfterSwap = new[] { Actor(1, bomb, 500) },
                CanDetonateThisTurn = true,
                BestDirectTurnDamage = 80,
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1
            });

            Assert.True(payoff.Accepted, payoff.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.Detonation, payoff.Kind);
            Assert.True(payoff.IsLethal);
            Assert.Equal("entourloupe enables lethal detonation", payoff.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_DetonatesWithFallbackDamageWhenTheCurrentBlastIsEmpty()
        {
            short caster;
            short bomb;
            short enemy;
            Assert.True(TryDetonationSwapCells(out caster, out bomb, out enemy));
            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { Bomb(1, 4, bomb) },
                MovedBombId = 1,
                CasterCellId = caster,
                BombCellId = bomb,
                Enemies = new[] { Actor(30, enemy, 500) },
                ProtectedActorsAfterSwap = new[] { Actor(1, bomb, 500) },
                CanDetonateThisTurn = true,
                BestDirectTurnDamage = 40,
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1,
                FallbackDetonationDamage = 180
            });

            Assert.True(payoff.Accepted, payoff.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.Detonation, payoff.Kind);
            Assert.Equal("entourloupe enables detonation spike", payoff.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_EscapesWhenTackledIntoASafeBomb()
        {
            short caster;
            short bomb;
            short enemy;
            Assert.True(TryDetonationSwapCells(out caster, out bomb, out enemy));
            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { Bomb(1, 4, bomb) },
                MovedBombId = 1,
                CasterCellId = caster,
                BombCellId = bomb,
                Enemies = new[] { Actor(30, enemy, 5000) },
                ProtectedActorsAfterSwap = new[] { Actor(1, bomb, 500) },
                CanDetonateThisTurn = false,
                BestDirectTurnDamage = 400,
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1,
                CasterNeedsEscape = true
            });

            Assert.True(payoff.Accepted, payoff.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.Escape, payoff.Kind);
            Assert.Equal("entourloupe escapes into a safe bomb", payoff.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_RejectsWhenNoneOfTheThreeCasesApply()
        {
            short caster;
            short bomb;
            short enemy;
            Assert.True(TryDetonationSwapCells(out caster, out bomb, out enemy));
            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[] { Bomb(1, 4, bomb) },
                MovedBombId = 1,
                CasterCellId = caster,
                BombCellId = bomb,
                Enemies = new[] { Actor(30, enemy, 5000) },
                ProtectedActorsAfterSwap = new[] { Actor(1, bomb, 500) },
                CanDetonateThisTurn = false,
                BestDirectTurnDamage = 400,
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1,
                CasterNeedsEscape = false
            });

            Assert.False(payoff.Accepted);
            Assert.Equal("entourloupe has no tactical payoff", payoff.Reason);
        }

        [Fact]
        public void EvaluateEntourloupe_PrefersOffensiveWallOverDetonationAndEscape()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(4, out origin, out far, out wall));
            var misplaced = SideAdjacentToWall(origin, far, wall).CellId;
            var enemy = Actor(30, wall.CellId, 80);
            enemy.ExplosionDamageByBombId = new Dictionary<double, RoublardExplosionDamageProfile>
            {
                [2] = DamageProfile(200, 220)
            };
            var payoff = RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = new[]
                {
                    Bomb(1, 4, origin.CellId),
                    Bomb(2, 4, misplaced)
                },
                MovedBombId = 2,
                CasterCellId = far.CellId,
                BombCellId = misplaced,
                Enemies = new[] { enemy },
                ProtectedActorsAfterSwap = new[] { Actor(1, misplaced, 500) },
                CanDetonateThisTurn = true,
                BestDirectTurnDamage = 10,
                AvailableAp = 12,
                EntourloupeApCost = 3,
                DetonateurApCost = 1,
                CasterNeedsEscape = true
            });

            Assert.True(payoff.Accepted, payoff.Reason);
            Assert.Equal(RoublardEntourloupePayoffKind.OffensiveWall, payoff.Kind);
        }

        [Fact]
        public void EvaluateWallCreation_RequiresOneStrictPayoff()
        {
            MapPoint origin;
            MapPoint far;
            MapPoint wall;
            Assert.True(TryAlignedWall(3, out origin, out far, out wall));
            var wallIds = new[] { wall.CellId };
            var bombs = new[] { origin.CellId, far.CellId };

            var empty = RoublardTacticalEvaluator.EvaluateWallCreation(
                wallIds, bombs, new short[] { 500 }, new short[] { origin.CellId }, true);
            Assert.False(empty.Accepted);
            Assert.Equal("wall has no immediate payoff", empty.Reason);

            var direct = RoublardTacticalEvaluator.EvaluateWallCreation(
                wallIds, bombs, new[] { wall.CellId }, new short[] { origin.CellId }, false);
            Assert.True(direct.Accepted);
            Assert.Equal(RoublardWallPayoffKind.DirectDamage, direct.Kind);

            var adjacent = SideAdjacentToWall(origin, far, wall);
            var push = RoublardTacticalEvaluator.EvaluateWallCreation(
                wallIds, bombs, new[] { adjacent.CellId }, new short[] { origin.CellId }, true);
            Assert.True(push.Accepted);
            Assert.Equal(RoublardWallPayoffKind.ImmediatePlacement, push.Kind);
        }

        [Fact]
        public void WallPreparationChoosesTheShortestSafeCellThatOpensVerifiedControl()
        {
            var selected = RoublardTacticalEvaluator.ChooseWallPreparation(
                new[]
                {
                    new RoublardWallPreparationOption(200, 1, false, true, 900),
                    new RoublardWallPreparationOption(201, 3, true, false, 0),
                    new RoublardWallPreparationOption(202, 2, true, true, 900),
                    new RoublardWallPreparationOption(203, 1, true, true, 900)
                });

            Assert.NotNull(selected);
            Assert.Equal((short)203, selected.CellId);
        }

        private static bool TryDetonationSwapCells(out short casterCellId, out short bombCellId, out short enemyCellId)
        {
            var enemy = new MapPoint((short)330);
            foreach (var caster in enemy.GetAdjacentCells())
            {
                if (caster == null)
                    continue;

                var distances = new Dictionary<short, int> { { caster.CellId, 0 } };
                var queue = new Queue<MapPoint>();
                queue.Enqueue(caster);
                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    var distance = distances[current.CellId];
                    if (distance >= 3
                        && distance <= 6
                        && current.ManhattanDistanceTo(enemy) > SummonedBomb.ExplosionZone)
                    {
                        casterCellId = caster.CellId;
                        bombCellId = current.CellId;
                        enemyCellId = enemy.CellId;
                        return true;
                    }

                    if (distance >= 6)
                        continue;

                    foreach (var next in current.GetAdjacentCells())
                    {
                        if (next == null || distances.ContainsKey(next.CellId))
                            continue;

                        distances[next.CellId] = distance + 1;
                        queue.Enqueue(next);
                    }
                }
            }

            casterCellId = 0;
            bombCellId = 0;
            enemyCellId = 0;
            return false;
        }

        private static MapPoint SideAdjacentToWall(MapPoint origin, MapPoint far, MapPoint wall)
        {
            var lineIds = new HashSet<short>(
                origin.GetCellsOnLineBetween(far).Select(point => point.CellId)
                    .Concat(new[] { origin.CellId, far.CellId }));
            return new MapPoint(wall.CellId).GetAdjacentCells()
                .First(point => !lineIds.Contains(point.CellId));
        }

        private static bool TryAlignedWall(int steps, out MapPoint origin, out MapPoint far, out MapPoint wall)
        {
            origin = new MapPoint((short)329);
            far = null;
            wall = null;
            foreach (var adjacent in origin.GetAdjacentCells())
            {
                if (adjacent == null || adjacent.X != origin.X && adjacent.Y != origin.Y)
                    continue;

                var direction = origin.OrientationTo(adjacent, false);
                var candidateFar = origin.GetCellInDirection(direction, steps);
                if (candidateFar == null)
                    continue;

                var between = origin.GetCellsOnLineBetween(candidateFar);
                if (between == null || between.Length == 0)
                    continue;

                far = candidateFar;
                wall = between[0];
                return true;
            }

            return false;
        }

        private static RoublardTacticalBombState Bomb(
            int id,
            int familyId,
            short cellId,
            int bindingTemplateId = 0)
        {
            return new RoublardTacticalBombState
            {
                Id = id,
                FamilyId = familyId,
                BindingTemplateId = bindingTemplateId,
                CellId = cellId
            };
        }

        private static RoublardTacticalActorState Actor(double id, short cellId, int lifePoints = 1000)
        {
            return new RoublardTacticalActorState
            {
                Id = id,
                CellId = cellId,
                LifePoints = lifePoints
            };
        }

        private static RoublardExplosionDamageProfile DamageProfile(int minimum, int maximum)
        {
            return new RoublardExplosionDamageProfile
            {
                Effects = new[] { new RoublardExplosionEffectDamage(minimum, maximum, true) },
                ZoneEfficiency = 1d
            };
        }

        private static short AdjacentCell(short cellId, int index = 0)
        {
            return new MapPoint(cellId).GetAdjacentCells().Skip(index).First().CellId;
        }
    }
}
