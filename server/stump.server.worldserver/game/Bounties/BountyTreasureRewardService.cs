using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyTreasureRewardService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public static bool TryGiveTreasure(Character character, BountySlotRecord contract)
        {
            var treasureTemplate = ItemManager.Instance.TryGetTemplate(contract.TreasureItemId);
            if (treasureTemplate == null)
            {
                Logger.Error("[BountyTreasureRewardService] Treasure item {0} not found!", contract.TreasureItemId);
                return false;
            }

            var treasureEffects = BountyTreasureMetadata.BuildContractEffects(contract);
            var treasureItem = treasureEffects.Count > 0
                ? character.Inventory.AddItem(treasureTemplate, treasureEffects, 1)
                : character.Inventory.AddItem(treasureTemplate, 1);
            if (treasureItem == null)
            {
                Logger.Warn("[BountyTreasureRewardService] Failed to add treasure item for Character {0}", character.Name);
                return false;
            }

            Logger.Info("[BountyTreasureRewardService] Character {0} completed bounty '{1}', received {2}",
                character.Name, contract.DisplayName, treasureTemplate.Name);

            if (character.Client != null)
            {
                character.SendInformationMessage(
                    TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE,
                    21,
                    1,
                    treasureTemplate.Id);
            }

            return true;
        }
    }
}
