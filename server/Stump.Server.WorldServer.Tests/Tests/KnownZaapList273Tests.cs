using System;
using System.IO;
using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// The 2.73 map viewer resolves the "?" zaap icon through
    /// PlayedCharacterManager.isZaapKnown(), which is only fed by
    /// KnownZaapListMessage (5253). The server persisted the discovered zaaps
    /// but never published that list.
    /// </summary>
    public class KnownZaapList273Tests
    {
        [Fact]
        public void Message_UsesLive273ReceiverId()
        {
            Assert.Equal(5253u, KnownZaapListMessage.Id);
            Assert.Equal(5253u, new KnownZaapListMessage(new[] { 1d }).MessageId);
        }

        [Fact]
        public void Message_WritesShortCountThenDoubles()
        {
            var original = new KnownZaapListMessage(new[] { 88212746d, 5506048d });
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(2 + 2 * 8, payload.Length);

            var decoded = new KnownZaapListMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(new[] { 88212746d, 5506048d }, decoded.Destinations);
        }

        [Fact]
        public void LoginAndDiscovery_PublishThePersistedKnownZaapList()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");

            const string send = "InteractiveHandler.SendKnownZaapListMessage(Client);";

            var loggedIn = source.IndexOf("void OnLoggedIn()", StringComparison.Ordinal);
            var onEnterMap = source.IndexOf("public override void OnEnterMap(Map map)", StringComparison.Ordinal);
            Assert.True(loggedIn > 0, "OnLoggedIn must exist.");
            Assert.True(onEnterMap > loggedIn, "OnEnterMap must follow OnLoggedIn.");

            var loginSend = source.IndexOf(send, loggedIn, StringComparison.Ordinal);
            Assert.True(loginSend > 0 && loginSend < onEnterMap,
                "Logging in must publish the known zaap list for the map viewer.");

            var discoverySend = source.IndexOf(send, onEnterMap, StringComparison.Ordinal);
            Assert.True(discoverySend > onEnterMap,
                "Discovering a zaap must republish the list so the icon updates without a relog.");

            // Login, discovery and the fight->roleplay rejoin (a client that
            // logged in during a fight never runs OnLoggedIn).
            Assert.Equal(3, source.Split(new[] { send }, StringSplitOptions.None).Length - 1);
        }

        [Fact]
        public void Sender_FiltersDestinationsWithThe273Catalog()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Interactives/InteractiveHandler.cs");

            Assert.Contains("new KnownZaapListMessage(destinations)", source);
            Assert.Contains("ClientMapCatalog.IsClientCompatible(map.Id)", source);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}
