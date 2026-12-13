using System;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Network
{
    public sealed class LoginFloodProtectionTests
    {
        [Fact]
        public void CharacterCreationLoginBurst_DoesNotTriggerFlood()
        {
            var client = new TestBaseClient();
            var start = new DateTime(2026, 8, 21, 20, 0, 0);
            var span = TimeSpan.FromSeconds(2.7568084);
            var burst = CreateLoggedLoginBurst();

            for (var index = 0; index < burst.Length; index++)
            {
                var receivedAt = start + TimeSpan.FromTicks(span.Ticks * index / (burst.Length - 1));
                Assert.False(
                    client.DetectsFlood(burst[index], receivedAt),
                    burst[index].ToString() + " at index " + index + " was treated as flood.");
            }
        }

        [Fact]
        public void CharacterCreationLoginBurst_DoesNotTriggerFlood_WhenConfigOmitsHandshake()
        {
            var original = BaseClient.MessagesWhitelist.ToArray();
            try
            {
                BaseClient.MessagesWhitelist.Clear();
                BaseClient.MessagesWhitelist.Add("GameActionAcknowledgementMessage");
                BaseClient.MessagesWhitelist.Add("GameFightTurnReadyMessage");

                var client = new TestBaseClient();
                var start = new DateTime(2026, 8, 21, 20, 0, 0);
                var span = TimeSpan.FromSeconds(2.7568084);
                var burst = CreateLoggedLoginBurst();

                for (var index = 0; index < burst.Length; index++)
                {
                    var receivedAt = start + TimeSpan.FromTicks(span.Ticks * index / (burst.Length - 1));
                    Assert.False(
                        client.DetectsFlood(burst[index], receivedAt),
                        burst[index].ToString() + " at index " + index + " was treated as flood.");
                }
            }
            finally
            {
                BaseClient.MessagesWhitelist.Clear();
                foreach (var name in original)
                    BaseClient.MessagesWhitelist.Add(name);
            }
        }

        [Fact]
        public void TwentyGameplayMessagesInUnderThreeSeconds_TriggerFlood()
        {
            var client = new TestBaseClient();
            var start = new DateTime(2026, 8, 21, 20, 0, 0);
            var span = TimeSpan.FromSeconds(2.7568084);
            var flooded = false;

            for (var index = 0; index < BaseClient.MessagesEntriesLimit; index++)
            {
                var receivedAt = start + TimeSpan.FromTicks(span.Ticks * index / (BaseClient.MessagesEntriesLimit - 1));
                if (client.DetectsFlood(new GameMapMovementRequestMessage(), receivedAt))
                    flooded = true;
            }

            Assert.True(flooded);
        }

        private static Message[] CreateLoggedLoginBurst()
        {
            return new Message[]
            {
                new CharacterNameSuggestionRequestMessage(),
                new CharacterCreationRequestMessage(),
                new CharacterSelectionMessage(),
                new FriendsGetListMessage(),
                new FriendsGetListMessage(),
                new FriendsGetListMessage(),
                new AcquaintancesGetListMessage(),
                new IgnoredGetListMessage(),
                new SpouseGetInformationsMessage(),
                new SequenceNumberMessage(),
                new ClientKeyMessage(),
                new GameContextCreateRequestMessage(),
                new BasicPingMessage(),
                new QuestListRequestMessage(),
                new ChannelEnablingMessage(),
                new ObjectAveragePricesGetMessage(),
                new BasicPingMessage(),
                new MapInformationsRequestMessage(),
                new HaapiApiKeyRequestMessage(),
                new BasicPingMessage(),
            };
        }

        private sealed class TestBaseClient : BaseClient
        {
            public TestBaseClient()
                : base("test")
            {
            }

            public bool DetectsFlood(Message message, DateTime receivedAt)
            {
                return RecordIncomingAndDetectFlood(message, receivedAt);
            }
        }
    }
}
