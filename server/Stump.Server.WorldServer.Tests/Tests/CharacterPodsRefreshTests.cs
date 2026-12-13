using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class CharacterPodsRefreshTests
    {
        [Fact]
        public void StrengthUpgrade_RefreshesInventoryWeightForTheClient()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");

            var refreshStats = source.IndexOf("CharacterHandler.SendCharacterStatsListMessage(Client);", StringComparison.Ordinal);
            var refreshPods = source.IndexOf(
                "InventoryHandler.SendInventoryWeightMessage(Client);",
                refreshStats,
                StringComparison.Ordinal);

            Assert.True(refreshStats >= 0, "The stats upgrade must refresh character stats.");
            Assert.True(refreshPods > refreshStats, "Refreshing character stats must also send the recalculated pods.");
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
