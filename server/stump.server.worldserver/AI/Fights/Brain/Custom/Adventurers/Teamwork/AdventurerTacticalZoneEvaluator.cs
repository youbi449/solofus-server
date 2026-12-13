using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public enum AdventurerTacticalZoneKind
    {
        Trap,
        BombWall,
        Glyph
    }

    public sealed class AdventurerTacticalZoneSnapshot
    {
        private readonly HashSet<short> m_cells;

        public AdventurerTacticalZoneSnapshot(
            short triggerId,
            AdventurerTacticalZoneKind kind,
            int casterTeamId,
            IEnumerable<short> cellIds,
            bool stopsMovement,
            double expectedDamage = 0d,
            double allySafetyPenalty = 0d)
        {
            TriggerId = triggerId;
            Kind = kind;
            CasterTeamId = casterTeamId;
            m_cells = new HashSet<short>(cellIds ?? Enumerable.Empty<short>());
            StopsMovement = stopsMovement;
            ExpectedDamage = Math.Max(0d, expectedDamage);
            AllySafetyPenalty = Math.Max(0d, allySafetyPenalty);
        }

        public short TriggerId { get; }

        public AdventurerTacticalZoneKind Kind { get; }

        public int CasterTeamId { get; }

        public bool StopsMovement { get; }

        public double ExpectedDamage { get; }

        public double AllySafetyPenalty { get; }

        public bool Contains(short cellId) => m_cells.Contains(cellId);
    }

    public sealed class AdventurerTacticalZoneResult
    {
        private AdventurerTacticalZoneResult(
            bool accepted,
            short finalCellId,
            short triggerId,
            AdventurerTacticalZoneKind triggerKind,
            double payoffScore,
            string reason)
        {
            Accepted = accepted;
            FinalCellId = finalCellId;
            TriggerId = triggerId;
            TriggerKind = triggerKind;
            PayoffScore = payoffScore;
            Reason = reason;
        }

        public bool Accepted { get; }

        public short FinalCellId { get; }

        public short TriggerId { get; }

        public AdventurerTacticalZoneKind TriggerKind { get; }

        public double PayoffScore { get; }

        public string Reason { get; }

        public static AdventurerTacticalZoneResult None(short finalCellId)
        {
            return new AdventurerTacticalZoneResult(false, finalCellId, 0, default(AdventurerTacticalZoneKind), 0d, "no allied tactical zone reached");
        }

        public static AdventurerTacticalZoneResult Hit(
            short finalCellId,
            AdventurerTacticalZoneSnapshot zone,
            int targetLifePoints)
        {
            var usefulDamage = Math.Min(zone.ExpectedDamage, Math.Max(0, targetLifePoints));
            var payoff = Math.Max(0d, usefulDamage - zone.AllySafetyPenalty);
            return new AdventurerTacticalZoneResult(
                true,
                finalCellId,
                zone.TriggerId,
                zone.Kind,
                payoff,
                "enemy moved into allied " + zone.Kind
                    + " trigger=" + usefulDamage.ToString("0.0")
                    + " safety=" + zone.AllySafetyPenalty.ToString("0.0"));
        }
    }

    public sealed class AdventurerTacticalZoneEvaluator
    {
        public static AdventurerTacticalZoneResult Evaluate(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context?.Fighter?.Fight?.Map == null
                || candidate?.Semantic == null)
            {
                return AdventurerTacticalZoneResult.None(candidate?.Target?.Cell?.Id ?? 0);
            }

            var carriedEnemy = context.Fighter.GetCarriedActor();
            if (carriedEnemy != null && carriedEnemy.Team == context.Fighter.Team)
                carriedEnemy = null;

            var movement = SelectMovement(candidate.Semantic.Movements, carriedEnemy != null);
            if (movement == null)
                return AdventurerTacticalZoneResult.None(candidate.Target?.Cell?.Id ?? 0);

            var movedEnemy = MovesCarriedEnemy(movement.Type, carriedEnemy != null)
                ? carriedEnemy
                : candidate.Target;
            if (movedEnemy?.Cell == null || movedEnemy.Team == context.Fighter.Team)
                return AdventurerTacticalZoneResult.None(movedEnemy?.Cell?.Id ?? 0);

            var zones = context.Fighter.Fight.GetTriggers()
                .Where(trigger => trigger?.Caster != null
                    && trigger.Caster.Team == context.Fighter.Team
                    && trigger.CanTrigger(movedEnemy)
                    && (trigger.TriggerType & TriggerType.MOVE) != 0)
                .Select(trigger => ToSnapshot(trigger, movedEnemy))
                .Where(snapshot => snapshot != null)
                .ToList();
            if (zones.Count == 0)
                return AdventurerTacticalZoneResult.None(movedEnemy.Cell.Id);

            var casterCell = candidate.MoveCell ?? context.Fighter.Cell;
            var targetPath = ProjectTargetPath(context, candidate, movedEnemy, movement).ToList();
            var casterPath = ProjectCasterPath(context, candidate, movement).ToList();
            var result = EvaluateMovementProjection(
                (int)movedEnemy.Team.Id,
                movement.Type,
                carriedEnemy != null,
                casterCell?.Id,
                candidate.CastCell?.Id,
                targetPath,
                casterPath,
                movedEnemy.LifePoints,
                zones);
            if (!result.Accepted)
                return result;

            candidate.MechanicPayoffEvaluated = true;
            if (result.PayoffScore > candidate.MechanicPayoffScore)
            {
                candidate.MechanicPayoffScore = result.PayoffScore;
                candidate.MechanicPayoffReason = result.Reason;
            }

            return result;
        }

        public static AdventurerTacticalZoneResult EvaluateProjectedPath(
            int actorTeamId,
            IEnumerable<short> pathCellIds,
            IEnumerable<AdventurerTacticalZoneSnapshot> zones,
            int targetLifePoints = 0)
        {
            var path = (pathCellIds ?? Enumerable.Empty<short>()).ToList();
            var alliedZones = (zones ?? Enumerable.Empty<AdventurerTacticalZoneSnapshot>())
                .Where(zone => zone != null && zone.CasterTeamId != actorTeamId)
                .ToList();
            var finalCell = path.Count > 0 ? path[path.Count - 1] : (short)0;
            if (path.Count == 0)
                return AdventurerTacticalZoneResult.None(finalCell);

            foreach (var cellId in path)
            {
                var hit = alliedZones.FirstOrDefault(zone => zone.Contains(cellId));
                if (hit == null)
                    continue;

                finalCell = cellId;
                if (hit.StopsMovement)
                    return AdventurerTacticalZoneResult.Hit(finalCell, hit, targetLifePoints);
            }

            var finalHit = alliedZones.FirstOrDefault(zone => zone.Contains(finalCell));
            return finalHit != null
                ? AdventurerTacticalZoneResult.Hit(finalCell, finalHit, targetLifePoints)
                : AdventurerTacticalZoneResult.None(finalCell);
        }

        public static AdventurerTacticalZoneResult EvaluateMovementProjection(
            int actorTeamId,
            MovementType movementType,
            bool carriesEnemy,
            short? casterStartCellId,
            short? castCellId,
            IEnumerable<short> movedTargetPathCellIds,
            IEnumerable<short> movedCasterPathCellIds,
            int targetLifePoints,
            IEnumerable<AdventurerTacticalZoneSnapshot> zones)
        {
            IEnumerable<short> path;
            switch (movementType)
            {
                case MovementType.Carry:
                    path = Enumerable.Empty<short>();
                    break;
                case MovementType.Throw:
                case MovementType.Teleport:
                    path = carriesEnemy && castCellId.HasValue
                        ? new[] { castCellId.Value }
                        : Enumerable.Empty<short>();
                    break;
                case MovementType.Advance:
                case MovementType.Retreat:
                    path = carriesEnemy
                        && casterStartCellId.HasValue
                        && (movedCasterPathCellIds ?? Enumerable.Empty<short>()).Any()
                        ? new[] { casterStartCellId.Value }
                        : Enumerable.Empty<short>();
                    break;
                default:
                    path = movedTargetPathCellIds ?? Enumerable.Empty<short>();
                    break;
            }

            return EvaluateProjectedPath(actorTeamId, path, zones, targetLifePoints);
        }

        private static AdventurerTacticalZoneSnapshot ToSnapshot(MarkTrigger trigger, Game.Actors.Fight.FightActor movedEnemy)
        {
            AdventurerTacticalZoneKind kind;
            Game.Spells.Spell triggeredSpell;
            if (trigger is Wall)
            {
                kind = AdventurerTacticalZoneKind.BombWall;
                triggeredSpell = trigger.CastedSpell;
            }
            else if (trigger is Trap trap)
            {
                kind = AdventurerTacticalZoneKind.Trap;
                triggeredSpell = trap.TrapSpell;
            }
            else if (trigger is Glyph glyph)
            {
                kind = AdventurerTacticalZoneKind.Glyph;
                triggeredSpell = glyph.GlyphSpell;
            }
            else
                return null;

            var cells = trigger.GetCells().Where(cell => cell != null).ToList();
            var semantic = SpellSemanticCache.Get(triggeredSpell);
            var expectedDamage = AdventurerDamageEstimator.Estimate(semantic, trigger.Caster, movedEnemy);
            var allySafetyPenalty = semantic != null && semantic.TargetsAllies
                ? trigger.Caster.Team.GetAllFighters()
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && ally.Cell != null
                        && cells.Any(cell => cell.Id == ally.Cell.Id))
                    .Sum(ally => (double)AdventurerDamageEstimator.Estimate(semantic, trigger.Caster, ally))
                : 0d;

            return new AdventurerTacticalZoneSnapshot(
                trigger.Id,
                kind,
                (int)trigger.Caster.Team.Id,
                cells.Select(cell => cell.Id),
                trigger.StopMovement,
                expectedDamage,
                allySafetyPenalty);
        }

        private static MovementEffectSemantic SelectMovement(
            IEnumerable<MovementEffectSemantic> movements,
            bool carriesEnemy)
        {
            var supported = (movements ?? Enumerable.Empty<MovementEffectSemantic>())
                .Where(effect => effect != null && IsSupported(effect.Type))
                .ToList();
            if (carriesEnemy)
            {
                var carriedMovement = supported.FirstOrDefault(effect =>
                    effect.Type == MovementType.Throw
                    || effect.Type == MovementType.Teleport
                    || effect.Type == MovementType.Advance
                    || effect.Type == MovementType.Retreat);
                if (carriedMovement != null)
                    return carriedMovement;
            }

            return supported.FirstOrDefault();
        }

        private static bool IsSupported(MovementType type)
        {
            return type == MovementType.Teleport
                || type == MovementType.Push
                || type == MovementType.Pull
                || type == MovementType.Attract
                || type == MovementType.Repel
                || type == MovementType.SwitchPosition
                || type == MovementType.Carry
                || type == MovementType.Throw
                || type == MovementType.Advance
                || type == MovementType.Retreat;
        }

        private static bool MovesCarriedEnemy(MovementType type, bool carriesEnemy)
        {
            return carriesEnemy
                && (type == MovementType.Throw
                    || type == MovementType.Teleport
                    || type == MovementType.Advance
                    || type == MovementType.Retreat);
        }

        private static IEnumerable<short> ProjectTargetPath(
            AdventurerContext context,
            AdventurerCandidate candidate,
            Game.Actors.Fight.FightActor movedEnemy,
            MovementEffectSemantic movement)
        {
            if (MovesCarriedEnemy(movement.Type, context.Fighter.GetCarriedActor() == movedEnemy)
                || movement.Type == MovementType.Carry
                || movement.Type == MovementType.Advance
                || movement.Type == MovementType.Retreat)
            {
                yield break;
            }

            var targetPoint = movedEnemy.Position.Point;
            var casterCell = candidate.MoveCell ?? context.Fighter.Cell;
            if (casterCell == null)
                yield break;

            if (movement.Type == MovementType.SwitchPosition)
            {
                yield return casterCell.Id;
                yield break;
            }

            var casterPoint = new MapPoint(casterCell);
            var direction = movement.Type == MovementType.Pull || movement.Type == MovementType.Attract
                ? targetPoint.OrientationTo(casterPoint)
                : casterPoint.OrientationTo(targetPoint);
            var distance = System.Math.Max(1, movement.Distance);
            var current = targetPoint;
            for (var step = 0; step < distance; step++)
            {
                var next = current.GetCellInDirection(direction, 1);
                if (next == null
                    || next.CellId < 0
                    || next.CellId >= context.Fighter.Fight.Map.Cells.Length)
                    yield break;

                var cell = context.Fighter.Fight.Map.Cells[next.CellId];
                if (cell == null || !cell.Walkable || cell.NonWalkableDuringFight
                    || !context.Fighter.Fight.IsCellFree(cell))
                    yield break;

                yield return cell.Id;
                current = next;
            }
        }

        private static IEnumerable<short> ProjectCasterPath(
            AdventurerContext context,
            AdventurerCandidate candidate,
            MovementEffectSemantic movement)
        {
            if (movement.Type != MovementType.Advance
                && movement.Type != MovementType.Retreat)
            {
                yield break;
            }

            var casterCell = candidate.MoveCell ?? context.Fighter.Cell;
            var referenceCell = candidate.CastCell ?? candidate.Target?.Cell;
            if (casterCell == null || referenceCell == null || casterCell.Id == referenceCell.Id)
                yield break;

            var casterPoint = new MapPoint(casterCell);
            var referencePoint = new MapPoint(referenceCell);
            var direction = movement.Type == MovementType.Advance
                ? casterPoint.OrientationTo(referencePoint)
                : referencePoint.OrientationTo(casterPoint);
            var distance = Math.Max(1, movement.Distance);
            var current = casterPoint;
            for (var step = 0; step < distance; step++)
            {
                var next = current.GetCellInDirection(direction, 1);
                if (next == null
                    || next.CellId < 0
                    || next.CellId >= context.Fighter.Fight.Map.Cells.Length)
                {
                    yield break;
                }

                var cell = context.Fighter.Fight.Map.Cells[next.CellId];
                if (cell == null
                    || !cell.Walkable
                    || cell.NonWalkableDuringFight
                    || !context.Fighter.Fight.IsCellFree(cell))
                {
                    yield break;
                }

                yield return cell.Id;
                current = next;
            }
        }
    }
}
