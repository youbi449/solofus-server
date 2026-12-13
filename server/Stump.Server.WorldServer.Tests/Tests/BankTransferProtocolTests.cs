using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BankTransferProtocolTests
    {
        [Fact]
        public void FullStackRemoval_LeavesTheDetachedItemQuantityUnchanged()
        {
            var collection = new TestItemsCollection();
            var item = new TestItem(42, 7);
            collection.AddItem(item);

            collection.RemoveItem(item, 7);

            Assert.False(collection.HasItem(item));
            Assert.Equal(7u, item.Stack);
        }

        [Fact]
        public void BulkDeposit_UsesInventoryMembershipToChooseDeleteOrQuantityMessage()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);

                Assert.Contains("var wasRemovedFromInventory = !Owner.Inventory.HasItem(item);", source);
                Assert.Contains("if (wasRemovedFromInventory)", source);
                Assert.DoesNotContain("if (item.Stack == 0)", source);
            }
        }

        [Fact]
        public void BulkWithdrawal_SendsAddsOnlyForNewInventoryItems()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);

                Assert.Contains("var previousInventoryItem = Owner.Inventory.TryGetItem(item.Template, item.Effects);", source);
                Assert.Contains("var addedItems = new List<BasePlayerItem>();", source);
                Assert.Contains("var modifiedItems = new List<BasePlayerItem>();", source);
                Assert.Contains("InventoryHandler.SendObjectsAddedMessage(Owner.Client, addedItems.Select", source);
                Assert.Contains("InventoryHandler.SendObjectsQuantityMessage(Owner.Client,", source);
            }
        }

        [Fact]
        public void BulkDeposit_ReconcilesUnavailableShortcutsAfterInventoryMessages()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);
                var deposit = ExtractMethod(source, "public bool StoreItems", "public bool StoreKamas", "public bool TakeItemsBack", "private void SendExchangeWeight");
                var inventoryMessageEnd = LastIndexOfAny(deposit,
                    "InventoryHandler.SendObjectsDeletedMessage(Owner.Client",
                    "InventoryHandler.SendObjectsQuantityMessage(Owner.Client,",
                    "InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client");

                Assert.Contains("Owner.Shortcuts.MarkItemShortcutUnavailable(item)", deposit);
                Assert.True(
                    deposit.IndexOf("Owner.Shortcuts.MarkItemShortcutUnavailable(item)") > inventoryMessageEnd,
                    $"The shortcut must be updated after the inventory messages in {relativePath}.");
            }
        }

        [Fact]
        public void BulkWithdrawal_RebindsShortcutsAfterInventoryMessages()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);
                var withdrawal = ExtractMethod(source, "public bool TakeItemsBack", "public bool TakeKamas", "private void SendExchangeWeight");
                var inventoryMessageEnd = LastIndexOfAny(withdrawal,
                    "InventoryHandler.SendStorageObjectsRemoveMessage(Owner.Client",
                    "InventoryHandler.SendObjectsAddedMessage(Owner.Client",
                    "InventoryHandler.SendObjectsQuantityMessage(Owner.Client,");

                Assert.Contains("Owner.Shortcuts.RebindUnavailableItemShortcut(item)", withdrawal);
                Assert.True(
                    withdrawal.IndexOf("Owner.Shortcuts.RebindUnavailableItemShortcut(item)") > inventoryMessageEnd,
                    $"The shortcut must be updated after the inventory messages in {relativePath}.");
            }
        }

        [Fact]
        public void TransferButtons_UseTheCorrectBulkOrSingleStoragePath()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Inventory/InventoryExchangesHandler.cs");

            Assert.Contains("storageCustomer.MoveItems(true, new uint[0], true, false);", source);
            Assert.Contains("storageCustomer.MoveItems(true, new uint[0], false, true);", source);
            Assert.Contains("storageCustomer.MoveItems(true, message.Ids, false, false);", source);
            Assert.Contains("storageCustomer.MoveItems(false, new uint[0], true, false);", source);
            Assert.Contains("storageCustomer.MoveItems(false, new uint[0], false, true);", source);
            Assert.Contains("storageCustomer.MoveItems(false, message.Ids, false, false);", source);
            Assert.Contains("storageCustomer.WithdrawQuantities(requests);", source);
            Assert.DoesNotContain("TryGetStorageStackInfo", source);
            Assert.DoesNotContain("StorageQuantityTransferScaler", source);
        }

        [Fact]
        public void QuantityWithdrawal_RebindsShortcutsAfterInventoryMessages()
        {
            foreach (var relativePath in StorageCustomerFiles)
            {
                var source = ReadRepositoryFile(relativePath);
                var moveItem = ExtractMethod(source, "public override bool MoveItem", "public override bool SetKamas");

                Assert.Contains("TakeItemBack(", moveItem);
                Assert.Contains("Character.Shortcuts.RebindUnavailableItemShortcut(returnedItem);", moveItem);
                Assert.True(
                    moveItem.IndexOf("Character.Shortcuts.RebindUnavailableItemShortcut(returnedItem);") >
                    moveItem.IndexOf("TakeItemBack("),
                    $"The shortcut must be rebound after the withdrawal messages in {relativePath}.");
            }
        }

        [Fact]
        public void Withdrawal_LimitsQuantityToInventoryPods()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);
                var withdrawal = ExtractMethod(source, "public BasePlayerItem TakeItemBack", "public bool TakeItemsBack");

                Assert.Contains("Owner.Inventory.GetMaxAddableQuantity(", withdrawal);
                Assert.Contains("if (amount <= 0)", withdrawal);
            }
        }

        [Fact]
        public void BulkWithdrawal_UpdatesRemainingStorageStacksInsteadOfAlwaysDeleting()
        {
            foreach (var relativePath in StorageFiles)
            {
                var source = ReadRepositoryFile(relativePath);
                var withdrawal = ExtractMethod(source, "public bool TakeItemsBack", "public bool TakeKamas", "private void SendExchangeWeight");

                Assert.Contains("var updatedItems = new List<", withdrawal);
                Assert.Contains("if (!HasItem(item))", withdrawal);
                Assert.Contains("InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client, updatedItems)", withdrawal);
            }
        }

        [Fact]
        public void Inventory_GetMaxAddableQuantity_UsesSharedPodLimit()
        {
            Assert.Equal(20, HavenBagChest.LimitStorageQuantity(2800, 10, 50, 3000));
            Assert.Equal(0, HavenBagChest.LimitStorageQuantity(3000, 10, 50, 3000));

            var inventory = ReadRepositoryFile("server/stump.server.worldserver/game/items/player/Inventory.cs");
            Assert.Contains("public int GetMaxAddableQuantity(ItemTemplate item, int requestedQuantity)", inventory);
            Assert.Contains("HavenBagChest.LimitStorageQuantity(", inventory);
        }

        private static readonly string[] StorageFiles =
        {
            "server/stump.server.worldserver/game/items/player/Bank.cs",
            "server/stump.server.worldserver/game/items/player/HavenBagChest.cs",
            "server/stump.server.worldserver/game/items/player/MountInventory.cs"
        };

        private static readonly string[] StorageCustomerFiles =
        {
            "server/stump.server.worldserver/game/Exchanges/Bank/BankCustomer.cs",
            "server/stump.server.worldserver/game/Exchanges/HavenBag/HavenBagChestCustomer.cs",
            "server/stump.server.worldserver/game/Exchanges/Mount/MountCustomer.cs"
        };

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

        private static string ExtractMethod(string source, string startMarker, params string[] endMarkers)
        {
            var start = source.IndexOf(startMarker, System.StringComparison.Ordinal);
            Assert.True(start >= 0, $"Missing method marker '{startMarker}'.");
            var endCandidates = endMarkers
                .Select(marker => source.IndexOf(marker, start + startMarker.Length, System.StringComparison.Ordinal))
                .Where(index => index > start)
                .ToArray();
            var end = endCandidates.Length == 0 ? -1 : endCandidates.Min();
            Assert.True(end > start, $"Missing end marker after '{startMarker}'.");
            return source.Substring(start, end - start);
        }

        private static int LastIndexOfAny(string source, params string[] markers)
        {
            return markers.Max(marker => source.LastIndexOf(marker, System.StringComparison.Ordinal));
        }

        private sealed class TestItemsCollection : ItemsCollection<TestItem>
        {
        }

        private sealed class TestItem : Stump.Server.WorldServer.Game.Items.Item
        {
            public TestItem(int guid, uint stack)
            {
                Guid = guid;
                Stack = stack;
                Effects = new List<Stump.Server.WorldServer.Game.Effects.Instances.EffectBase>();
            }

            public override ObjectItem GetObjectItem()
            {
                return null;
            }
        }
    }
}
