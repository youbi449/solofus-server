using System;
using Stump.Server.BaseServer.Alerts;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class DiscordOpsAlertThrottleTests
    {
        [Fact]
        public void ShouldNotify_AllowsFirstAlertThenThrottlesWithinWindow()
        {
            DiscordOpsAlertThrottle.ResetForTests();
            var now = new DateTime(2026, 8, 9, 4, 0, 0, DateTimeKind.Utc);
            var window = TimeSpan.FromSeconds(60);
            const string key = "WorldServer|System.InvalidOperationException|GameActionFightRequestMessage";

            Assert.True(DiscordOpsAlertThrottle.ShouldNotify(key, window, now));
            Assert.False(DiscordOpsAlertThrottle.ShouldNotify(key, window, now.AddSeconds(30)));
            Assert.True(DiscordOpsAlertThrottle.ShouldNotify(key, window, now.AddSeconds(60)));
        }

        [Fact]
        public void ShouldNotify_UsesDistinctKeysIndependently()
        {
            DiscordOpsAlertThrottle.ResetForTests();
            var now = new DateTime(2026, 8, 9, 4, 0, 0, DateTimeKind.Utc);
            var window = TimeSpan.FromSeconds(60);

            Assert.True(DiscordOpsAlertThrottle.ShouldNotify("auth|a|msg", window, now));
            Assert.True(DiscordOpsAlertThrottle.ShouldNotify("world|a|msg", window, now));
        }
    }
}
