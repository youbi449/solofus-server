using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Network
{
    public sealed class HaapiApiKeyLoginStateTests
    {
        [Fact]
        public void HaapiApiKeyRequest_IsAllowedWhileCharacterIsLoggedIn()
        {
            var approach = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Approach/ApproachHandler.cs");

            Assert.Contains(
                "[WorldHandler(HaapiApiKeyRequestMessage.Id, false, false, AllowLoggedClient = true)]",
                approach);
        }

        [Fact]
        public void WorldPacketHandler_SkipsLoggedClientCheck_WhenHandlerAllowsIt()
        {
            var dispatcher = ReadRepositoryFile(
                "server/stump.server.worldserver/Database/Accounts/Core/Network/WorldPacketHandler.cs");

            Assert.Contains(
                "client.Character != null && !handler.Attribute.ShouldBeLogged && !handler.Attribute.AllowLoggedClient",
                dispatcher);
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
