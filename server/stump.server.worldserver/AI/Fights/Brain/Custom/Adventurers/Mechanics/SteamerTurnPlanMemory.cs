using System.Collections.Generic;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SteamerTurnPlanMemory
    {
        public const string FightStateKey = "steamer-turn-plan-memory";

        private readonly HashSet<short> m_visitedCells = new HashSet<short>();
        private string m_planSignature;
        private string m_intentBoardSignature;
        private SteamerTacticalEvaluation m_intent;

        public void BeginTurn(
            int targetId,
            string networkSignature,
            string plannedAction)
        {
            var signature = string.Format(
                "{0}:{1}:{2}",
                targetId,
                networkSignature ?? string.Empty,
                plannedAction ?? string.Empty);

            // Spending AP on a secondary action is not enough to restart the
            // movement plan. Only a real plan change (target, network or
            // intended action) may clear the anti-loop memory.
            if (!string.Equals(m_planSignature, signature))
            {
                m_visitedCells.Clear();
                m_planSignature = signature;
            }
        }

        public bool CanVisit(short cellId)
        {
            return !m_visitedCells.Contains(cellId);
        }

        public void RecordMove(short sourceCellId, short destinationCellId)
        {
            m_visitedCells.Add(sourceCellId);
            m_visitedCells.Add(destinationCellId);
        }

        public void MarkProgress()
        {
            m_visitedCells.Clear();
        }

        public void RememberIntent(
            string boardSignature,
            SteamerTacticalEvaluation intent)
        {
            if (string.IsNullOrWhiteSpace(boardSignature)
                || intent == null
                || !intent.UseMechanic)
            {
                ClearIntent();
                return;
            }

            m_intentBoardSignature = boardSignature;
            m_intent = Copy(intent);
        }

        public bool TryGetIntent(
            string boardSignature,
            out SteamerTacticalEvaluation intent)
        {
            intent = null;
            if (m_intent == null)
                return false;

            if (!string.Equals(m_intentBoardSignature, boardSignature))
            {
                ClearIntent();
                return false;
            }

            intent = Copy(m_intent);
            return true;
        }

        public void ClearIntent()
        {
            m_intentBoardSignature = null;
            m_intent = null;
        }

        private static SteamerTacticalEvaluation Copy(SteamerTacticalEvaluation source)
        {
            return new SteamerTacticalEvaluation
            {
                UseMechanic = source.UseMechanic,
                Kind = source.Kind,
                SpellId = source.SpellId,
                CastCellId = source.CastCellId,
                TargetId = source.TargetId,
                TurretId = source.TurretId,
                FollowUpSpellId = source.FollowUpSpellId,
                FollowUpApCost = source.FollowUpApCost,
                Advantage = source.Advantage,
                ProjectedValue = source.ProjectedValue,
                Reason = source.Reason,
                IntentSignature = source.IntentSignature
            };
        }
    }
}
