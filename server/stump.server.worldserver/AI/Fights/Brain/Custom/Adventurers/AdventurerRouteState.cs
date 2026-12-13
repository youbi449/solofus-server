using System;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Keeps the current multi-turn attack objective for one Adventurer fight.
    /// The path is deliberately not stored: it must be rebuilt from the cell
    /// actually reached on every turn.
    /// </summary>
    public sealed class AdventurerRouteState
    {
        public const string FightStateKey = "adventurer-route-state";

        public double TargetId { get; private set; }

        public short TargetCellId { get; private set; } = -1;

        public short ObjectiveCellId { get; private set; } = -1;

        public bool HasObjective => TargetId != 0d && ObjectiveCellId >= 0;

        public bool ShouldReplanForNoProgress { get; private set; }

        private int m_lastObjectiveDistance = -1;
        private int m_noProgressTurns;

        public void BeginTurn(double targetId, short targetCellId)
        {
            if (!SameTarget(targetId, targetCellId))
                Clear();

            TargetId = targetId;
            TargetCellId = targetCellId;
        }

        public void SetObjective(double targetId, short targetCellId, short objectiveCellId)
        {
            TargetId = targetId;
            TargetCellId = targetCellId;
            ObjectiveCellId = objectiveCellId;
            m_lastObjectiveDistance = -1;
            m_noProgressTurns = 0;
            ShouldReplanForNoProgress = false;
        }

        public void RecordObjectiveDistance(int objectiveDistance)
        {
            if (objectiveDistance < 0)
                return;

            // The caller supplies the real path cost when it is available.
            // Manhattan distance is only a fallback; a detour can temporarily
            // increase it while still getting closer on the walkable route.
            if (m_lastObjectiveDistance >= 0 && objectiveDistance >= m_lastObjectiveDistance)
                m_noProgressTurns++;
            else
                m_noProgressTurns = 0;

            m_lastObjectiveDistance = objectiveDistance;
            ShouldReplanForNoProgress = m_noProgressTurns >= 2;
        }

        public void Clear()
        {
            TargetId = 0d;
            TargetCellId = -1;
            ObjectiveCellId = -1;
            m_lastObjectiveDistance = -1;
            m_noProgressTurns = 0;
            ShouldReplanForNoProgress = false;
        }

        private bool SameTarget(double targetId, short targetCellId)
        {
            return Math.Abs(TargetId - targetId) < double.Epsilon
                && TargetCellId == targetCellId;
        }
    }
}
