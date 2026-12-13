using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class RecipeBankAvailabilityTests
    {








        [Fact]
        public void RecipeBankSnapshot_IncludesBankChestAndMountMergedByGid()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Inventory/InventoryStorageHandler.cs");

            Assert.Contains("public static void SendRecipeBankSnapshotMessage(Character character)", source);
            Assert.Contains("character.Bank.ToArray().Cast<IPersistantItem>()", source);
            Assert.Contains("character.HavenBagChest.ToArray().Cast<IPersistantItem>()", source);
            Assert.Contains("character.EquippedMount.Inventory.ToArray().Cast<IPersistantItem>()", source);
            Assert.Contains("allItems.GroupBy(x => x.Template.Id)", source);
            Assert.Contains("objectItem.Quantity = (uint)group.Sum(x => (long)x.Stack);", source);
            Assert.Contains("character.Client.Send(new StorageInventoryContentMessage(objects", source);
            Assert.DoesNotContain("SendStorageInventoryContentMessage(character.Client, character.Bank);", source);
            Assert.DoesNotContain("2.73 has no shopping-list overlay", source);
        }


        [Fact]
        public void Client273_ItemStoreCommandFeedsBankChestAndMountSnapshot()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Commands/Commands/ItemCommand.cs");

            Assert.Contains("Aliases = new[] { \"store\" }", source);
            Assert.Contains("AddParameter(\"amount\", \"amount\", \"Amount to store\", 1);", source);
            Assert.Contains("Destination: bank, chest or mount", source);
            Assert.Contains("CreateHavenBagChestItem", source);
            Assert.Contains("CreateMountItem", source);
            Assert.Contains("CreateBankItem", source);
            Assert.Contains("InventoryHandler.SendRecipeBankSnapshotMessage(target)", source);
            Assert.Contains("target.Bank.AddItem(created, false)", source);
            Assert.Contains("target.HavenBagChest.AddItem(created, false)", source);
        }

        [Fact]
        public void MarketListingReturn_ToOnlineOwnerBank_ResyncsTheRecipeSnapshot()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/items/ServerMarket/ServerMarketManager.cs");

            Assert.Contains("character.Bank.AddItem(bankItem, false);", source);
            Assert.Contains("if (character.Dialog == null)", source);
            Assert.Contains("InventoryHandler.SendRecipeBankSnapshotMessage(character);", source);
        }

        [Fact]
        public void Login_PrimesTheRecipeBankSnapshotAfterClientSetup()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");

            var loggedIn = source.IndexOf(
                "IsLoggedIn = true;",
                source.IndexOf("public void LogIn()", StringComparison.Ordinal),
                StringComparison.Ordinal);
            var bankSnapshot = source.IndexOf(
                "InventoryHandler.SendRecipeBankSnapshotMessage(this);",
                loggedIn,
                StringComparison.Ordinal);

            Assert.True(loggedIn >= 0);
            Assert.True(bankSnapshot > loggedIn);
            Assert.Contains("Area.CallDelayed(500", source);
            Assert.Contains("Area.CallDelayed(2500", source);
            // Garde anti-ecrasement : jamais de snapshot fusionnee pendant un
            // dialogue ouvert (prod 02/09 : la banque affichait le contenu
            // fusionne et les transferts tombaient en no-op silencieux).
            Assert.Contains("if (IsLoggedIn && IsInWorld && Dialog == null)", source);
        }


        [Theory]
        [InlineData("server/stump.server.worldserver/game/Exchanges/HavenBag/HavenBagChestDialog.cs")]
        [InlineData("server/stump.server.worldserver/game/Exchanges/Mount/MountDialog.cs")]
        [InlineData("server/stump.server.worldserver/game/Exchanges/TaxCollector/TaxCollectorExchange.cs")]
        [InlineData("server/stump.server.worldserver/game/Exchanges/Bank/BankDialog.cs")]
        public void NonBankStorageClose_RestoresTheRecipeBankSnapshot(string relativePath)
        {
            var source = ReadRepositoryFile(relativePath);

            Assert.Contains("InventoryHandler.SendRecipeBankSnapshotMessage(Character);", source);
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

        private static int CountOccurrences(string source, string value)
        {
            var count = 0;
            var index = 0;
            while ((index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }
    }
}
