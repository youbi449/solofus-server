using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class SteamerTurnPlanMemoryTests
    {
        [Fact]
        public void TurretPlacementCapsExpensiveCastPlanTime()
        {
            Assert.InRange(SteamerTurretAdvisor.PlacementCastPlanBudgetMs, 50, 200);
        }

        [Fact]
        public void TurretPlacementCanUseAValidSeventeenthCandidate()
        {
            var candidates = Enumerable.Range(1, 17).ToArray();

            var selected = SteamerTurretAdvisor.FirstValidWithinBudget(
                candidates,
                candidate => candidate == 17,
                1000);

            Assert.Equal(17, selected);
        }

        [Fact]
        public void SamePlanDoesNotReturnToVisitedReplacementCell()
        {
            var memory = new SteamerTurnPlanMemory();
            memory.BeginTurn(10, "harpooner@123:e2", "dominant");
            memory.RecordMove(201, 202);

            memory.BeginTurn(10, "harpooner@123:e2", "dominant");

            Assert.False(memory.CanVisit(201));
            Assert.False(memory.CanVisit(202));
            Assert.True(memory.CanVisit(203));
        }

        [Fact]
        public void MovingTargetDoesNotResetTheSamePlan()
        {
            var memory = new SteamerTurnPlanMemory();
            memory.BeginTurn(10, "harpooner@123:e2", "dominant");
            memory.RecordMove(201, 202);

            memory.BeginTurn(10, "harpooner@123:e2", "dominant");

            Assert.False(memory.CanVisit(202));
        }

        [Fact]
        public void ChangedNetworkRestartsReplacementSearchButSpentApDoesNot()
        {
            var memory = new SteamerTurnPlanMemory();
            memory.BeginTurn(10, "harpooner@123:e2", "dominant");
            memory.RecordMove(201, 202);

            memory.BeginTurn(10, "harpooner@123:e2", "dominant");
            Assert.False(memory.CanVisit(202));

            memory.RecordMove(202, 203);
            memory.BeginTurn(10, "harpooner@124:e2", "dominant");
            Assert.True(memory.CanVisit(203));
        }
    }
}
