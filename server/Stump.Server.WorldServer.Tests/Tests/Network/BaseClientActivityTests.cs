using System;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Network
{
    public sealed class BaseClientActivityTests
    {
        [Fact]
        public void LastActivity_IsAvailableBeforeTheFirstReceivedMessage()
        {
            var client = new TestBaseClient();

            Assert.InRange(
                client.LastActivity,
                DateTime.Now.AddSeconds(-2),
                DateTime.Now.AddSeconds(2));
        }

        private sealed class TestBaseClient : BaseClient
        {
            public TestBaseClient()
                : base("test")
            {
            }
        }
    }
}
