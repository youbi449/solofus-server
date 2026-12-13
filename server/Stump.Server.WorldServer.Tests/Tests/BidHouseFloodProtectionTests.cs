using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Exchanges.BidHouse;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BidHouseFloodProtectionTests
    {
        [Fact]
        public void BuyerTypeRequest_IsIgnoredByFloodCheckDuringBidHouseExchange()
        {
            var client = CreateClient();
            var exchange = new BidHouseExchange(client.Character, new[] { 1 }, 200, true);
            exchange.Open();

            try
            {
                Assert.True(client.IgnoresForFloodCheck(new ExchangeBidHouseTypeMessage(1, true)));
            }
            finally
            {
                exchange.Close();
            }
        }

        [Fact]
        public void BuyerTypeRequest_RemainsFloodCheckedOutsideBidHouseExchange()
        {
            var client = CreateClient();

            Assert.False(client.IgnoresForFloodCheck(new ExchangeBidHouseTypeMessage(1, true)));
        }

        private static TestWorldClient CreateClient()
        {
            var client = new TestWorldClient();
            client.Character = new Character(
                new CharacterRecord { Id = 1, Name = "test" },
                client);
            return client;
        }

        private sealed class TestWorldClient : WorldClient
        {
            public TestWorldClient()
                : base("test")
            {
            }

            public bool IgnoresForFloodCheck(Message message)
            {
                return ShouldIgnoreFloodCheck(message);
            }

            public override void Send(Message message)
            {
            }
        }
    }
}
