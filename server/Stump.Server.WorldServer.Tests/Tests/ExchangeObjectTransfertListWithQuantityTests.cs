using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Exchanges;
using Stump.Server.WorldServer.Handlers;
using Stump.Server.WorldServer.Handlers.Inventory;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class ExchangeObjectTransfertListWithQuantityTests
    {
        [Fact]
        public void QuantityListToInventoryPacket_HasARegisteredWorldHandler()
        {
            var method = typeof(InventoryHandler).GetMethod(
                "HandleExchangeObjectTransfertListWithQuantityToInvMessage",
                BindingFlags.Public | BindingFlags.Static);

            Assert.NotNull(method);

            var attribute = method.GetCustomAttributes(typeof(WorldHandlerAttribute), false)
                .Cast<WorldHandlerAttribute>()
                .SingleOrDefault();

            Assert.NotNull(attribute);
            Assert.Equal(ExchangeObjectTransfertListWithQuantityToInvMessage.Id, attribute.MessageId);
        }

        [Fact]
        public void QuantityListToInventory_DelegatesOnceWithTypedRequests()
        {
            var storage = new RecordingStorageCustomer();

            InventoryHandler.HandleStorageQuantityWithdrawal(
                storage,
                new uint[] { 11, 22 },
                new uint[] { 7, 5 });

            Assert.Equal(1, storage.WithdrawCallCount);
            Assert.Collection(
                storage.LastRequests,
                request =>
                {
                    Assert.Equal(11u, request.ItemGuid);
                    Assert.Equal(7, request.Quantity);
                },
                request =>
                {
                    Assert.Equal(22u, request.ItemGuid);
                    Assert.Equal(5, request.Quantity);
                });
        }

        [Fact]
        public void QuantityListToInventory_RejectsInvalidPacketBeforeCallingStorage()
        {
            var storage = new RecordingStorageCustomer();

            InventoryHandler.HandleStorageQuantityWithdrawal(storage, new uint[] { 11 }, new uint[0]);
            InventoryHandler.HandleStorageQuantityWithdrawal(storage, new uint[] { 11, 11 }, new uint[] { 1, 1 });
            InventoryHandler.HandleStorageQuantityWithdrawal(storage, new uint[] { 0 }, new uint[] { 1 });
            InventoryHandler.HandleStorageQuantityWithdrawal(storage, new uint[] { 11 }, new uint[] { 0 });
            InventoryHandler.HandleStorageQuantityWithdrawal(
                storage,
                new uint[] { 11 },
                new[] { (uint)int.MaxValue + 1u });
            InventoryHandler.HandleStorageQuantityWithdrawal(
                storage,
                Enumerable.Range(1, StorageQuantityWithdrawal.MaxRequestCount + 1)
                    .Select(index => (uint)index)
                    .ToArray(),
                Enumerable.Repeat(1u, StorageQuantityWithdrawal.MaxRequestCount + 1).ToArray());

            Assert.Equal(0, storage.WithdrawCallCount);
        }

        [Fact]
        public void QuantityListToInventory_NotifiesTheStorageCustomerWithTheOutcome()
        {
            var storage = new RecordingStorageCustomer();

            InventoryHandler.HandleStorageQuantityWithdrawal(
                storage,
                new uint[] { 11 },
                new uint[] { 5 });

            Assert.Equal(1, storage.NotifyCallCount);
            Assert.Equal(StorageWithdrawalStatus.Applied, storage.LastOutcome.Status);
        }

        [Fact]
        public void QuantityListToInventoryPacket_RoundTripsWithoutProtocolChange()
        {
            var original = new ExchangeObjectTransfertListWithQuantityToInvMessage(
                new uint[] { 1, 127, 128, 4000000000 },
                new uint[] { 2, 128, 16384, int.MaxValue });
            byte[] payload;

            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ExchangeObjectTransfertListWithQuantityToInvMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(166u, decoded.MessageId);
            Assert.Equal(original.Ids, decoded.Ids);
            Assert.Equal(original.Qtys, decoded.Qtys);
        }

        private sealed class RecordingStorageCustomer : IStorageCustomer
        {
            public int WithdrawCallCount { get; private set; }

            public IReadOnlyList<StorageQuantityRequest> LastRequests { get; private set; }

            public int NotifyCallCount { get; private set; }

            public StorageWithdrawalResult LastOutcome { get; private set; }

            public void MoveItems(bool store, IEnumerable<uint> guids, bool all, bool existing)
            {
            }

            public StorageWithdrawalResult WithdrawQuantities(
                IReadOnlyList<StorageQuantityRequest> requests)
            {
                WithdrawCallCount++;
                LastRequests = requests.ToArray();
                return new StorageWithdrawalResult(StorageWithdrawalStatus.Applied, LastRequests, LastRequests);
            }

            public void NotifyWithdrawalOutcome(StorageWithdrawalResult result)
            {
                NotifyCallCount++;
                LastOutcome = result;
            }
        }
    }
}
