using System;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Quests.Objectives
{
    public class BringItemsToObjective : QuestObjective
    {
        public BringItemsToObjective(Character character, QuestObjectiveTemplate template, bool finished, int npcId, int amount, int itemId, bool delete)
            : base(character, template, finished)
        {
            Npc = NpcManager.Instance.GetNpcTemplate(npcId);
            Amount = amount;
            Item = ItemManager.Instance.TryGetTemplate(itemId);
            Delete = delete;
        }

        public BringItemsToObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus status, int npcId, int amount, int itemId, bool delete)
           : base(character, template, status)
        {
            Npc = NpcManager.Instance.GetNpcTemplate(npcId);
            Amount = amount;
            Item = ItemManager.Instance.TryGetTemplate(itemId);
            Delete = delete;
        }

        public NpcTemplate Npc
        {
            get;
            set;
        }

        public int Amount
        {
            get;
            set;
        }

        public ItemTemplate Item
        {
            get;
            set;
        }

        public bool Delete
        {
            get;
            set;
        }

        public override void EnableObjective()
        {
            Character.InteractingWith += CharacterOnInteractingWith;
            Character.Inventory.ItemAdded += OnInventoryItemAdded;
            Character.Inventory.ItemRemoved += OnInventoryItemRemoved;
            Character.Inventory.ItemStackChanged += OnInventoryItemStackChanged;
        }

        public override void DisableObjective()
        {
            Character.InteractingWith -= CharacterOnInteractingWith;
            Character.Inventory.ItemAdded -= OnInventoryItemAdded;
            Character.Inventory.ItemRemoved -= OnInventoryItemRemoved;
            Character.Inventory.ItemStackChanged -= OnInventoryItemStackChanged;
        }

        private void CharacterOnInteractingWith(Character character, Npc npc, NpcActionTypeEnum actionType, NpcAction action)
        {
            if (!(action is NpcTalkAction) || npc.Template.Id != Template.Parameter0)
                return;

            // IsSatisfied checks if we have enough items
            if (IsSatisfied())
            {
                // Items removal is now handled in CompleteObjective
                CompleteObjective();
            }
        }

        private void OnInventoryItemAdded(ItemsCollection<BasePlayerItem> sender, BasePlayerItem item)
        {
            NotifyInventoryProgressChanged(item);
        }

        private void OnInventoryItemRemoved(ItemsCollection<BasePlayerItem> sender, BasePlayerItem item)
        {
            NotifyInventoryProgressChanged(item);
        }

        private void OnInventoryItemStackChanged(ItemsCollection<BasePlayerItem> sender, BasePlayerItem item, int difference)
        {
            NotifyInventoryProgressChanged(item);
        }

        private void NotifyInventoryProgressChanged(BasePlayerItem item)
        {
            if (Finished || Item == null || item == null || item.Template != Item)
                return;

            SendProgressUpdate();
        }

        private int GetCurrentItemCount()
        {
            if (Item == null)
                return 0;

            return Character.Inventory.GetItems()
                .Where(x => x.Template == Item)
                .Sum(x => (int)x.Stack);
        }

        public override QuestObjectiveInformations GetQuestObjectiveInformations()
        {
            // Format: {item,ItemId::Quantity} pour les items (clickable link)
            // Format: {npc,NpcId} pour les NPCs (clickable link)
            var itemName = Item != null
                ? $"{{item,{Item.Id}}}"
                : Template.Parameter1.ToString();

            var npcName = Npc != null
                ? $"{{npc,{Npc.Id}}}"
                : Template.Parameter0.ToString();

            var currentCount = System.Math.Min(GetCurrentItemCount(), Amount);

            // Send pre-formatted text as first param for UI display
            // Format: "Apporter [Item] à [NPC]" ou "[Item] apporté à [NPC]" si complété
            var formattedText = ObjectiveRecord.Status
                ? $"{itemName} apporté à {npcName}"
                : $"Apporter {itemName} à {npcName}";

            var dialogParams = new[]
            {
                formattedText,      // UI will display this directly
                npcName,            // NPC link
                itemName,           // Item link
                Amount.ToString()   // Quantity
            };

            // Protocol: objectiveStatus = true means ACTIVE, false means COMPLETED
            return new QuestObjectiveInformationsWithCompletion(
                (ushort)Template.Id,
                !ObjectiveRecord.Status,
                dialogParams,
                (ushort)currentCount,
                (ushort)Amount);
        }

        public override bool CanSee()
        {
            return GetCurrentItemCount() >= Amount;
        }

        public override int Completion()
        {
            return System.Math.Min(GetCurrentItemCount(), Amount);
        }

        public override bool IsSatisfied()
        {
            if (Finished)
                return true;

            return GetCurrentItemCount() >= Amount;
        }

        public override void CompleteObjective() // Called by QuestReplyParser or manually
        {
            if (Finished)
                return;

            DisableObjective();

            // Ensure items are removed if they exist (and Delete is true)
            // This handles the case where QuestReplyParser calls CompleteObjective directly
            if (Delete)
            {
                var remainingToRemove = Amount;
                foreach (var item in Character.Inventory.GetItems().Where(x => x.Template == Item).ToArray())
                {
                    if (remainingToRemove <= 0)
                        break;

                    var removed = Character.Inventory.RemoveItem(item, System.Math.Min(remainingToRemove, (int)item.Stack));
                    remainingToRemove -= removed;
                }
            }

            base.CompleteObjective();
        }
    }
}
