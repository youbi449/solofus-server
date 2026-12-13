using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement
{
    public sealed class AdventurerPrepPlacementPlanner
    {
        public PrepPlacementPlan Plan(PrepPlacementSnapshot snapshot)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));

            var canSee = snapshot.CanSee ?? ((_, __) => true);
            var occupied = new HashSet<short>();
            var assignments = new List<PrepPlacementAssignment>();

            foreach (var fighter in snapshot.Fighters ?? Array.Empty<PrepPlacementFighterSnapshot>())
            {
                if (fighter.IsPlayer)
                    occupied.Add(fighter.CellId);
                else if (fighter.IsCompanion && fighter.IsLocked)
                {
                    occupied.Add(fighter.CellId);
                    assignments.Add(new PrepPlacementAssignment
                    {
                        FighterId = fighter.Id,
                        CellId = fighter.CellId,
                        UsedFallback = false
                    });
                }
            }

            var unlocked = (snapshot.Fighters ?? Array.Empty<PrepPlacementFighterSnapshot>())
                .Where(f => f.IsCompanion && !f.IsLocked)
                .OrderBy(f => (int)f.Role)
                .ThenBy(f => f.Id)
                .ToList();

            foreach (var companion in unlocked)
            {
                var freeCells = (snapshot.PlacementCellIds ?? Array.Empty<short>())
                    .Where(cell => !occupied.Contains(cell))
                    .Distinct()
                    .ToList();

                if (freeCells.Count == 0)
                {
                    assignments.Add(new PrepPlacementAssignment
                    {
                        FighterId = companion.Id,
                        CellId = companion.CellId,
                        UsedFallback = true
                    });
                    continue;
                }

                var best = freeCells
                    .Select(cell => new
                    {
                        Cell = cell,
                        Score = ScoreCell(cell, companion, snapshot, occupied, canSee)
                    })
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.Cell)
                    .First();

                occupied.Add(best.Cell);
                assignments.Add(new PrepPlacementAssignment
                {
                    FighterId = companion.Id,
                    CellId = best.Cell,
                    UsedFallback = false
                });
            }

            short? suggestion = null;
            int? speaker = null;
            if (!snapshot.SuggestionAlreadySent)
            {
                var player = (snapshot.Fighters ?? Array.Empty<PrepPlacementFighterSnapshot>())
                    .FirstOrDefault(f => f.IsPlayer);
                var companions = (snapshot.Fighters ?? Array.Empty<PrepPlacementFighterSnapshot>())
                    .Where(f => f.IsCompanion)
                    .ToList();
                if (player != null && companions.Count > 0)
                {
                    speaker = companions.Min(c => c.Id);
                    // Suggest a free placement cell only — never a companion's assigned cell.
                    var candidates = (snapshot.PlacementCellIds ?? Array.Empty<short>())
                        .Where(cell => !occupied.Contains(cell) || cell == player.CellId)
                        .Distinct()
                        .ToList();
                    if (candidates.Count > 0)
                    {
                        suggestion = candidates
                            .Select(cell => new
                            {
                                Cell = cell,
                                Score = ScoreCell(cell, player, snapshot, occupied, canSee)
                            })
                            .OrderByDescending(x => x.Score)
                            .ThenBy(x => x.Cell)
                            .First()
                            .Cell;
                    }
                }
            }

            return new PrepPlacementPlan
            {
                CompanionAssignments = assignments,
                PlayerSuggestionCellId = suggestion,
                SpeakerId = speaker
            };
        }

        private static double ScoreCell(
            short cellId,
            PrepPlacementFighterSnapshot fighter,
            PrepPlacementSnapshot snapshot,
            HashSet<short> occupied,
            Func<short, short, bool> canSee)
        {
            var cell = new MapPoint(cellId);
            var enemies = snapshot.EnemyCellIds ?? Array.Empty<short>();
            if (enemies.Count == 0)
                return 0;

            var nearest = enemies.Min(e => (int)cell.ManhattanDistanceTo(new MapPoint(e)));
            var roleScore = ScoreRoleBand(nearest, fighter.PreferredMinRange, fighter.PreferredMaxRange);

            var castScore = 0d;
            foreach (var enemy in enemies)
            {
                var dist = (int)cell.ManhattanDistanceTo(new MapPoint(enemy));
                var reach = fighter.MaxOffensiveRange + Math.Max(0, fighter.MP);
                if (dist <= reach && canSee(cellId, enemy))
                    castScore += 40d;
            }

            var spacingPenalty = 0d;
            var playerPoint = new MapPoint(snapshot.PlayerCellId);
            var toPlayer = (int)cell.ManhattanDistanceTo(playerPoint);
            if (toPlayer == 0)
                spacingPenalty += 25d;
            else if (toPlayer == 1)
                spacingPenalty += 8d;

            foreach (var other in occupied)
            {
                if (other == cellId)
                    continue;
                var d = (int)cell.ManhattanDistanceTo(new MapPoint(other));
                if (d <= 1)
                    spacingPenalty += 12d;
            }

            // Role dominates, then cast T1, then spacing.
            return roleScore * 1000d + castScore * 10d - spacingPenalty;
        }

        private static double ScoreRoleBand(int distance, int min, int max)
        {
            if (distance < 0)
                return 0;
            if (distance >= min && distance <= max)
                return 100d - Math.Abs(((min + max) / 2.0) - distance);
            if (distance < min)
                return 40d - (min - distance) * 8d;
            return 40d - (distance - max) * 6d;
        }
    }
}
