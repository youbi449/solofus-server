using System;
using Stump.Server.WorldServer;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ShutdownAnnouncementPolicyTests
    {
        [Theory]
        [InlineData(660)]
        [InlineData(360)]
        [InlineData(0)]
        [InlineData(-1)]
        public void IgnoresTimesOutsideTheRequestedCountdown(int seconds)
        {
            Assert.Null(ShutdownAnnouncementPolicy.GetAnnouncementMinute(TimeSpan.FromSeconds(seconds)));
        }

        [Theory]
        [InlineData(600, 10)]
        [InlineData(599, 10)]
        [InlineData(300, 5)]
        [InlineData(240, 4)]
        [InlineData(180, 3)]
        [InlineData(120, 2)]
        [InlineData(60, 1)]
        [InlineData(1, 1)]
        public void AnnouncesTenMinutesThenEveryMinuteFromFive(int seconds, int expectedMinute)
        {
            Assert.Equal(
                expectedMinute,
                ShutdownAnnouncementPolicy.GetAnnouncementMinute(TimeSpan.FromSeconds(seconds)));
        }

        [Fact]
        public void DoesNotRepeatTheSameMinute()
        {
            var tracker = new ShutdownAnnouncementTracker();

            Assert.Equal(10, tracker.GetNextAnnouncementMinute(TimeSpan.FromSeconds(600)));
            Assert.Null(tracker.GetNextAnnouncementMinute(TimeSpan.FromSeconds(599)));
            Assert.Equal(5, tracker.GetNextAnnouncementMinute(TimeSpan.FromSeconds(300)));
            Assert.Null(tracker.GetNextAnnouncementMinute(TimeSpan.FromSeconds(299)));
            Assert.Equal(4, tracker.GetNextAnnouncementMinute(TimeSpan.FromSeconds(240)));
        }
    }
}
