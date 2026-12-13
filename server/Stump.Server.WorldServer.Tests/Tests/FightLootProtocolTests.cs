using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class FightLootProtocolTests
    {
        private static readonly string[] LootApplyFiles =
        {
            "server/stump.server.worldserver/game/Fights/Results/FightPlayerResult.cs",
            "server/stump.server.worldserver/game/Fights/Results/BotCharacterFightResult.cs",
            "server/stump.server.worldserver/game/actors/Fight/CompanionActor.cs"
        };

        [Fact]
        public void FightLoot_AddsItemsWithPerItemMessages()
        {
            foreach (var relativePath in LootApplyFiles)
            {
                var source = ReadRepositoryFile(relativePath);

                // Le client ne reagit pas au InventoryContentMessage final
                // (aucun hook KernelEvents n'est emis pour ce message).
                // Le loot doit donc etre ajoute avec les messages par item
                // (ObjectAddedMessage/ObjectQuantityMessage) pour que la liste
                // de courses et les autres UI inventaire se mettent a jour.
                Assert.Contains("AddItem(item, true);", source);
                Assert.DoesNotContain("AddItem(item, false);", source);
            }
        }

        [Fact]
        public void FightLoot_KeepsTheFinalInventoryContentMessage()
        {
            foreach (var relativePath in LootApplyFiles)
            {
                var source = ReadRepositoryFile(relativePath);

                Assert.Contains("SendInventoryContentMessage(", source);
            }
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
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
