using System;
using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public enum AdventurerTurnPlanExecutionOutcome
    {
        None,
        NoPlan,
        Executed,
        ReplanRequired,
        RuntimeRejected,
        Positioned
    }

    public sealed class AdventurerTurnPlanExecutionResult
    {
        public AdventurerTurnPlanExecutionResult(
            bool replanRequired,
            int executedActionCount,
            bool moved,
            bool positioned = false,
            AdventurerTurnPlanExecutionOutcome outcome = AdventurerTurnPlanExecutionOutcome.None,
            string reason = null)
        {
            ReplanRequired = replanRequired;
            ExecutedActionCount = executedActionCount;
            Moved = moved;
            Positioned = positioned;
            Outcome = outcome != AdventurerTurnPlanExecutionOutcome.None
                ? outcome
                : replanRequired
                    ? AdventurerTurnPlanExecutionOutcome.ReplanRequired
                    : executedActionCount > 0 || moved
                        ? AdventurerTurnPlanExecutionOutcome.Executed
                        : AdventurerTurnPlanExecutionOutcome.None;
            Reason = reason;
        }

        public bool ReplanRequired { get; }

        public int ExecutedActionCount { get; }

        public bool Moved { get; }

        public bool Positioned { get; }

        public AdventurerTurnPlanExecutionOutcome Outcome { get; }

        public string Reason { get; }
    }

    public sealed class AdventurerTurnPlanExecutor
    {
        public AdventurerTurnPlanExecutionResult Execute(
            AdventurerTurnPlan plan,
            Func<Cell, bool> move,
            Func<AdventurerCandidate, bool> cast,
            Func<bool> positionAtEnd = null,
            Func<AdventurerCandidate, bool> canExecute = null,
            Action<AdventurerCandidate> afterMovement = null)
        {
            if (plan == null || cast == null)
                return new AdventurerTurnPlanExecutionResult(
                    false,
                    0,
                    false,
                    outcome: AdventurerTurnPlanExecutionOutcome.NoPlan,
                    reason: plan == null ? "missing plan" : "missing cast executor");

            var executed = 0;
            if (plan.HasMovement)
            {
                foreach (var action in plan.Actions)
                {
                    if (action.MoveCell != null)
                        continue;

                    if (canExecute != null && !canExecute(action))
                        return new AdventurerTurnPlanExecutionResult(
                            true,
                            executed,
                            false,
                            outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                            reason: "planned action is no longer legal");

                    if (!cast(action))
                        return new AdventurerTurnPlanExecutionResult(
                            true,
                            executed,
                            false,
                            outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                            reason: "planned action was refused by runtime");
                    executed++;

                    // A summon changes occupied cells and lines of sight. The
                    // movement and attacks planned before that summon are now
                    // stale, so rebuild them before moving.
                    if (action.IsSummon)
                        return new AdventurerTurnPlanExecutionResult(
                            true,
                            executed,
                            false,
                            outcome: AdventurerTurnPlanExecutionOutcome.ReplanRequired,
                            reason: "summon changed the board");
                }
            }

            var moved = false;
            if (plan.HasMovement)
            {
                foreach (var action in plan.Actions)
                {
                    if (action == null
                        || action.SpellId > 0
                        || !action.IsMovement
                        || action.MoveCell == null)
                    {
                        continue;
                    }

                    var targetHasForbiddenState = action.ForbiddenTargetStateId.HasValue
                        && action.Target?.HasState(action.ForbiddenTargetStateId.Value) == true;
                    if (!IsSpellLessMovementTargetCurrent(
                            action,
                            action.Target?.IsAlive() == true,
                            action.Target?.Cell?.Id,
                            targetHasForbiddenState))
                    {
                        return new AdventurerTurnPlanExecutionResult(
                            true,
                            executed,
                            false,
                            outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                            reason: "planned movement target changed");
                    }

                    if (canExecute != null && !canExecute(action))
                        return new AdventurerTurnPlanExecutionResult(
                            true,
                            executed,
                            false,
                            outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                            reason: "planned movement is no longer useful");
                }

                if (move == null || !move(plan.MoveCell))
                    return new AdventurerTurnPlanExecutionResult(
                        true,
                        executed,
                        false,
                        outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                        reason: "planned movement was refused by runtime");
                moved = true;

                if (afterMovement != null)
                {
                    foreach (var action in plan.Actions)
                    {
                        if (action != null && action.MoveCell != null)
                            afterMovement(action);
                    }
                }
            }

            foreach (var action in plan.Actions)
            {
                if (plan.HasMovement && action.MoveCell == null)
                    continue;

                // The movement itself was executed by the move callback above.
                // A spell-less movement intention has no cast to run here.
                if (action.SpellId <= 0 && action.IsMovement && action.MoveCell != null)
                    continue;

                if (canExecute != null && !canExecute(action))
                    return new AdventurerTurnPlanExecutionResult(
                        true,
                        executed,
                        moved,
                        outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                        reason: "planned action is no longer legal");

                if (!cast(action))
                    return new AdventurerTurnPlanExecutionResult(
                        true,
                        executed,
                        moved,
                        outcome: AdventurerTurnPlanExecutionOutcome.RuntimeRejected,
                        reason: "planned action was refused by runtime");
                executed++;

                // A summon changes occupied cells even when the plan did not
                // contain movement. Any following cast was built from the
                // previous board snapshot and may target the cell just used
                // (or rely on stale line of sight). Rebuild from the live
                // fight state before executing another planned action.
                if (action.IsSummon)
                    return new AdventurerTurnPlanExecutionResult(
                        true,
                        executed,
                        moved,
                        outcome: AdventurerTurnPlanExecutionOutcome.ReplanRequired,
                        reason: "summon changed the board");
            }

            if (plan.ShouldPositionAtEnd && positionAtEnd != null)
            {
                var positioned = positionAtEnd();
                // A position-only plan is only a preparation step. Rebuild the
                // plan from the new cell so a now-legal attack can be played.
                var replanRequired = !positioned || !plan.HasActions;
                return new AdventurerTurnPlanExecutionResult(
                    replanRequired,
                    executed,
                    moved,
                    positioned,
                    replanRequired
                        ? AdventurerTurnPlanExecutionOutcome.ReplanRequired
                        : AdventurerTurnPlanExecutionOutcome.Positioned,
                    positioned ? "position-only action completed" : "positioning failed");
            }

            if (plan.HasActions && positionAtEnd != null)
            {
                // A normal attack plan may still have movement points left.
                // Give the movement policy a chance to kite after the last
                // successful action instead of ending the turn on contact.
                var positioned = positionAtEnd();
                return new AdventurerTurnPlanExecutionResult(
                    false,
                    executed,
                    moved || positioned,
                    positioned,
                    AdventurerTurnPlanExecutionOutcome.Executed,
                    positioned ? "action completed and end position applied" : "action completed");
            }

            return new AdventurerTurnPlanExecutionResult(
                false,
                executed,
                moved,
                outcome: executed > 0
                    ? AdventurerTurnPlanExecutionOutcome.Executed
                    : AdventurerTurnPlanExecutionOutcome.None,
                reason: executed > 0 ? "action sequence completed" : "no action executed");
        }

        internal static bool IsSpellLessMovementTargetCurrent(
            AdventurerCandidate candidate,
            bool targetAlive,
            short? liveTargetCellId,
            bool targetHasForbiddenState)
        {
            if (candidate == null)
                return false;

            var hasTargetSnapshot = candidate.ExpectedTargetCellId.HasValue
                || candidate.ForbiddenTargetStateId.HasValue;
            if (!hasTargetSnapshot)
                return true;

            return targetAlive
                && (!candidate.ExpectedTargetCellId.HasValue
                    || candidate.ExpectedTargetCellId.Value == liveTargetCellId)
                && (!candidate.ForbiddenTargetStateId.HasValue || !targetHasForbiddenState);
        }
    }
}
