using Stump.Server.WorldServer.Game.Adventurers;
using System.Linq;
using NLog;
using Stump.Server.BaseServer.Commands;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Commands
{
    public class AdventurerEquipmentDebugCommand : CommandBase
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public override string[] Aliases
        {
            get { return new[] { "compequip", "adventurerequip" }; }
        }

        public override string Description
        {
            get { return "Debug adventurer equipment system"; }
        }

        public override void Execute(WorldClient client, string[] args)
        {
            if (args.Length == 0)
            {
                client.Character.SendInformationMessage("Usage: .compequip <test|reequip>");
                return;
            }

            var command = args[0].ToLower();

            switch (command)
            {
                case "test":
                    TestEquipmentSystem(client);
                    break;
                case "reequip":
                    ReequipAdventurer(client);
                    break;
                default:
                    client.Character.SendInformationMessage("Usage: .compequip <test|reequip>");
                    break;
            }
        }

        private void TestEquipmentSystem(WorldClient client)
        {
            try
            {
                client.Character.SendInformationMessage("[DEBUG] Testing equipment system...");

                var adventurer = ResolveAdventurer(client);

                if (adventurer == null)
                {
                    client.Character.SendInformationMessage("[DEBUG] No adventurer found. Summon one first.");
                    return;
                }

                client.Character.SendInformationMessage($"[DEBUG] Found adventurer: {adventurer.Name} (Level {adventurer.Level})");

                // Check adventurer's current equipment
                int equippedItems = 0;
                foreach (var slot in System.Enum.GetValues(typeof(Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum)))
                {
                    var inventorySlot = (Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum)slot;
                    if (IsEquipmentSlot(inventorySlot))
                    {
                        var item = adventurer.Inventory.TryGetItem(inventorySlot);
                        if (item != null)
                        {
                            equippedItems++;
                            client.Character.SendInformationMessage($"[DEBUG] Slot {inventorySlot}: {item.Template.Name}");
                        }
                        else
                        {
                            client.Character.SendInformationMessage($"[DEBUG] Slot {inventorySlot}: Empty");
                        }
                    }
                }

                client.Character.SendInformationMessage($"[DEBUG] Total equipped items: {equippedItems}");

                // Test item availability
                var allItems = ItemManager.Instance.GetTemplates();
                var itemCount = allItems?.Count() ?? 0;
                client.Character.SendInformationMessage($"[DEBUG] Total items in database: {itemCount}");

                if (itemCount > 0)
                {
                    var equipmentItems = allItems.Where(item => IsEquipmentItem(item)).Take(5);
                    client.Character.SendInformationMessage($"[DEBUG] Sample equipment items:");
                    foreach (var item in equipmentItems)
                    {
                        client.Character.SendInformationMessage($"[DEBUG] - {item.Name} (Lv {item.Level}, Type {item.Type.Id})");
                    }
                }
            }
            catch (System.Exception ex)
            {
                client.Character.SendInformationMessage($"[DEBUG] Error testing equipment: {ex.Message}");
                logger.Error(ex, "Error in AdventurerEquipmentDebugCommand.TestEquipmentSystem");
            }
        }

        private void ReequipAdventurer(WorldClient client)
        {
            try
            {
                var adventurer = ResolveAdventurer(client);

                if (adventurer == null)
                {
                    client.Character.SendInformationMessage("[DEBUG] No adventurer found. Summon one first.");
                    return;
                }

                client.Character.SendInformationMessage($"[DEBUG] Re-equipping adventurer: {adventurer.Name}");

                // Clear existing equipment
                foreach (var item in adventurer.Inventory.GetEquipedItems().ToArray())
                    adventurer.Inventory.MoveItem(item, CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED, true);

                var result = AdventurerEquipmentSelector.EnsureEquipped(adventurer);
                client.Character.SendInformationMessage(result
                    ? $"[DEBUG] Equipment applied. ForcedElement={adventurer.ForcedElement?.ToString() ?? "none"}"
                    : "[DEBUG] Equipment system found no viable equipment/element.");
            }
            catch (System.Exception ex)
            {
                client.Character.SendInformationMessage($"[DEBUG] Error re-equipping: {ex.Message}");
                logger.Error(ex, "Error in AdventurerEquipmentDebugCommand.ReequipAdventurer");
            }
        }

        private BotCharacter ResolveAdventurer(WorldClient client)
        {
            var actor = client.Character.Fighter?.Fight?.GetFighter<CompanionActor>(
                fighter => fighter is CompanionActor comp && comp.Master is BotCharacter bot && bot.Owner == client.Character);

            if (actor?.Master is BotCharacter botAdventurer)
                return botAdventurer;

            return AdventurerManager.Instance.GetAdventurers(client.Character).FirstOrDefault();
        }

        private bool IsEquipmentSlot(Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum slot)
        {
            return slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS ||
                   slot == Stump.DofusProtocol.Enums.CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD;
        }

        private bool IsEquipmentItem(Stump.Server.WorldServer.Database.Items.Templates.ItemTemplate item)
        {
            var itemType = (Stump.DofusProtocol.Enums.ItemTypeEnum)item.Type.Id;
            return itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.ÉPÉE ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.CHAPEAU ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.CAPE ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.AMULETTE ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.ANNEAU ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.CEINTURE ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.BOTTES ||
                   itemType == Stump.DofusProtocol.Enums.ItemTypeEnum.BOUCLIER;
        }

        public override string RequiredRole
        {
            get { return "GameMaster"; }
        }
    }
}
