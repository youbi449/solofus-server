using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTurnCoordinatorTests
    {
        [Fact]
        public void SecondMovement_IsAllowedAfterASuccessfulAction()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);

            Assert.True(coordinator.CanRequestMovement(null, "attack_preparation"));
            coordinator.RecordMovement();

            Assert.False(coordinator.CanRequestMovement(null, "safe_range"));

            coordinator.RecordAction();

            Assert.True(coordinator.CanRequestMovement(null, "safe_range"));
        }

        [Fact]
        public void FallbackMovement_IsRejectedAfterRotationAlreadyActed()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);
            coordinator.RecordMovement();
            coordinator.RecordAction();
            coordinator.CloseRotationPhase();

            Assert.False(coordinator.CanRequestMovement(null, "global no-idle fallback"));
        }

        [Fact]
        public void FallbackMovement_IsAllowedWhenRotationDidNothing()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);
            coordinator.CloseRotationPhase();

            Assert.True(coordinator.CanRequestMovement(null, "global no-idle fallback"));
        }

        [Fact]
        public void OffensiveMovement_IsMarkedAsWaitingForAnAction()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);
            coordinator.RecordMovement("direct_approach");

            Assert.True(coordinator.MovementRequiresAction);
            Assert.Equal("direct_approach", coordinator.LastMovementReason);
        }

        [Fact]
        public void SafetyMovement_DoesNotRequireAnAction()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);
            coordinator.RecordMovement("safe fallback");

            Assert.False(coordinator.MovementRequiresAction);
        }

        [Fact]
        public void PositionOnlyReplan_AllowsTheNextPlanToRequestMovement()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(254, 7, 3);
            coordinator.RecordMovement("retreat");

            Assert.False(coordinator.CanRequestMovement(null, "direct_approach"));

            coordinator.PreparePositionOnlyReplan();

            Assert.True(coordinator.CanRequestMovement(null, "direct_approach"));
        }

        [Fact]
        public void UnresolvedOffensiveMovement_BlocksTheNextUnboundApproach()
        {
            var history = new AdventurerMovementHistory();
            history.RecordTurnOutcome(true, false, true);

            Assert.False(history.CanRequestMovement("direct_approach", false));
            Assert.True(history.CanRequestMovement("safe fallback", false));
            Assert.True(history.CanRequestMovement("target_progress", false));
            Assert.True(history.CanRequestMovement("attack_preparation", false));
            Assert.True(history.CanRequestMovement("whole-turn planned move", true));
        }

        [Fact]
        public void SuccessfulAction_ClearsTheUnresolvedMovement()
        {
            var history = new AdventurerMovementHistory();
            history.RecordTurnOutcome(true, false, true);
            history.RecordTurnOutcome(false, true, false);

            Assert.True(history.CanRequestMovement("direct_approach", false));
        }
    }
}
