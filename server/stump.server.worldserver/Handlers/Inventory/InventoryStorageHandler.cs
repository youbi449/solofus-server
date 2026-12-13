using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Game.Actors.RolePlay.TaxCollectors;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Services;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Handlers.Inventory
{
    public partial class InventoryHandler : WorldHandlerContainer
    {
        public static void SendStorageInventoryContentMessage(IPacketReceiver client, TaxCollectorNpc taxCollector)
        {
            SendItemTemplateOverlay(client, taxCollector.Bag);
            client.Send(taxCollector.GetStorageInventoryContent());
        }

        public static void SendStorageInventoryContentMessage(IPacketReceiver client, Bank bank)
        {
            var items = bank.ToArray();
            SendItemTemplateOverlay(client, items);
            client.Send(new StorageInventoryContentMessage(items.Select(x => x.GetObjectItem()).ToArray(), (ulong)bank.Kamas));
        }

        public static void SendStorageInventoryContentMessage(IPacketReceiver client, HavenBagChest chest)
        {
            var items = chest.ToArray();
            SendItemTemplateOverlay(client, items);
            client.Send(new StorageInventoryContentMessage(items.Select(x => x.GetObjectItem()).ToArray(), 0));
        }

        public static void SendRecipeBankSnapshotMessage(Character character)
        {
            // Le suivi de recettes (liste de courses) doit voir tout ce que le
            // joueur possede hors du sac — banque, coffre de Havre-Sac et
            // inventaire de monture — sans qu'il ait a ouvrir chaque interface.
            //
            // Les UID sont alloues par table (accounts_items_bank,
            // characters_items_havenbag_chest, characters_mounts_items...),
            // donc deux storages peuvent porter le meme UID. La vue client ne
            // garde qu'un objet par UID : on fusionne par GID (quantites
            // sommees) pour eviter qu'un item en ecrase un autre.
            var mountItems = character.EquippedMount != null && character.EquippedMount.Inventory != null
                ? character.EquippedMount.Inventory.ToArray().Cast<IPersistantItem>()
                : Enumerable.Empty<IPersistantItem>();
            var allItems = character.Bank.ToArray().Cast<IPersistantItem>()
                .Concat(character.HavenBagChest.ToArray().Cast<IPersistantItem>())
                .Concat(mountItems)
                .Where(x => x != null && x.Template != null && ItemManager.Instance.IsClient273Item(x.Template.Id))
                .ToArray();
            var grouped = allItems.GroupBy(x => x.Template.Id).ToArray();

            var objects = grouped.Select(group =>
            {
                var first = group.First();
                var objectItem = first.GetObjectItem();
                objectItem.Quantity = (uint)group.Sum(x => (long)x.Stack);
                return objectItem;
            }).ToArray();

            SendItemTemplateOverlay(character.Client, allItems);
            character.Client.Send(new StorageInventoryContentMessage(objects, (ulong)character.Bank.Kamas));
            NLog.LogManager.GetCurrentClassLogger().Info(
                "RecipeBankSnapshot: StorageInventoryContent count={0}",
                objects.Length);
        }

        public static void SendStorageKamasUpdateMessage(IPacketReceiver client, ulong kamas)
        {
            client.Send(new StorageKamasUpdateMessage(kamas));
        }

        public static void SendStorageObjectRemoveMessage(IPacketReceiver client, IItem item)
        {
            client.Send(new StorageObjectRemoveMessage((uint)item.Guid));
        }

        public static void SendStorageObjectUpdateMessage(IPacketReceiver client, IItem item)
        {
            SendItemTemplateOverlay(client, item);
            client.Send(new StorageObjectUpdateMessage(item.GetObjectItem()));
        }

        public static void SendStorageObjectsRemoveMessage(IPacketReceiver client, IEnumerable<int> guids)
        {
            client.Send(new StorageObjectsRemoveMessage(guids.Select(x => (uint)x).ToArray()));
        }

        public static void SendStorageObjectsUpdateMessage(IPacketReceiver client, IEnumerable<IItem> items)
        {
            var materialized = items.ToArray();
            SendItemTemplateOverlay(client, materialized);
            client.Send(new StorageObjectsUpdateMessage(materialized.Select(x => x.GetObjectItem()).ToArray()));
        }
    }
}
