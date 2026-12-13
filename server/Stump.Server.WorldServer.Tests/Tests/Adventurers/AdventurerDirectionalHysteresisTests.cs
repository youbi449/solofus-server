using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerDirectionalHysteresisTests
    {
        [Fact]
        public void IsDirectionFlip_DetectsAnApproachAfterARetreat()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMoveDirection(AdventurerMoveDirection.Retreat, 6);

            Assert.True(history.IsDirectionFlip(AdventurerMoveDirection.Approach, 6));
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Retreat, 6));
        }

        [Fact]
        public void IsDirectionFlip_IgnoresLateralAndUnsetDirections()
        {
            var history = new AdventurerMovementHistory();

            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Approach, 5));

            history.RecordMoveDirection(AdventurerMoveDirection.Retreat, 5);
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Lateral, 5));
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.None, 5));
        }

        [Fact]
        public void RecordMoveDirection_LateralDoesNotOverwriteTheCommitment()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMoveDirection(AdventurerMoveDirection.Approach, 4);
            history.RecordMoveDirection(AdventurerMoveDirection.Lateral, 4);

            Assert.Equal(AdventurerMoveDirection.Approach, history.LastDirection);
        }

        [Fact]
        public void IsDirectionFlip_AllowsTheFlipWhenTheEnemyMovedTwoCellsOrMore()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMoveDirection(AdventurerMoveDirection.Retreat, 4);

            Assert.True(history.IsDirectionFlip(AdventurerMoveDirection.Approach, 5));
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Approach, 6));
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Approach, 2));
        }

        [Fact]
        public void BeginTurn_ResetsTheDirectionWhenTheTacticalTargetChanges()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMoveDirection(AdventurerMoveDirection.Approach, 3);
            history.BeginTurn(false, 100, 200);
            history.RecordMoveDirection(AdventurerMoveDirection.Approach, 3);

            history.BeginTurn(false, 101, 200);

            Assert.Equal(AdventurerMoveDirection.None, history.LastDirection);
            Assert.False(history.IsDirectionFlip(AdventurerMoveDirection.Retreat, 3));
        }

        [Fact]
        public void BeginTurn_KeepsTheDirectionWhenTheTargetStays()
        {
            var history = new AdventurerMovementHistory();
            history.BeginTurn(false, 100, 200);
            history.RecordMoveDirection(AdventurerMoveDirection.Approach, 3);

            history.BeginTurn(true, 100, 210);

            Assert.Equal(AdventurerMoveDirection.Approach, history.LastDirection);
        }
    }
}
