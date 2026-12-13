using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerDecisionTraceTests
    {
        [Fact]
        public void Move_MarksEndTurnMoveWithoutDependingOnRenderedText()
        {
            var trace = new AdventurerDecisionTrace("Test", AdventurerElement.Fire);

            trace.Move(123, "reposition", safe: true);

            Assert.True(trace.HasMarker(AdventurerDecisionMarker.EndTurnMove));
            Assert.Contains("EndTurn: moved", trace.Entries[0]);
        }

        [Fact]
        public void PortalSafetyMarker_IsIndependentFromReportEntries()
        {
            var trace = new AdventurerDecisionTrace("Eliotrope", AdventurerElement.Fire);

            trace.Mark(AdventurerDecisionMarker.EliotropePortalSafetyClosed);

            Assert.True(trace.HasMarker(AdventurerDecisionMarker.EliotropePortalSafetyClosed));
            Assert.False(trace.HasEntries);
        }

        [Fact]
        public void ActualMovement_KeepsItsObjectiveUntilAnActionSucceeds()
        {
            var trace = new AdventurerDecisionTrace("Eniripsa", AdventurerElement.Air);

            trace.RecordMovementExecuted();

            Assert.True(trace.HasMovementAwaitingAction);

            trace.CastSucceeded(122, "Mot Blessant", "enemy#1", "damage");

            Assert.False(trace.HasMovementAwaitingAction);
        }

        [Fact]
        public void RenderedHoldPosition_DoesNotCountAsActualMovement()
        {
            var trace = new AdventurerDecisionTrace("Eniripsa", AdventurerElement.Air);

            trace.Move(123, "hold_position", safe: true);

            Assert.False(trace.HasMovementAwaitingAction);
        }

        [Fact]
        public void FailedMovement_IsNotRenderedAsACompletedMove()
        {
            var trace = new AdventurerDecisionTrace("Pandawa", AdventurerElement.Earth);

            trace.MoveFailed(225, "attack_preparation");

            Assert.False(trace.HasMarker(AdventurerDecisionMarker.EndTurnMove));
            Assert.Contains("Move: failed cell=225", trace.Entries[0]);
            Assert.DoesNotContain("EndTurn: moved", trace.Entries[0]);
        }

        [Fact]
        public void SuccessfulCast_MarksActionForEndTurnMovement()
        {
            var trace = new AdventurerDecisionTrace("Ouginak", AdventurerElement.Water);

            trace.CastSucceeded(8322, "Cubitus", "enemy#1", "damage");

            Assert.True(trace.HasMarker(AdventurerDecisionMarker.ActionSucceeded));
        }

        [Theory]
        [InlineData(true, 1, 1, true)]
        [InlineData(true, 2, 1, false)]
        [InlineData(false, 1, 1, false)]
        [InlineData(true, 1, 0, false)]
        public void ContactExit_IsRequiredOnlyAfterAnActionWithMovementLeft(
            bool actionSucceeded,
            int nearestEnemyDistance,
            int remainingMp,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerMovementPolicy.ShouldLeaveEnemyContact(
                    actionSucceeded,
                    nearestEnemyDistance,
                    remainingMp));
        }
    }
}
