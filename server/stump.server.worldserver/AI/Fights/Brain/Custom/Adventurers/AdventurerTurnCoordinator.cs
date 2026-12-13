namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Owns the order of movement and actions during one adventurer turn.
    /// A second movement is valid only after a successful action. Once the
    /// rotation has finished, a fallback cannot replace a turn that already
    /// had movement or an action.
    /// </summary>
    public sealed class AdventurerTurnCoordinator
    {
        private bool m_rotationPhaseClosed;
        private bool m_hasMovement;
        private bool m_hasAction;
        private bool m_movementAwaitingAction;

        public short StartCellId { get; private set; }

        public int StartAp { get; private set; }

        public int StartMp { get; private set; }

        public bool HasMovement => m_hasMovement;

        public bool HasAction => m_hasAction;

        public bool HasImmediateProgress { get; private set; }

        public bool MovementRequiresAction { get; private set; }

        public string LastMovementReason { get; private set; }

        public bool HasActivity => m_hasMovement || m_hasAction;

        public bool CanPlanMovement => !m_movementAwaitingAction;

        public bool RotationPhaseClosed => m_rotationPhaseClosed;

        public void BeginTurn(short startCellId, int startAp, int startMp)
        {
            StartCellId = startCellId;
            StartAp = startAp;
            StartMp = startMp;
            m_rotationPhaseClosed = false;
            m_hasMovement = false;
            m_hasAction = false;
            HasImmediateProgress = false;
            m_movementAwaitingAction = false;
            MovementRequiresAction = false;
            LastMovementReason = null;
        }

        public void CloseRotationPhase()
        {
            m_rotationPhaseClosed = true;
        }

        public bool CanRequestMovement(AdventurerDecisionTrace trace, string reason)
        {
            if (m_movementAwaitingAction
                || trace?.HasMovementAwaitingAction == true)
            {
                trace?.Info(
                    "Turn",
                    $"movement rejected reason={reason ?? "unknown"}: action required after previous movement");
                return false;
            }

            if (m_rotationPhaseClosed && HasActivity)
            {
                trace?.Info(
                    "Turn",
                    $"movement rejected reason={reason ?? "unknown"}: rotation already produced the turn plan");
                return false;
            }

            return true;
        }

        public void RecordMovement(string reason = null)
        {
            m_hasMovement = true;
            m_movementAwaitingAction = true;
            LastMovementReason = reason;
            MovementRequiresAction = RequiresActionAfterMovement(reason);
        }

        public void RecordAction(bool immediateProgress = true)
        {
            m_hasAction = true;
            HasImmediateProgress = HasImmediateProgress || immediateProgress;
            m_movementAwaitingAction = false;
        }

        public void PreparePositionOnlyReplan()
        {
            // The next plan still belongs to this turn. It must be allowed to
            // request movement again after the previous plan only repositioned.
            m_movementAwaitingAction = false;
        }

        public static bool RequiresActionAfterMovement(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return true;

            var normalized = reason.Trim().ToLowerInvariant();
            return !normalized.Contains("escape")
                && !normalized.Contains("flee")
                && !normalized.Contains("safe")
                && !normalized.Contains("reposition")
                && !normalized.Contains("portal")
                && !normalized.Contains("keep distance")
                && !normalized.Contains("hold_position")
                && !normalized.Contains("setup");
        }

        public static bool IsProvenProgressMovement(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return false;

            var normalized = reason.Trim().ToLowerInvariant();
            return normalized.Contains("target_progress")
                || normalized.Contains("progress_reengage")
                || normalized.Contains("attack_preparation")
                || normalized == "reengage";
        }
    }
}
