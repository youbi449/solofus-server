using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingPlanner
    {
        private readonly ThreatMapBuilder m_threatMapBuilder;
        private readonly CastCellEvaluator m_castCellEvaluator;
        private readonly EndTurnCellEvaluator m_endTurnCellEvaluator;

        public KitingPlanner()
            : this(new ThreatMapBuilder(), new CastCellEvaluator(), new EndTurnCellEvaluator())
        {
        }

        public KitingPlanner(ThreatMapBuilder threatMapBuilder, CastCellEvaluator castCellEvaluator, EndTurnCellEvaluator endTurnCellEvaluator)
        {
            m_threatMapBuilder = threatMapBuilder ?? new ThreatMapBuilder();
            m_castCellEvaluator = castCellEvaluator ?? new CastCellEvaluator();
            m_endTurnCellEvaluator = endTurnCellEvaluator ?? new EndTurnCellEvaluator();
        }

        public KitingPlan BuildBestPlan(KitingRequest request)
        {
            if (request == null || !request.IsValid || request.Actor.Cell == null)
                return null;

            var enemies = GetEnemies(request).ToList();
            var threatMap = m_threatMapBuilder.Build(request.Fight, request.Actor, enemies);
            var candidates = new List<CastCellEvaluation>();

            var current = m_castCellEvaluator.Evaluate(
                request,
                request.Actor.Cell,
                request.Actor.Position.Point,
                null,
                threatMap);
            if (current != null)
                candidates.Add(current);

            foreach (var point in request.Environment.GetMoveZone()
                .Where(point => point != null && point.CellId != request.Actor.Cell.Id)
                .GroupBy(point => point.CellId)
                .Select(group => group.First()))
            {
                if (point.CellId < 0 || point.CellId >= request.Actor.Map.Cells.Length)
                    continue;

                var cell = request.Actor.Map.Cells[point.CellId];
                var path = request.Environment.Pathfinding.FindPath(request.Actor.Position.Cell.Id, cell.Id, false);
                var candidate = m_castCellEvaluator.Evaluate(request, cell, point, path, threatMap);
                if (candidate != null)
                    candidates.Add(candidate);
            }

            if (!candidates.Any())
                return null;

            var safeCandidates = candidates
                .Where(candidate => !candidate.IsThreatened && !candidate.HostileTrigger)
                .ToList();
            if (safeCandidates.Any() && ShouldPreferSafeCells(request.Settings))
                candidates = safeCandidates;

            var best = candidates
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.PathCost)
                .ThenByDescending(candidate => candidate.DistanceToTarget)
                .FirstOrDefault();

            if (best == null)
                return null;

            var spellRange = (int)request.Actor.GetSpellRange(request.Candidate.Spell.CurrentSpellLevel);
            var desiredEndRange = Math.Max(request.Settings.MinimumEndDistanceFromEnemy, spellRange);
            var safetyPolicy = ResolveSafetyPolicy(request.Settings);
            var reason = string.Format(
                "spell={0} targetCell={1} cell={2} dist={3} threatened={4} trigger={5} keepsRange={6} mpCost={7} score={8}",
                request.Candidate.Spell.Name,
                request.Candidate.TargetCell.Id,
                best.Cell.Id,
                best.DistanceToTarget,
                best.IsThreatened,
                best.HostileTrigger,
                best.PreservesDamageActionRange,
                best.PathCost,
                best.Score);

            return new KitingPlan(
                request.Candidate.Spell,
                request.Candidate.Target,
                request.Candidate.TargetCell,
                best.Cell,
                best.Path,
                best.DistanceToTarget,
                desiredEndRange,
                safetyPolicy,
                best.Score,
                reason);
        }

        public KitingEndMovePlan BuildEndMove(KitingRequest request, PendingKitingEndMove pending)
        {
            if (request == null || !request.IsValid || pending == null)
                return null;

            var enemies = GetEnemies(request).ToList();
            if (!enemies.Any())
                return null;

            var threatMap = m_threatMapBuilder.Build(request.Fight, request.Actor, enemies);
            return m_endTurnCellEvaluator.FindBestEndMove(request, pending, threatMap, enemies);
        }

        private static IEnumerable<FightActor> GetEnemies(KitingRequest request)
        {
            return request.Fight.GetAllFighters()
                .Where(fighter => fighter != null && fighter.IsAlive() && fighter.Team != request.Actor.Team && fighter.Cell != null);
        }

        private static bool ShouldPreferSafeCells(KitingSettings settings)
        {
            return settings != null
                && (settings.Profile == CombatRangeProfile.LongRange
                    || settings.Profile == CombatRangeProfile.Support);
        }

        private static KitingSafetyPolicy ResolveSafetyPolicy(KitingSettings settings)
        {
            if (settings == null || settings.Profile == CombatRangeProfile.Melee)
                return KitingSafetyPolicy.None;
            if (settings.PreferBreakLineOfSightAfterCast)
                return KitingSafetyPolicy.BreakLineOfSight;
            if (settings.AvoidEnemyNextTurnMelee)
                return KitingSafetyPolicy.AvoidMelee;
            return KitingSafetyPolicy.PreserveRange;
        }
    }
}
