using System.Drawing;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Items.Player.Custom
{
    public sealed class ResourceProtectorBagItem : BasePlayerItem
    {
        public ResourceProtectorBagItem(Character owner, PlayerItemRecord record)
            : base(owner, record)
        {
        }

        public override uint UseItem(int amount = 1, Cell targetCell = null, Character target = null)
        {
            int resourceItemId;
            if (!ResourceProtectorCatalog.TryGetResourceForBag(Template.Id, out resourceItemId))
                return 0;

            var resource = ItemManager.Instance.TryGetTemplate(resourceItemId);
            var resourceAmount = amount * ResourceProtectorCatalog.BagResourceAmount;
            if (resource == null || Owner.Inventory.IsFull(resource, resourceAmount))
            {
                Owner.SendServerMessage("Votre inventaire est plein. Le sac ne peut pas être ouvert.", Color.Red);
                return 0;
            }

            Owner.Inventory.AddItem(resource, resourceAmount);
            InventoryHandler.SendObtainedItemWithBonusMessage(Owner.Client, resource, resourceAmount, 0);
            return (uint)amount;
        }
    }
}
