using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerRouteStateTests
    {
        [Fact]
        public void BeginTurn_KeepsTheAttackObjectiveForTheSameTarget()
        {
            var state = new AdventurerRouteState();
            state.BeginTurn(100, 240);
            state.SetObjective(100, 240, 410);

            state.BeginTurn(100, 240);

            Assert.True(state.HasObjective);
            Assert.Equal(100, state.TargetId);
            Assert.Equal((short)240, state.TargetCellId);
            Assert.Equal((short)410, state.ObjectiveCellId);
        }

        [Fact]
        public void BeginTurn_ClearsTheObjectiveWhenTheTargetChangesCell()
        {
            var state = new AdventurerRouteState();
            state.BeginTurn(100, 240);
            state.SetObjective(100, 240, 410);

            state.BeginTurn(100, 241);

            Assert.False(state.HasObjective);
            Assert.Equal((short)-1, state.ObjectiveCellId);
        }

        [Fact]
        public void Clear_RemovesTheObjectiveAndTarget()
        {
            var state = new AdventurerRouteState();
            state.BeginTurn(100, 240);
            state.SetObjective(100, 240, 410);

            state.Clear();

            Assert.False(state.HasObjective);
            Assert.Equal(0, state.TargetId);
            Assert.Equal((short)-1, state.TargetCellId);
            Assert.Equal((short)-1, state.ObjectiveCellId);
        }

        [Fact]
        public void RecordObjectiveDistance_RequestsAReplanAfterTwoTurnsWithoutProgress()
        {
            var state = new AdventurerRouteState();
            state.BeginTurn(100, 240);
            state.SetObjective(100, 240, 410);

            state.RecordObjectiveDistance(12);
            Assert.False(state.ShouldReplanForNoProgress);

            state.RecordObjectiveDistance(12);
            Assert.False(state.ShouldReplanForNoProgress);

            state.RecordObjectiveDistance(13);
            Assert.True(state.ShouldReplanForNoProgress);
        }

        [Fact]
        public void RecordObjectiveDistance_ClearsTheNoProgressStreakWhenTheRouteAdvances()
        {
            var state = new AdventurerRouteState();
            state.BeginTurn(100, 240);
            state.SetObjective(100, 240, 410);

            state.RecordObjectiveDistance(12);
            state.RecordObjectiveDistance(12);
            state.RecordObjectiveDistance(11);
            state.RecordObjectiveDistance(11);

            Assert.False(state.ShouldReplanForNoProgress);
        }

        [Fact]
        public void RecordObjectiveDistance_AllowsATemporaryDetourWhenTheRouteCostImproves()
        {
            var state = new AdventurerRouteState();

            state.RecordObjectiveDistance(10);
            state.RecordObjectiveDistance(11);
            state.RecordObjectiveDistance(9);

            Assert.False(state.ShouldReplanForNoProgress);
        }
    }
}
