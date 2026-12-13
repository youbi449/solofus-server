namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class ZobalTacticalRules
    {
        public static bool ShouldOpenPlastron(int round, int nearbyAllies)
        {
            return round <= 1 && nearbyAllies > 0;
        }

        public static bool ShouldUseTargetShield(double healthRatio)
        {
            return healthRatio <= 0.50d;
        }

        public static bool ShouldTryAlternateMask(
            bool hasActiveMask,
            bool hasAlternateAttack,
            bool alreadyChangedMask)
        {
            // An active mask may still be the wrong mask for the dominant
            // attack. Allow one bounded switch when another mask has a
            // candidate attack, then let the normal planner continue.
            return hasAlternateAttack && !alreadyChangedMask;
        }

        public static bool IsAutomaticUtilityAllowed(int spellId)
        {
            return true;
        }

        public static bool ShouldAllowSemanticAction(
            bool isDirectOffense,
            bool isAutomaticUtilityAllowed)
        {
            return !isDirectOffense && isAutomaticUtilityAllowed;
        }

        public static bool ShouldUseProgressFallback(
            bool hasActionSucceeded,
            bool hasMovementAwaitingAction,
            int actionPoints,
            int movementPoints,
            bool alreadyAttempted)
        {
            return !alreadyAttempted
                && !hasActionSucceeded
                && !hasMovementAwaitingAction
                && actionPoints > 0
                && movementPoints > 0;
        }
    }
}
