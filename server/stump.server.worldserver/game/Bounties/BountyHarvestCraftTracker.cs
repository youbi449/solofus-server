using NLog;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items.Player;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Passive progress tracking for harvest/craft bounty contracts (SOLOFUS).
    /// Subscribes to Character.HarvestItem / Character.CraftItem and records
    /// progress to BountySlotManager, so gathering and crafting contracts advance
    /// while playing instead of requiring a round-trip to the board.
    /// Created and subscribed at character login (Character.LoadRecord), same
    /// lifecycle as BountyFightTracker.
    /// </summary>
    public class BountyHarvestCraftTracker
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly Character _character;
        private bool _isSubscribed;

        public BountyHarvestCraftTracker(Character character)
        {
            _character = character;
        }

        public void Subscribe()
        {
            if (_isSubscribed)
                return;

            _character.HarvestItem += OnHarvestItem;
            _character.CraftItem += OnCraftItem;
            _isSubscribed = true;

            Logger.Debug("[BountyHarvestCraftTracker] Subscribed for character {0}", _character.Name);
        }

        public void Unsubscribe()
        {
            if (!_isSubscribed)
                return;

            _character.HarvestItem -= OnHarvestItem;
            _character.CraftItem -= OnCraftItem;
            _isSubscribed = false;

            Logger.Debug("[BountyHarvestCraftTracker] Unsubscribed for character {0}", _character.Name);
        }

        private void OnHarvestItem(ItemTemplate item, int quantity)
        {
            if (item == null || quantity <= 0)
                return;

            BountyContractLifecycle.Instance.Progress(_character, BountyProgressEvent.Harvest(item.Id, quantity));
        }

        private void OnCraftItem(BasePlayerItem item, int quantity)
        {
            if (item == null || quantity <= 0)
                return;

            BountyContractLifecycle.Instance.Progress(_character, BountyProgressEvent.Craft(item.Template.Id, quantity));
        }
    }
}
