using System.Collections.Generic;
using System.Text;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Services;
using Stump.Server.WorldServer.Services.ClientOverlays;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class ClientOverlayPublisherContractTests
    {
        [Fact]
        public void LegacyBountyRewardPublishesItsOwnIdentityAndLocalizedName()
        {
            var publisher = new RecordingPublisher();
            var service = new ClientOverlayService(publisher);
            var template = new Stump.Server.WorldServer.Database.Items.Templates.ItemTemplate
            {
                Id = 13062, NameId = 206993, DescriptionId = 206994, Level = 150,
                TypeId = 152
            };
            service.SendItemsOverlay(new RecordingWorldClient(), new[] { template });

            Assert.Equal(2, publisher.Publications.Count);
            var data = Newtonsoft.Json.Linq.JObject.Parse(publisher.Publications[0].Json);
            Assert.Equal(13062, (int)data["items"][0]["id"]);
            Assert.Equal(4013062, (int)data["items"][0]["obj"]["nameId"]);
            Assert.Equal(152001, (int)data["items"][0]["obj"]["iconId"]);
            Assert.True((bool)data["items"][0]["obj"]["solofusBountyReward"]);
            Assert.Equal(152, (int)data["items"][0]["obj"]["typeId"]);
            Assert.Contains("Galet acajou", publisher.Publications[1].Json);
            Assert.DoesNotContain("206993", publisher.Publications[1].Json);
        }

        [Fact]
        public void GameDataPublication_PreservesPrefixAndJsonOrder()
        {
            var transport = new RecordingTransport();
            var publisher = new ClientOverlayPublisher(transport);
            var client = new RecordingWorldClient();
            const string json = "{\"module\":\"QuestSteps\",\"items\":[{\"id\":7,\"obj\":{\"nameId\":9}}]}";

            publisher.Publish(client, ClientOverlayPublication.GameData(json));

            Assert.Single(transport.Payloads);
            Assert.Equal("SOLOFUS_GDATA:" + json, Encoding.UTF8.GetString(transport.Payloads[0]));
        }

        [Fact]
        public void I18nPublication_PreservesPrefixAndPairOrder()
        {
            var transport = new RecordingTransport();
            var publisher = new ClientOverlayPublisher(transport);
            var client = new RecordingWorldClient();
            const string json = "{\"pairs\":[{\"id\":11,\"text\":\"A\"},{\"id\":12,\"text\":\"B\"}]}";

            publisher.Publish(client, ClientOverlayPublication.I18n(json));

            Assert.Single(transport.Payloads);
            Assert.Equal("SOLOFUS_I18N:" + json, Encoding.UTF8.GetString(transport.Payloads[0]));
        }

        [Fact]
        public void InvalidPublication_DoesNotReachTransport()
        {
            var transport = new RecordingTransport();
            var publisher = new ClientOverlayPublisher(transport);

            publisher.Publish(null, ClientOverlayPublication.I18n("{}"));
            publisher.Publish(new RecordingWorldClient(), null);

            Assert.Empty(transport.Payloads);
        }

        [Fact]
        public void LegacyFacade_DelegatesOrderedGameDataToPublisher()
        {
            var publisher = new RecordingPublisher();
            var service = new ClientOverlayService(publisher);
            var client = new RecordingWorldClient();
            var items = new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem
                {
                    Id = 7,
                    Obj = new Dictionary<string, object>
                    {
                        { "nameId", 9 },
                        { "level", 12 }
                    }
                }
            };

            service.SendOverlayDirect(client, "QuestSteps", items);

            Assert.Single(publisher.Publications);
            Assert.Equal(ClientOverlayPublicationKind.GameData, publisher.Publications[0].Kind);
            Assert.Equal(
                "{\"module\":\"QuestSteps\",\"items\":[{\"id\":7,\"obj\":{\"nameId\":9,\"level\":12}}]}",
                publisher.Publications[0].Json);
        }

        private sealed class RecordingTransport : IClientOverlayTransport
        {
            public List<byte[]> Payloads { get; } = new List<byte[]>();

            public void Send(WorldClient client, byte[] payload)
            {
                Payloads.Add(payload);
            }
        }

        private sealed class RecordingPublisher : IClientOverlayPublisher
        {
            public List<ClientOverlayPublication> Publications { get; } =
                new List<ClientOverlayPublication>();

            public void Publish(WorldClient client, ClientOverlayPublication publication)
            {
                Publications.Add(publication);
            }
        }

        private sealed class RecordingWorldClient : WorldClient
        {
            public RecordingWorldClient()
                : base("overlay-contract")
            {
            }
        }
    }
}
