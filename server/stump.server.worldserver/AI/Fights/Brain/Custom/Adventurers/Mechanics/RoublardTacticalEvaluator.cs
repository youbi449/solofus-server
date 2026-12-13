using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum RoublardTacticalActionKind
    {
        BombPlacement,
        WallControl,
        Detonation
    }

    public enum RoublardWallPayoffKind
    {
        None = 0,
        DirectDamage = 1,
        ImmediatePlacement = 2,
        Zoning = 3
    }

    public sealed class RoublardWallPayoff
    {
        public bool Accepted { get; set; }

        public RoublardWallPayoffKind Kind { get; set; }

        public string Reason { get; set; }
    }

    public enum RoublardEntourloupePayoffKind
    {
        None = 0,
        OffensiveWall = 1,
        Detonation = 2,
        Escape = 3
    }

    public sealed class RoublardEntourloupePayoff
    {
        public bool Accepted { get; set; }

        public RoublardEntourloupePayoffKind Kind { get; set; }

        public int Score { get; set; }

        public bool IsLethal { get; set; }

        public string Reason { get; set; }
    }

    public sealed class RoublardEntourloupeRequest
    {
        public RoublardTacticalBombState[] Bombs { get; set; }
            = new RoublardTacticalBombState[0];

        public double MovedBombId { get; set; }

        public short CasterCellId { get; set; }

        public short BombCellId { get; set; }

        public RoublardTacticalActorState[] Enemies { get; set; }
            = new RoublardTacticalActorState[0];

        public RoublardTacticalActorState[] ProtectedActorsAfterSwap { get; set; }
            = new RoublardTacticalActorState[0];

        public bool CanDetonateThisTurn { get; set; }

        public int BestDirectTurnDamage { get; set; }

        public int AvailableAp { get; set; }

        public int EntourloupeApCost { get; set; }

        public int DetonateurApCost { get; set; }

        public int FallbackDetonationDamage { get; set; }

        public bool CasterNeedsEscape { get; set; }
    }

    public sealed class RoublardTacticalBombState
    {
        public double Id { get; set; }

        public int FamilyId { get; set; }

        /// <summary>
        /// Exact MonsterGrade record used by the runtime wall mechanic.
        /// Bombs of the same family but a different grade do not bind.
        /// </summary>
        public int BindingTemplateId { get; set; }

        public short CellId { get; set; }

        public int ComboBonusPercent { get; set; }

        public bool IsCarried { get; set; }
    }

    public sealed class RoublardTacticalActorState
    {
        public double Id { get; set; }

        public short CellId { get; set; }

        public int LifePoints { get; set; }

        public int ShieldPoints { get; set; }

        public IDictionary<double, int> EstimatedDamageByBombId { get; set; }
            = new Dictionary<double, int>();

        public IDictionary<double, RoublardExplosionDamageProfile> ExplosionDamageByBombId { get; set; }
            = new Dictionary<double, RoublardExplosionDamageProfile>();
    }

    public sealed class RoublardTacticalSnapshot
    {
        public RoublardTacticalBombState[] Bombs { get; set; }
            = new RoublardTacticalBombState[0];

        public RoublardTacticalActorState[] Enemies { get; set; }
            = new RoublardTacticalActorState[0];

        public RoublardTacticalActorState[] ProtectedActors { get; set; }
            = new RoublardTacticalActorState[0];
    }

    public sealed class RoublardTacticalProposal
    {
        public RoublardTacticalActionKind Kind { get; set; }

        public RoublardTacticalBombState[] ProjectedBombs { get; set; }

        public double? TargetBombId { get; set; }

        public int? PlacementFamilyId { get; set; }

        public int? PlacementBindingTemplateId { get; set; }

        public short? PlacementCellId { get; set; }

        public bool HasCurrentDirectDamage { get; set; }

        public int BestDirectTurnDamage { get; set; }

        /// <summary>
        /// True when Botte or Aimantation can still be paid after this bomb.
        /// </summary>
        public bool CanDisplaceEnemyThisTurn { get; set; }
    }

    public sealed class RoublardTacticalEvaluation
    {
        public bool Accepted { get; set; }

        public bool ProtectedActorAtRisk { get; set; }

        public bool CreatesWall { get; set; }

        public bool IsLethal { get; set; }

        public int EstimatedDamage { get; set; }

        public int MinimumEstimatedDamage { get; set; }

        public int MaximumEstimatedDamage { get; set; }

        public double[] ReactionBombIds { get; set; } = new double[0];

        public double[] ThreatenedEnemyIds { get; set; } = new double[0];

        public short[] ProjectedWallCellIds { get; set; } = new short[0];

        public string Reason { get; set; }
    }

    public sealed class RoublardWallPreparationOption
    {
        public RoublardWallPreparationOption(
            short cellId,
            int movementCost,
            bool isSafe,
            bool opensVerifiedControl,
            int payoff)
        {
            CellId = cellId;
            MovementCost = movementCost;
            IsSafe = isSafe;
            OpensVerifiedControl = opensVerifiedControl;
            Payoff = payoff;
        }

        public short CellId { get; }

        public int MovementCost { get; }

        public bool IsSafe { get; }

        public bool OpensVerifiedControl { get; }

        public int Payoff { get; }
    }

    /// <summary>
    /// Pure Roublard tactical rules. Runtime objects are converted to the small
    /// states above by RoublardBombAdvisor before a proposal is evaluated.
    /// </summary>
    public static class RoublardTacticalEvaluator
    {
        public static RoublardWallPreparationOption ChooseWallPreparation(
            IEnumerable<RoublardWallPreparationOption> options)
        {
            return (options ?? Enumerable.Empty<RoublardWallPreparationOption>())
                .Where(option => option != null
                    && option.IsSafe
                    && option.OpensVerifiedControl
                    && option.MovementCost > 0
                    && option.Payoff > 0)
                .OrderByDescending(option => option.Payoff)
                .ThenBy(option => option.MovementCost)
                .ThenBy(option => option.CellId)
                .FirstOrDefault();
        }

        public const int ZoningDetourMp = 3;

        public static short[] GetWallCellIds(IEnumerable<RoublardTacticalBombState> bombs)
        {
            return BuildWallCells(bombs).OrderBy(cellId => cellId).ToArray();
        }

        /// <summary>
        /// A bomb wall is legal only with an immediate payoff: an enemy already
        /// on a wall cell, a push/pull into that wall this turn, or a real
        /// bottleneck of at least 3 MP. Empty walls are forbidden.
        /// </summary>
        public static RoublardWallPayoff EvaluateWallCreation(
            IEnumerable<short> wallCellIds,
            IEnumerable<short> bombCellIds,
            IEnumerable<short> enemyCellIds,
            IEnumerable<short> protectedCellIds,
            bool canDisplaceThisTurn)
        {
            var wallCells = new HashSet<short>(wallCellIds ?? Enumerable.Empty<short>());
            if (wallCells.Count == 0)
            {
                return new RoublardWallPayoff
                {
                    Accepted = false,
                    Kind = RoublardWallPayoffKind.None,
                    Reason = "wall has no immediate payoff"
                };
            }

            var enemies = (enemyCellIds ?? Enumerable.Empty<short>()).ToArray();
            if (enemies.Any(wallCells.Contains))
            {
                return new RoublardWallPayoff
                {
                    Accepted = true,
                    Kind = RoublardWallPayoffKind.DirectDamage,
                    Reason = "wall hits enemy"
                };
            }

            if (canDisplaceThisTurn
                && enemies.Any(enemy => wallCells.Any(wall => Distance(enemy, wall) == 1)))
            {
                return new RoublardWallPayoff
                {
                    Accepted = true,
                    Kind = RoublardWallPayoffKind.ImmediatePlacement,
                    Reason = "wall enables immediate displacement"
                };
            }

            var blocked = new HashSet<short>(wallCells);
            foreach (var bombCell in bombCellIds ?? Enumerable.Empty<short>())
                blocked.Add(bombCell);

            var protectedActors = (protectedCellIds ?? Enumerable.Empty<short>()).ToArray();
            foreach (var enemy in enemies)
            {
                foreach (var protectedActor in protectedActors)
                {
                    if (IsZoningWall(blocked, enemy, protectedActor))
                    {
                        return new RoublardWallPayoff
                        {
                            Accepted = true,
                            Kind = RoublardWallPayoffKind.Zoning,
                            Reason = "wall zones a bottleneck"
                        };
                    }
                }
            }

            return new RoublardWallPayoff
            {
                Accepted = false,
                Kind = RoublardWallPayoffKind.None,
                Reason = "wall has no immediate payoff"
            };
        }

        /// <summary>
        /// Entourloupe swaps the Roublard with a bomb. It is not a flee
        /// teleport: evaluate offensive wall, then detonation, then escape.
        /// </summary>
        public static RoublardEntourloupePayoff EvaluateEntourloupe(RoublardEntourloupeRequest request)
        {
            if (request == null || request.CasterCellId == request.BombCellId)
            {
                return EntourloupeReject("entourloupe has no tactical payoff");
            }

            var bombs = (request.Bombs ?? new RoublardTacticalBombState[0])
                .Where(bomb => bomb != null)
                .ToArray();
            var movedBomb = bombs.FirstOrDefault(bomb => bomb.Id == request.MovedBombId);
            if (movedBomb == null)
                return EntourloupeReject("entourloupe has no tactical payoff");

            var projectedBombs = bombs
                .Select(bomb => bomb.Id == request.MovedBombId
                    ? new RoublardTacticalBombState
                    {
                        Id = bomb.Id,
                        FamilyId = bomb.FamilyId,
                        BindingTemplateId = bomb.BindingTemplateId,
                        CellId = request.CasterCellId,
                        ComboBonusPercent = bomb.ComboBonusPercent,
                        IsCarried = bomb.IsCarried
                    }
                    : bomb)
                .ToArray();
            var enemies = (request.Enemies ?? new RoublardTacticalActorState[0])
                .Where(enemy => enemy != null)
                .ToArray();
            var protectedActors = (request.ProtectedActorsAfterSwap
                    ?? new RoublardTacticalActorState[0])
                .Where(actor => actor != null)
                .ToArray();
            var wallCells = BuildWallCells(projectedBombs);
            var protectedOnWall = protectedActors.Any(actor => wallCells.Contains(actor.CellId)
                || IsOnProjectedOffensiveWall(projectedBombs, actor.CellId));

            if (!protectedOnWall && enemies.Any(enemy => IsOnProjectedOffensiveWall(projectedBombs, enemy.CellId)))
            {
                return new RoublardEntourloupePayoff
                {
                    Accepted = true,
                    Kind = RoublardEntourloupePayoffKind.OffensiveWall,
                    Score = 2500,
                    Reason = "entourloupe creates offensive wall"
                };
            }

            var nearestEnemyToBomb = NearestEnemyDistance(request.BombCellId, enemies);
            var nearestEnemyToCaster = NearestEnemyDistance(request.CasterCellId, enemies);
            var swapDistance = Distance(request.CasterCellId, request.BombCellId);
            var projectedMoved = projectedBombs.First(bomb => bomb.Id == request.MovedBombId);
            var reactionBombs = BuildReactionBombs(projectedMoved, projectedBombs);
            var protectedInBlast = protectedActors.Any(actor => IsThreatened(actor, reactionBombs));
            if (request.CanDetonateThisTurn
                && nearestEnemyToBomb > SummonedBomb.ExplosionZone
                && nearestEnemyToCaster >= 0
                && nearestEnemyToCaster <= SummonedBomb.ExplosionZone
                && swapDistance > SummonedBomb.ExplosionZone
                && !protectedInBlast)
            {
                var comboBonus = reactionBombs.Sum(bomb => bomb.ComboBonusPercent);
                var threatened = enemies
                    .Select(enemy => new
                    {
                        Enemy = enemy,
                        Damage = EstimateReactionDamage(enemy, reactionBombs, comboBonus)
                    })
                    .Where(entry => entry.Damage.CanHit)
                    .ToArray();
                var minimumDamage = threatened
                    .Select(entry => entry.Damage.Minimum)
                    .DefaultIfEmpty(0)
                    .Max();
                if (minimumDamage <= 0)
                {
                    var enemiesInBlast = enemies.Any(enemy =>
                        Distance(projectedMoved.CellId, enemy.CellId) <= SummonedBomb.ExplosionZone);
                    if (enemiesInBlast)
                        minimumDamage = Math.Max(0, request.FallbackDetonationDamage);
                }
                var lethal = threatened.Any(entry =>
                    entry.Enemy.LifePoints > 0
                    && entry.Damage.Minimum >= entry.Enemy.LifePoints)
                    || enemies.Any(enemy =>
                        enemy.LifePoints > 0
                        && minimumDamage >= enemy.LifePoints
                        && Distance(projectedMoved.CellId, enemy.CellId) <= SummonedBomb.ExplosionZone);
                var spend = Math.Max(
                    1,
                    request.EntourloupeApCost + Math.Max(0, request.DetonateurApCost));
                var availableAp = Math.Max(1, request.AvailableAp);
                var swapCost = (int)(request.BestDirectTurnDamage * (spend / (double)availableAp));
                if (lethal || minimumDamage > swapCost)
                {
                    return new RoublardEntourloupePayoff
                    {
                        Accepted = true,
                        Kind = RoublardEntourloupePayoffKind.Detonation,
                        Score = lethal ? 2200 : 1800 + Math.Min(400, minimumDamage),
                        IsLethal = lethal,
                        Reason = lethal
                            ? "entourloupe enables lethal detonation"
                            : "entourloupe enables detonation spike"
                    };
                }
            }

            var bombIsSafe = enemies.Length == 0
                || enemies.All(enemy => Distance(request.BombCellId, enemy.CellId) > 1);
            if (request.CasterNeedsEscape && bombIsSafe && enemies.Length > 0)
            {
                return new RoublardEntourloupePayoff
                {
                    Accepted = true,
                    Kind = RoublardEntourloupePayoffKind.Escape,
                    Score = 800,
                    Reason = "entourloupe escapes into a safe bomb"
                };
            }

            return EntourloupeReject("entourloupe has no tactical payoff");
        }

        public static RoublardTacticalEvaluation Evaluate(
            RoublardTacticalSnapshot snapshot,
            RoublardTacticalProposal proposal)
        {
            if (snapshot == null || proposal == null)
                return Reject("roublard tactical input missing");

            switch (proposal.Kind)
            {
                case RoublardTacticalActionKind.BombPlacement:
                    return EvaluateBombPlacement(snapshot, proposal);
                case RoublardTacticalActionKind.WallControl:
                    return EvaluateWallControl(snapshot, proposal);
                case RoublardTacticalActionKind.Detonation:
                    return EvaluateDetonation(snapshot, proposal);
                default:
                    return Reject("roublard tactical action unsupported");
            }
        }

        private static RoublardTacticalEvaluation EvaluateBombPlacement(
            RoublardTacticalSnapshot snapshot,
            RoublardTacticalProposal proposal)
        {
            if (!proposal.PlacementFamilyId.HasValue || !proposal.PlacementCellId.HasValue)
                return Reject("bomb placement is missing");

            var existingBombs = snapshot.Bombs ?? new RoublardTacticalBombState[0];
            var placedBomb = new RoublardTacticalBombState
            {
                Id = double.MinValue,
                FamilyId = proposal.PlacementFamilyId.Value,
                BindingTemplateId = proposal.PlacementBindingTemplateId ?? 0,
                CellId = proposal.PlacementCellId.Value
            };
            var projectedBombs = existingBombs.Concat(new[] { placedBomb }).ToArray();
            var createsWall = existingBombs.Any(bomb => bomb != null
                && CanBuildWall(placedBomb, bomb, projectedBombs));
            var newWallCells = createsWall
                ? BuildWallCells(projectedBombs)
                : new HashSet<short>();
            var protectedActorAtRisk = (snapshot.ProtectedActors
                    ?? new RoublardTacticalActorState[0])
                .Any(actor => actor != null
                    && (Distance(placedBomb.CellId, actor.CellId) <= SummonedBomb.ExplosionZone
                        || newWallCells.Contains(actor.CellId)));
            if (protectedActorAtRisk)
            {
                return new RoublardTacticalEvaluation
                {
                    Accepted = false,
                    ProtectedActorAtRisk = true,
                    CreatesWall = createsWall,
                    ProjectedWallCellIds = newWallCells.OrderBy(cellId => cellId).ToArray(),
                    Reason = "bomb placement risks self or ally"
                };
            }

            var enemies = snapshot.Enemies ?? new RoublardTacticalActorState[0];
            var protectedActors = snapshot.ProtectedActors ?? new RoublardTacticalActorState[0];
            var enemyOnMelee = enemies.Any(enemy => enemy != null
                && Distance(placedBomb.CellId, enemy.CellId) <= 1);
            if (createsWall)
            {
                var payoff = EvaluateWallCreation(
                    newWallCells,
                    projectedBombs.Select(bomb => bomb.CellId),
                    enemies.Where(enemy => enemy != null).Select(enemy => enemy.CellId),
                    protectedActors.Where(actor => actor != null).Select(actor => actor.CellId),
                    proposal.CanDisplaceEnemyThisTurn);
                if (!payoff.Accepted)
                {
                    return new RoublardTacticalEvaluation
                    {
                        Accepted = false,
                        CreatesWall = true,
                        ProjectedWallCellIds = newWallCells.OrderBy(cellId => cellId).ToArray(),
                        Reason = payoff.Reason
                    };
                }

                var createsFirstWall = BuildWallCells(existingBombs).Count == 0;
                return new RoublardTacticalEvaluation
                {
                    Accepted = true,
                    CreatesWall = true,
                    ProjectedWallCellIds = newWallCells.OrderBy(cellId => cellId).ToArray(),
                    Reason = createsFirstWall
                        ? "bomb creates first wall"
                        : "bomb improves wall network"
                };
            }

            if (enemyOnMelee)
            {
                return new RoublardTacticalEvaluation
                {
                    Accepted = false,
                    CreatesWall = false,
                    Reason = "bomb sits on enemy melee"
                };
            }

            return new RoublardTacticalEvaluation
            {
                Accepted = true,
                CreatesWall = false,
                ProjectedWallCellIds = new short[0],
                Reason = "bomb setup allowed"
            };
        }

        private static RoublardTacticalEvaluation EvaluateDetonation(
            RoublardTacticalSnapshot snapshot,
            RoublardTacticalProposal proposal)
        {
            var bombs = snapshot.Bombs ?? new RoublardTacticalBombState[0];
            var targetBomb = proposal.TargetBombId.HasValue
                ? bombs.FirstOrDefault(bomb => bomb != null && bomb.Id == proposal.TargetBombId.Value)
                : null;
            if (targetBomb == null)
                return Reject("selected bomb is missing");

            var reactionBombs = BuildReactionBombs(targetBomb, bombs);
            var reactionBombIds = reactionBombs
                .Select(bomb => bomb.Id)
                .OrderBy(id => id)
                .ToArray();
            var protectedActorAtRisk = (snapshot.ProtectedActors
                    ?? new RoublardTacticalActorState[0])
                .Any(actor => actor != null && IsThreatened(actor, reactionBombs));
            if (protectedActorAtRisk)
            {
                return new RoublardTacticalEvaluation
                {
                    Accepted = false,
                    ProtectedActorAtRisk = true,
                    ReactionBombIds = reactionBombIds,
                    Reason = "selected bomb reaction risks self or ally"
                };
            }

            var comboBonus = reactionBombs.Sum(bomb => bomb.ComboBonusPercent);
            var threatenedEnemies = (snapshot.Enemies
                    ?? new RoublardTacticalActorState[0])
                .Where(enemy => enemy != null)
                .Select(enemy => new
                {
                    Enemy = enemy,
                    Damage = EstimateReactionDamage(enemy, reactionBombs, comboBonus)
                })
                .Where(entry => entry.Damage.CanHit)
                .ToArray();
            var minimumEstimatedDamage = threatenedEnemies
                .Select(entry => entry.Damage.Minimum)
                .DefaultIfEmpty(0)
                .Max();
            var maximumEstimatedDamage = threatenedEnemies
                .Select(entry => entry.Damage.Maximum)
                .DefaultIfEmpty(0)
                .Max();
            var lethal = threatenedEnemies.Any(entry => entry.Damage.Minimum >= entry.Enemy.LifePoints);
            var bombWallBeatsDirect = reactionBombs.Length >= 2
                && threatenedEnemies.Length > 0
                && minimumEstimatedDamage > proposal.BestDirectTurnDamage;
            var wallCells = BuildWallCells(bombs);
            var glyphAndDetonation = reactionBombs.Length >= 2
                && threatenedEnemies.Any(entry =>
                    IsGlyphAndDetonationCell(entry.Enemy.CellId, wallCells, reactionBombs));

            return new RoublardTacticalEvaluation
            {
                Accepted = lethal || glyphAndDetonation || bombWallBeatsDirect,
                IsLethal = lethal,
                EstimatedDamage = minimumEstimatedDamage,
                MinimumEstimatedDamage = minimumEstimatedDamage,
                MaximumEstimatedDamage = maximumEstimatedDamage,
                ReactionBombIds = reactionBombIds,
                ThreatenedEnemyIds = threatenedEnemies
                    .Select(entry => entry.Enemy.Id)
                    .OrderBy(id => id)
                    .ToArray(),
                Reason = lethal
                    ? "detonation lethal"
                    : glyphAndDetonation
                        ? "wall glyph detonation payoff"
                    : bombWallBeatsDirect
                        ? "bomb wall reaction beats direct fallback"
                    : "selected bomb reaction is not lethal"
            };
        }

        /// <summary>
        /// A wall glyph cell that is also inside a bomb explosion. Botte and
        /// Aimantation must land the enemy here so the glyph and Detonateur
        /// both hit the same target.
        /// </summary>
        public static bool IsGlyphAndDetonationCell(
            short cellId,
            ISet<short> wallCells,
            IEnumerable<RoublardTacticalBombState> bombs)
        {
            if (wallCells == null || !wallCells.Contains(cellId))
                return false;

            return (bombs ?? Enumerable.Empty<RoublardTacticalBombState>())
                .Any(bomb => bomb != null
                    && !bomb.IsCarried
                    && Distance(bomb.CellId, cellId) <= SummonedBomb.ExplosionZone);
        }

        public static int ScoreGlyphDetonationOpportunity(
            IEnumerable<RoublardTacticalBombState> projectedBombs,
            IEnumerable<short> enemyCellIds)
        {
            var bombs = (projectedBombs ?? Enumerable.Empty<RoublardTacticalBombState>())
                .Where(bomb => bomb != null && !bomb.IsCarried)
                .ToArray();
            var wallCells = BuildWallCells(bombs);
            var best = 0;
            foreach (var enemyCell in enemyCellIds ?? Enumerable.Empty<short>())
            {
                if (IsGlyphAndDetonationCell(enemyCell, wallCells, bombs))
                {
                    best = Math.Max(best, 2000);
                    continue;
                }

                var adjacentDualHit = wallCells.Any(wall =>
                    Distance(wall, enemyCell) == 1
                    && IsGlyphAndDetonationCell(wall, wallCells, bombs));
                if (adjacentDualHit)
                {
                    best = Math.Max(best, 1500);
                    continue;
                }

                if (wallCells.Any(wall =>
                    Distance(wall, enemyCell) <= 2
                    && IsGlyphAndDetonationCell(wall, wallCells, bombs)))
                {
                    best = Math.Max(best, 800);
                }
            }

            if (best > 0
                && wallCells.Count > 0
                && wallCells.All(wall => IsGlyphAndDetonationCell(wall, wallCells, bombs)))
            {
                best += 300;
            }

            return best;
        }

        public static int ScoreWallControlPlan(string reason, bool glyphAndDetonation)
        {
            switch (reason)
            {
                case "enemy_into_wall":
                    return glyphAndDetonation ? 3000 : 2000;
                case "wall_into_enemy":
                    return glyphAndDetonation ? 2800 : 1800;
                case "wall_approaches_enemy":
                    return 1000;
                case "network_approaches_enemy":
                    return 500;
                default:
                    return 0;
            }
        }

        public static int ScoreFirstBombGlyphAnchor(int distanceToNearestEnemy)
        {
            if (distanceToNearestEnemy == 2)
                return 400;
            if (distanceToNearestEnemy == 1)
                return 300;
            if (distanceToNearestEnemy == 3)
                return 200;
            if (distanceToNearestEnemy >= 0 && distanceToNearestEnemy <= 5)
                return Math.Max(0, 100 - distanceToNearestEnemy * 10);
            return 0;
        }

        private static RoublardTacticalBombState[] BuildReactionBombs(
            RoublardTacticalBombState targetBomb,
            RoublardTacticalBombState[] bombs)
        {
            var reaction = new List<RoublardTacticalBombState> { targetBomb };
            var nextIndex = 0;
            while (nextIndex < reaction.Count)
            {
                var current = reaction[nextIndex++];
                foreach (var bomb in bombs.Where(bomb => bomb != null
                    && reaction.All(known => known.Id != bomb.Id)
                    && AreInSameReaction(current, bomb, bombs)))
                {
                    reaction.Add(bomb);
                }
            }

            return reaction.ToArray();
        }

        private static bool AreInSameReaction(
            RoublardTacticalBombState first,
            RoublardTacticalBombState second,
            RoublardTacticalBombState[] bombs)
        {
            if (first.IsCarried || second.IsCarried)
                return false;

            if (Distance(first.CellId, second.CellId) <= SummonedBomb.ExplosionZone)
                return true;

            return CanBuildWall(first, second, bombs);
        }

        private static bool IsThreatened(
            RoublardTacticalActorState actor,
            IEnumerable<RoublardTacticalBombState> bombs)
        {
            return bombs.Any(bomb => !bomb.IsCarried
                && Distance(bomb.CellId, actor.CellId) <= SummonedBomb.ExplosionZone);
        }

        private static RoublardExplosionDamageRange EstimateReactionDamage(
            RoublardTacticalActorState enemy,
            IEnumerable<RoublardTacticalBombState> bombs,
            int comboBonusPercent)
        {
            var result = new RoublardExplosionDamageRange();
            var comboEfficiency = 1d + comboBonusPercent / 100d;

            foreach (var bomb in bombs
                .Where(bomb => !bomb.IsCarried
                    && Distance(bomb.CellId, enemy.CellId) <= SummonedBomb.ExplosionZone))
            {
                RoublardExplosionDamageProfile profile;
                if (enemy.ExplosionDamageByBombId != null
                    && enemy.ExplosionDamageByBombId.TryGetValue(bomb.Id, out profile)
                    && profile != null)
                {
                    var bombDamage = profile.Calculate(comboEfficiency);
                    result.Minimum += bombDamage.Minimum;
                    result.Maximum += bombDamage.Maximum;
                    result.ApplicableEffectCount += bombDamage.ApplicableEffectCount;
                    continue;
                }

                int baseDamage;
                if (enemy.EstimatedDamageByBombId == null
                    || !enemy.EstimatedDamageByBombId.TryGetValue(bomb.Id, out baseDamage))
                {
                    continue;
                }

                var legacyDamage = (int)Math.Floor(baseDamage * comboEfficiency);
                result.Minimum += legacyDamage;
                result.Maximum += legacyDamage;
                if (legacyDamage > 0)
                    result.ApplicableEffectCount++;
            }

            if (result.ApplicableEffectCount > 0 && enemy.ShieldPoints > 0)
            {
                result.Minimum = Math.Max(0, result.Minimum - enemy.ShieldPoints);
                result.Maximum = Math.Max(0, result.Maximum - enemy.ShieldPoints);
            }

            return result;
        }

        private static RoublardTacticalEvaluation EvaluateWallControl(
            RoublardTacticalSnapshot snapshot,
            RoublardTacticalProposal proposal)
        {
            var projectedBombs = proposal.ProjectedBombs ?? snapshot.Bombs
                ?? new RoublardTacticalBombState[0];
            var wallCells = BuildWallCells(projectedBombs);
            var currentWallCells = BuildWallCells(
                snapshot.Bombs ?? new RoublardTacticalBombState[0]);
            if (currentWallCells.Count > 0 && wallCells.Count == 0)
            {
                return new RoublardTacticalEvaluation
                {
                    Accepted = false,
                    CreatesWall = false,
                    ProjectedWallCellIds = new short[0],
                    Reason = "wall control destroys the last current wall"
                };
            }

            var protectedActors = snapshot.ProtectedActors
                ?? new RoublardTacticalActorState[0];
            var protectedActorAtRisk = protectedActors.Any(actor => actor != null
                && (wallCells.Contains(actor.CellId)
                    || projectedBombs.Any(bomb => bomb != null
                        && !bomb.IsCarried
                        && Distance(bomb.CellId, actor.CellId) <= SummonedBomb.ExplosionZone)));

            if (protectedActorAtRisk)
            {
                return new RoublardTacticalEvaluation
                {
                    Accepted = false,
                    ProtectedActorAtRisk = true,
                    CreatesWall = wallCells.Count > 0,
                    ProjectedWallCellIds = wallCells.OrderBy(cellId => cellId).ToArray(),
                    Reason = "projected bomb network risks self or ally"
                };
            }

            return new RoublardTacticalEvaluation
            {
                Accepted = true,
                CreatesWall = wallCells.Count > 0,
                ProjectedWallCellIds = wallCells.OrderBy(cellId => cellId).ToArray(),
                Reason = "projected bomb network is safe"
            };
        }

        private static HashSet<short> BuildWallCells(IEnumerable<RoublardTacticalBombState> bombs)
        {
            var bombArray = bombs
                .Where(bomb => bomb != null && !bomb.IsCarried)
                .ToArray();
            var wallCells = new HashSet<short>();

            for (var firstIndex = 0; firstIndex < bombArray.Length; firstIndex++)
            {
                for (var secondIndex = firstIndex + 1; secondIndex < bombArray.Length; secondIndex++)
                {
                    var first = bombArray[firstIndex];
                    var second = bombArray[secondIndex];
                    if (!CanBuildWall(first, second, bombArray))
                        continue;

                    foreach (var point in new MapPoint(first.CellId)
                        .GetCellsOnLineBetween(new MapPoint(second.CellId)))
                    {
                        wallCells.Add(point.CellId);
                    }
                }
            }

            return wallCells;
        }

        private static bool CanBuildWall(
            RoublardTacticalBombState first,
            RoublardTacticalBombState second,
            IEnumerable<RoublardTacticalBombState> bombs)
        {
            if (first.IsCarried
                || second.IsCarried
                || first.FamilyId != second.FamilyId
                || first.BindingTemplateId != second.BindingTemplateId)
                return false;

            var firstPoint = new MapPoint(first.CellId);
            var secondPoint = new MapPoint(second.CellId);
            var distance = firstPoint.ManhattanDistanceTo(secondPoint);
            if (distance <= SummonedBomb.WallMinSize
                || distance > SummonedBomb.WallMaxSize + 1
                || !firstPoint.IsOnSameLine(secondPoint))
            {
                return false;
            }

            return bombs.All(other => other.Id == first.Id
                || other.Id == second.Id
                || other.FamilyId != first.FamilyId
                || !new MapPoint(other.CellId).IsBetween(firstPoint, secondPoint));
        }

        private static bool IsZoningWall(ISet<short> blockedCells, short enemyCellId, short protectedCellId)
        {
            if (enemyCellId == protectedCellId
                || (blockedCells != null && blockedCells.Contains(enemyCellId)))
            {
                return false;
            }

            var direct = Distance(enemyCellId, protectedCellId);
            if (direct <= 0)
                return false;

            var avoided = ShortestPathLength(enemyCellId, protectedCellId, blockedCells);
            if (avoided < 0)
                return true;

            return avoided >= direct + ZoningDetourMp;
        }

        private static int ShortestPathLength(short fromCellId, short toCellId, ISet<short> blockedCells)
        {
            if (fromCellId == toCellId)
                return 0;

            var direct = Distance(fromCellId, toCellId);
            var maxSearch = direct + ZoningDetourMp + 4;
            var queue = new Queue<short>();
            var distances = new Dictionary<short, int> { { fromCellId, 0 } };
            queue.Enqueue(fromCellId);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var currentDistance = distances[current];
                if (currentDistance >= maxSearch)
                    continue;

                foreach (var next in new MapPoint(current).GetAdjacentCells())
                {
                    if (next == null)
                        continue;

                    if (blockedCells != null
                        && blockedCells.Contains(next.CellId)
                        && next.CellId != toCellId)
                    {
                        continue;
                    }

                    var nextDistance = currentDistance + 1;
                    int known;
                    if (distances.TryGetValue(next.CellId, out known) && known <= nextDistance)
                        continue;

                    distances[next.CellId] = nextDistance;
                    if (next.CellId == toCellId)
                        return nextDistance;

                    queue.Enqueue(next.CellId);
                }
            }

            return -1;
        }

        private static bool IsOnProjectedOffensiveWall(
            IEnumerable<RoublardTacticalBombState> bombs,
            short cellId)
        {
            var bombArray = (bombs ?? Enumerable.Empty<RoublardTacticalBombState>())
                .Where(bomb => bomb != null && !bomb.IsCarried)
                .ToArray();
            for (var firstIndex = 0; firstIndex < bombArray.Length; firstIndex++)
            {
                for (var secondIndex = firstIndex + 1; secondIndex < bombArray.Length; secondIndex++)
                {
                    var first = bombArray[firstIndex];
                    var second = bombArray[secondIndex];
                    if (!CanLinkOffensiveWall(first, second))
                        continue;

                    if (new MapPoint(first.CellId)
                        .GetCellsOnLineBetween(new MapPoint(second.CellId))
                        .Any(point => point != null && point.CellId == cellId))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool CanLinkOffensiveWall(
            RoublardTacticalBombState first,
            RoublardTacticalBombState second)
        {
            var firstPoint = new MapPoint(first.CellId);
            var secondPoint = new MapPoint(second.CellId);
            var distance = firstPoint.ManhattanDistanceTo(secondPoint);
            return firstPoint.IsOnSameLine(secondPoint)
                && distance > SummonedBomb.WallMinSize
                && distance <= SummonedBomb.WallMaxSize + 1;
        }

        private static int Distance(short firstCellId, short secondCellId)
        {
            return (int)new MapPoint(firstCellId)
                .ManhattanDistanceTo(new MapPoint(secondCellId));
        }

        private static int NearestEnemyDistance(
            short cellId,
            IEnumerable<RoublardTacticalActorState> enemies)
        {
            var distances = (enemies ?? Enumerable.Empty<RoublardTacticalActorState>())
                .Where(enemy => enemy != null)
                .Select(enemy => Distance(cellId, enemy.CellId))
                .ToArray();
            return distances.Length == 0 ? -1 : distances.Min();
        }

        private static RoublardEntourloupePayoff EntourloupeReject(string reason)
        {
            return new RoublardEntourloupePayoff
            {
                Accepted = false,
                Kind = RoublardEntourloupePayoffKind.None,
                Reason = reason
            };
        }

        private static RoublardTacticalEvaluation Reject(string reason)
        {
            return new RoublardTacticalEvaluation
            {
                Accepted = false,
                Reason = reason
            };
        }
    }
}
