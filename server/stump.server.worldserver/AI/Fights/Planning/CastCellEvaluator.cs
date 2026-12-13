using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class CastCellEvaluation
    {
        public CastCellEvaluation(
            Cell cell,
            Path path,
            int distanceToTarget,
            int usefulRangePenalty,
            bool isThreatened,
            bool hostileTrigger,
            bool preservesDamageActionRange,
            int pathCost,
            int minThreatDistance,
            double score)
        {
            Cell = cell;
            Path = path;
            DistanceToTarget = distanceToTarget;
            UsefulRangePenalty = usefulRangePenalty;
            IsThreatened = isThreatened;
            HostileTrigger = hostileTrigger;
            PreservesDamageActionRange = preservesDamageActionRange;
            PathCost = pathCost;
            MinThreatDistance = minThreatDistance;
            Score = score;
        }

        public Cell Cell { get; }
        public Path Path { get; }
        public int DistanceToTarget { get; }
        public int UsefulRangePenalty { get; }
        public bool IsThreatened { get; }
        public bool HostileTrigger { get; }
        public bool PreservesDamageActionRange { get; }
        public int PathCost { get; }
        public int MinThreatDistance { get; }
        public double Score { get; }
    }

    public sealed class CastCellEvaluator
    {
        public CastCellEvaluation Evaluate(KitingRequest request, Cell cell, MapPoint point, Path path, EnemyMovementThreatMap threatMap)
        {
            if (request == null || !request.IsValid || cell == null || point == null)
                return null;

            var actor = request.Actor;
            var spell = request.Candidate.Spell;
            var targetCell = request.Candidate.TargetCell;
            var level = spell.CurrentSpellLevel;
            var isCurrentCell = actor.Cell != null && cell.Id == actor.Cell.Id;

            if (!isCurrentCell && request.IsUsableMoveDestination != null && !request.IsUsableMoveDestination(cell))
                return null;

            var spellRange = (int)actor.GetSpellRange(level);
            var minRange = Math.Max(0, (int)level.MinRange);
            var targetPoint = new MapPoint(targetCell);
            var distance = GetSpellDistance(level, point, targetPoint);
            var lanceCenteredCast = actor.IsForgelanceLanceCenteredCast(spell, targetPoint);

            if (!lanceCenteredCast && (distance < minRange || distance > spellRange))
                return null;
            if (!actor.IsInCastZone(level, point, targetCell, spell))
                return null;
            if (level.CastTestLos && !request.Fight.CanBeSeen(targetCell, cell))
                return null;

            if (isCurrentCell)
            {
                path = Path.GetEmptyPath(actor.Map, actor.Cell);
            }
            else
            {
                if (path == null || path.IsEmpty() || path.MPCost > actor.MP)
                    return null;
                if (request.IsAllowedMovePath != null && !request.IsAllowedMovePath(path))
                    return null;
                if (request.CanCastAfterTackle != null && !request.CanCastAfterTackle(spell, cell, path))
                    return null;

                var unsafeEndCell = request.WouldLeaveNoReliableEndTurnEscape != null
                    && request.WouldLeaveNoReliableEndTurnEscape(cell, path);
                var hasPostCastFleeBudget = request.HasPostCastFleeBudget != null
                    && request.HasPostCastFleeBudget(cell, path);
                var landsOnHostileTrigger = request.IsHostileTriggerCell != null
                    && request.IsHostileTriggerCell(cell);
                var immediateMeleeThreat = request.IsImmediateMeleeThreatCell != null
                    && request.IsImmediateMeleeThreatCell(cell);
                if (unsafeEndCell
                    && (landsOnHostileTrigger
                        || immediateMeleeThreat && !hasPostCastFleeBudget
                        || !request.AllowNonIdealPlannedDamageCast && !hasPostCastFleeBudget))
                    return null;
            }

            var castInfo = new SpellCastInformations(actor, spell, targetCell) { CastCell = cell };
            if (request.CanCastSpell != null && request.CanCastSpell(castInfo) != SpellCastResult.OK)
                return null;

            if (request.WouldCauseFriendlyFireFromCastCell != null && request.WouldCauseFriendlyFireFromCastCell(cell))
                return null;

            var isThreatened = threatMap != null && threatMap.Contains(cell.Id);
            var hostileTrigger = request.IsHostileTriggerCell != null && request.IsHostileTriggerCell(cell);
            var hostileTriggers = request.Fight?.GetTriggers()
                .Where(t => t.Caster != null && t.Caster.Team != actor.Team)
                .ToList();
            var preservesDamageActionRange = request.PreservesDamageActionRange == null || request.PreservesDamageActionRange(cell);
            var pathCost = path?.MPCost ?? 0;
            var minThreatDistance = GetMinDistance(point, threatMap != null ? threatMap.ThreatPoints : Enumerable.Empty<MapPoint>());
            var usefulRangePenalty = GetUsefulRangePenalty(distance, minRange, spellRange, request.Settings);
            var score = Score(request, distance, spellRange, usefulRangePenalty, isThreatened, hostileTrigger, preservesDamageActionRange, pathCost, minThreatDistance, isCurrentCell, hostileTriggers, point);

            return new CastCellEvaluation(cell, path, distance, usefulRangePenalty, isThreatened, hostileTrigger, preservesDamageActionRange, pathCost, minThreatDistance, score);
        }

        private static bool IsCellAdjacentToTrigger(MapPoint cellPoint, Stump.Server.WorldServer.Game.Fights.Triggers.MarkTrigger trigger)
        {
            if (cellPoint == null || trigger == null || trigger.CenterCell == null)
                return false;
            var dist = cellPoint.ManhattanDistanceTo(new MapPoint(trigger.CenterCell));
            return dist <= 1;
        }

        private static double Score(
            KitingRequest request,
            int distance,
            int spellRange,
            int usefulRangePenalty,
            bool isThreatened,
            bool hostileTrigger,
            bool preservesDamageActionRange,
            int pathCost,
            int minThreatDistance,
            bool isCurrentCell,
            System.Collections.Generic.IList<Stump.Server.WorldServer.Game.Fights.Triggers.MarkTrigger> hostileTriggers,
            MapPoint point)
        {
            var settings = request.Settings;
            var score = 1000d + request.Candidate.DamageScore * 100d;
            score -= usefulRangePenalty * (settings.IsBacklineProfile ? 70d : 45d);

            if (isThreatened)
            {
                var threatPenalty = settings.Profile == CombatRangeProfile.Melee ? 100d
                    : settings.IsBacklineProfile || settings.IsSetupProfile ? 900d
                    : 350d;
                score -= threatPenalty;
            }

            // Bonus for cells that avoid hostile glyphs entirely. The brain should actively
            // prefer staying out of enemy trap zones, even if the cell is otherwise safe.
            if (hostileTriggers != null && !hostileTrigger)
            {
                var adjacentHostileTriggers = hostileTriggers.Count(t => IsCellAdjacentToTrigger(point, t));
                if (adjacentHostileTriggers == 0)
                    score += 40d;
                else
                    score -= adjacentHostileTriggers * 25d;
            }
            if (hostileTrigger)
                score -= 1000d;

            score += preservesDamageActionRange ? 100d : -120d;

            if (minThreatDistance != int.MaxValue)
                score += Math.Min(minThreatDistance, 6) * 12d;

            score -= pathCost * (settings.IsBacklineProfile ? 10d : 18d);

            if (isCurrentCell)
            {
                if (settings.IsBacklineProfile)
                {
                    score -= 80d;
                    if (distance >= spellRange - 1)
                        score += 110d;
                }
                else
                {
                    score += 25d;
                }
            }

            return score;
        }

        private static int GetUsefulRangePenalty(int distance, int minRange, int spellRange, KitingSettings settings)
        {
            if (settings == null || !settings.PreferMaxSpellRange)
                return 0;

            var preferredRange = Math.Max(minRange, spellRange);
            return Math.Abs(distance - preferredRange);
        }

        private static int GetSpellDistance(SpellLevelTemplate level, MapPoint from, MapPoint to)
        {
            var distance = (int)from.ManhattanDistanceTo(to);
            if (level.CastInDiagonal)
                distance = (int)from.EuclideanDistanceTo(to);
            return distance;
        }

        internal static int GetMinDistance(MapPoint point, System.Collections.Generic.IEnumerable<MapPoint> targets)
        {
            var min = int.MaxValue;
            if (point == null || targets == null)
                return min;

            foreach (var target in targets)
            {
                if (target == null)
                    continue;

                min = Math.Min(min, (int)point.ManhattanDistanceTo(target));
            }

            return min;
        }
    }
}
