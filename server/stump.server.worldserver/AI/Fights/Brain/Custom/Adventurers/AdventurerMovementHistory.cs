using System;
using System.Collections.Generic;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public enum AdventurerMoveDirection
    {
        None,
        Approach,
        Retreat,
        Lateral
    }

    public sealed class AdventurerMovementHistory
    {
        public const string FightStateKey = "adventurer-movement-history";

        private const int MaxTrackedMoves = 10;
        private readonly HashSet<short> m_visitedCells = new HashSet<short>();
        private readonly Queue<short> m_visitedCellsOrder = new Queue<short>();
        private double? m_tacticalTargetId;
        private short? m_tacticalTargetCellId;
        private short? m_lastMoveSourceCellId;
        private short? m_lastMoveDestinationCellId;
        private bool m_offensiveMovementAwaitingAction;
        private AdventurerMoveDirection m_lastDirection = AdventurerMoveDirection.None;
        private int m_lastDirectionEnemyDistance = -1;

        public AdventurerMoveDirection LastDirection => m_lastDirection;

        public void BeginTurn(bool previousTurnSpentAp, double tacticalTargetId, short tacticalTargetCellId = -1)
        {
            // The action-after-move contract is only valid inside one turn.
            // Keeping it for the next turn traps a melee fighter one cell away
            // from its target: it cannot approach again and cannot cast yet.
            m_offensiveMovementAwaitingAction = false;

            var targetChanged = m_tacticalTargetId.HasValue && m_tacticalTargetId.Value != tacticalTargetId;
            var targetCellChanged = m_tacticalTargetCellId.HasValue
                && m_tacticalTargetCellId.Value != tacticalTargetCellId;
            // Only a change of the targeted enemy invalidates the anti-oscillation
            // history. A target that merely moved or AP spent last turn is the
            // normal case and must not wipe it.
            if (targetChanged)
            {
                ClearVisitedCells();
                m_lastDirection = AdventurerMoveDirection.None;
                m_lastDirectionEnemyDistance = -1;
            }

            if (targetChanged || targetCellChanged)
            {
                m_offensiveMovementAwaitingAction = false;
                m_lastMoveSourceCellId = null;
                m_lastMoveDestinationCellId = null;
            }

            m_tacticalTargetId = tacticalTargetId;
            m_tacticalTargetCellId = tacticalTargetCellId;
        }

        public void MarkProgress()
        {
            ClearVisitedCells();
            m_offensiveMovementAwaitingAction = false;
        }

        public bool CanRequestMovement(string reason, bool hasBoundAction)
        {
            if (!m_offensiveMovementAwaitingAction)
                return true;

            if (hasBoundAction)
                return true;

            return !AdventurerTurnCoordinator.RequiresActionAfterMovement(reason)
                || AdventurerTurnCoordinator.IsProvenProgressMovement(reason);
        }

        public void RecordTurnOutcome(bool hadMovement, bool hadAction, bool movementRequiresAction)
        {
            if (hadAction)
            {
                m_offensiveMovementAwaitingAction = false;
                return;
            }

            if (hadMovement && movementRequiresAction)
                m_offensiveMovementAwaitingAction = true;
        }

        public void RecordNoProgress()
        {
            ClearVisitedCells();
            m_lastMoveSourceCellId = null;
            m_lastMoveDestinationCellId = null;
        }

        public void RecordIdleTurn(
            bool actionPointsUnchanged,
            bool movementPointsUnchanged,
            bool cellUnchanged)
        {
            if (actionPointsUnchanged && movementPointsUnchanged && cellUnchanged)
                RecordNoProgress();
        }

        public bool CanVisit(short cellId)
        {
            return !m_visitedCells.Contains(cellId);
        }

        public bool CanVisitForBoundAction(short cellId, bool hasBoundAction)
        {
            return hasBoundAction || CanVisit(cellId);
        }

        public bool CanVisitForProgress(short cellId, string reason, bool hasBoundAction)
        {
            return IsProvenProgress(reason)
                || CanVisitForBoundAction(cellId, hasBoundAction);
        }

        public void RecordMove(short sourceCellId, short destinationCellId)
        {
            TrackVisitedCell(sourceCellId);
            TrackVisitedCell(destinationCellId);
            m_lastMoveSourceCellId = sourceCellId;
            m_lastMoveDestinationCellId = destinationCellId;
        }

        public void RecordPath(IEnumerable<short> pathCellIds)
        {
            if (pathCellIds == null)
                return;

            short? previousCellId = null;
            foreach (var cellId in pathCellIds)
            {
                TrackVisitedCell(cellId);
                if (previousCellId.HasValue)
                {
                    m_lastMoveSourceCellId = previousCellId.Value;
                    m_lastMoveDestinationCellId = cellId;
                }

                previousCellId = cellId;
            }
        }

        public void RecordMoveDirection(AdventurerMoveDirection direction, int nearestEnemyDistance)
        {
            // Only significant moves set the directional memory: a lateral
            // shuffle carries no commitment and must not arm the flip penalty.
            if (direction == AdventurerMoveDirection.None || direction == AdventurerMoveDirection.Lateral)
                return;

            m_lastDirection = direction;
            m_lastDirectionEnemyDistance = nearestEnemyDistance;
        }

        public bool IsDirectionFlip(AdventurerMoveDirection candidateDirection, int currentNearestEnemyDistance)
        {
            if (m_lastDirection == AdventurerMoveDirection.None
                || candidateDirection == AdventurerMoveDirection.None
                || candidateDirection == AdventurerMoveDirection.Lateral
                || candidateDirection == m_lastDirection)
            {
                return false;
            }

            // The memory is only valid against the same board: if the nearest
            // enemy moved two cells or more since the direction was set, the
            // situation changed materially and flipping is legitimate.
            if (m_lastDirectionEnemyDistance >= 0
                && currentNearestEnemyDistance >= 0
                && Math.Abs(currentNearestEnemyDistance - m_lastDirectionEnemyDistance) >= 2)
            {
                return false;
            }

            return true;
        }

        public bool WouldReverse(short sourceCellId, short destinationCellId)
        {
            return m_lastMoveDestinationCellId == sourceCellId
                && m_lastMoveSourceCellId == destinationCellId;
        }

        public bool WouldReverseForBoundAction(
            short sourceCellId,
            short destinationCellId,
            bool hasBoundAction)
        {
            return !hasBoundAction && WouldReverse(sourceCellId, destinationCellId);
        }

        public bool CanFollowImmediateMove(
            short sourceCellId,
            short destinationCellId,
            string reason,
            bool hasBoundAction)
        {
            return IsProvenProgress(reason)
                || !WouldReverseForBoundAction(
                    sourceCellId,
                    destinationCellId,
                    hasBoundAction);
        }

        public bool WouldReversePath(IEnumerable<short> pathCellIds)
        {
            if (pathCellIds == null)
                return false;

            short? previousCellId = null;
            foreach (var cellId in pathCellIds)
            {
                if (previousCellId.HasValue && WouldReverse(previousCellId.Value, cellId))
                    return true;

                previousCellId = cellId;
            }

            return false;
        }

        public bool CanFollowPath(IEnumerable<short> pathCellIds, string reason)
        {
            return IsProvenProgress(reason)
                || !WouldReversePath(pathCellIds);
        }

        private static bool IsProvenProgress(string reason)
        {
            return AdventurerTurnCoordinator.IsProvenProgressMovement(reason);
        }

        private void ClearVisitedCells()
        {
            m_visitedCells.Clear();
            m_visitedCellsOrder.Clear();
        }

        private void TrackVisitedCell(short cellId)
        {
            if (!m_visitedCells.Add(cellId))
                return;

            m_visitedCellsOrder.Enqueue(cellId);
            while (m_visitedCellsOrder.Count > MaxTrackedMoves * 2)
                m_visitedCells.Remove(m_visitedCellsOrder.Dequeue());
        }
    }
}
