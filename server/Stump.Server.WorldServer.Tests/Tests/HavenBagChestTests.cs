using System;
using System.IO;
using System.Linq;
using Stump.Server.WorldServer.Game.Items.Player;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class HavenBagChestTests
    {

        [Fact]
        public void Skill_OpensTheOwnersStorageOnlyInsideHisHavenBag()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/Interactives/Skills/SkillHavenBagChest.cs");

            Assert.Contains("HavenBagManager.Instance.IsHavenBagMap(character.Map.Id)", source);
            Assert.Contains("character.Record.HavenBagOwnerId == character.Id", source);
            Assert.Contains("new HavenBagChestDialog(character).Open();", source);
            Assert.DoesNotContain("BankDialog", source);
        }

        [Fact]
        public void ChestDeposit_IsLimitedToThreeThousandPodsAtBaseProgression()
        {
            var quantity = HavenBagChest.LimitStorageQuantity(
                currentWeight: 2800,
                itemWeight: 10,
                requestedQuantity: 50,
                maxWeight: 3000);

            Assert.Equal(20, quantity);
        }

        [Fact]
        public void ChestDeposit_StillAcceptsZeroWeightItemsAtTheLimit()
        {
            var quantity = HavenBagChest.LimitStorageQuantity(
                currentWeight: 3000,
                itemWeight: 0,
                requestedQuantity: 50,
                maxWeight: 3000);

            Assert.Equal(50, quantity);
        }

        [Theory]
        [InlineData(3990, 4000, 1)]
        [InlineData(5490, 5500, 1)]
        [InlineData(7490, 7500, 1)]
        [InlineData(9990, 10000, 1)]
        public void ChestDeposit_UsesProgressionCapacity(int currentWeight, int maxWeight, int expectedQuantity)
        {
            var quantity = HavenBagChest.LimitStorageQuantity(
                currentWeight,
                itemWeight: 10,
                requestedQuantity: 50,
                maxWeight: maxWeight);

            Assert.Equal(expectedQuantity, quantity);
        }

        [Theory]
        [InlineData(0, 3000)]
        [InlineData(19, 3000)]
        [InlineData(20, 4000)]
        [InlineData(59, 4000)]
        [InlineData(60, 5500)]
        [InlineData(149, 5500)]
        [InlineData(150, 7500)]
        [InlineData(299, 7500)]
        [InlineData(300, 10000)]
        [InlineData(500, 10000)]
        public void ChestCapacity_FollowsGlobalCompletedBountyMilestones(int completedBounties, int expectedMaxWeight)
        {
            Assert.Equal(expectedMaxWeight, HavenBagChest.GetMaxWeight(completedBounties));
        }


        [Fact]
        public void ChestOpen_SendsCurrentAndMaximumWeightToClient()
        {
            var dialog = ReadRepositoryFile(
                "server/stump.server.worldserver/game/Exchanges/HavenBag/HavenBagChestDialog.cs");
            var chest = ReadRepositoryFile(
                "server/stump.server.worldserver/game/items/player/HavenBagChest.cs");
            var handler = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Inventory/InventoryExchangesHandler.cs");

            Assert.Contains("Character.HavenBagChest.Weight", dialog);
            Assert.Contains("Character.HavenBagChest.MaxWeight", dialog);
            Assert.Contains("new ExchangeWeightMessage(currentWeight, maxWeight)", handler);
            Assert.True(CountOccurrences(chest, "SendExchangeWeight();") >= 4);
        }


        private static int CountOccurrences(string source, string value)
        {
            return Enumerable.Range(0, source.Length)
                .Count(index => index + value.Length <= source.Length &&
                    string.CompareOrdinal(source, index, value, 0, value.Length) == 0);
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
