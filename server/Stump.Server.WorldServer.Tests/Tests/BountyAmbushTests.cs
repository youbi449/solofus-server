using System;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyAmbushTests
    {
        [Fact]
        public void NpcStartupRegistersTheDisplayedAmbushAction()
        {
            var manager = new Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs.NpcManager();
            typeof(Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs.NpcManager)
                .GetMethod("InitializeReplyParsers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(manager, null);
            var parser = Stump.Server.WorldServer.Game.Npcs.Profiles.DialogReplyActionRegistry.Get("bounty:ambush:set");
            Assert.IsType<Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers.BountyBoardModeReplyParser>(parser);
            Assert.True(parser.CanParse(Newtonsoft.Json.Linq.JObject.Parse("{ 'type':'bounty:ambush:set', 'enabled':true, 'areaId':18 }")));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void EncounterWarnsThenShowsHunterBeforeOneAttack(int warnings)
        {
            var now = new DateTime(2026, 9, 22, 12, 0, 0, DateTimeKind.Utc);
            var state = new BountyAmbushState(12, now.AddMinutes(5), warnings);
            var delay = TimeSpan.FromSeconds(23);
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now, true, delay));
            now = now.AddMinutes(5);
            for (var i = 0; i < warnings; i++)
            {
                Assert.Equal(BountyAmbushStep.Warning, state.Advance(now, true, delay));
                Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now, true, delay));
                now += delay;
            }
            Assert.Equal(BountyAmbushStep.Arrival, state.Advance(now, true, delay));
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now, true, delay));
            now += delay;
            Assert.Equal(BountyAmbushStep.Attack, state.Advance(now, true, delay));
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now.AddHours(1), true, delay));
        }

        [Fact]
        public void ExistingFightOrDialogDoesNotConsumeWarningsOrStartAttack()
        {
            var now = DateTime.UtcNow;
            var state = new BountyAmbushState(12, now, 2);
            var delay = TimeSpan.FromSeconds(30);
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now.AddHours(1), false, delay));
            Assert.Equal(2, state.WarningsRemaining);
            Assert.Equal(BountyAmbushStep.Warning, state.Advance(now, true, delay));
            Assert.Equal(BountyAmbushStep.Warning, state.Advance(now + delay, true, delay));
            Assert.Equal(BountyAmbushStep.Arrival, state.Advance(now + delay + delay, true, delay));
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now.AddHours(1), false, delay));
            Assert.Equal(BountyAmbushStep.Arrival, state.Step);
            Assert.Equal(BountyAmbushStep.Attack, state.Advance(now.AddHours(1), true, delay));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(4)]
        public void WarningCountCannotBecomePredictableZeroOrUnbounded(int count)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BountyAmbushState(12, DateTime.UtcNow, count));
        }

        [Fact]
        public void HunterFollowsMapChangesWithinZoneWithoutRepeatingWarnings()
        {
            var now = DateTime.UtcNow;
            var state = new BountyAmbushState(12, now, 2);
            state.Advance(now, true, TimeSpan.Zero);
            state.Advance(now, true, TimeSpan.Zero);
            Assert.Equal(BountyAmbushStep.Arrival, state.Advance(now, true, TimeSpan.Zero));
            Assert.True(state.CanContinueInArea(12));
            Assert.False(state.CanContinueInArea(13));
            state.FollowToNextMap(now);
            Assert.Equal(0, state.WarningsRemaining);
            Assert.Equal(BountyAmbushStep.Arrival, state.Advance(now, true, TimeSpan.FromSeconds(4)));
            Assert.Equal(BountyAmbushStep.Waiting, state.Advance(now, true, TimeSpan.Zero));
            Assert.Equal(BountyAmbushStep.Attack, state.Advance(now.AddSeconds(4), true, TimeSpan.Zero));
            state.FollowToNextMap(now);
            Assert.Equal(BountyAmbushStep.Fighting, state.Step);
        }
    }
}
