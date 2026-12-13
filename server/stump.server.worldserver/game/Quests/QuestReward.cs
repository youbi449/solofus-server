using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Quests
{
    public class QuestReward
    {
        public QuestReward(QuestRewardTemplate template)
        {
            Template = template;
        }

        public QuestRewardTemplate Template
        {
            get;
            set;
        }

        private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();

        public void GiveReward(Character character)
        {
            // DEBUG: Log reward details
            logger.Debug($"QuestReward.GiveReward: RewardId={Template.Id}, StepId={Template.StepId}, " +
                $"ItemsRewardCSV='{Template.ItemsRewardCSV}', ItemQuantitiesRewardCSV='{Template.ItemQuantitiesRewardCSV}', " +
                $"ItemsReward={Template.ItemsReward?.Length ?? -1}, ItemQuantitiesReward={Template.ItemQuantitiesReward?.Length ?? -1}");

            // Check level conditions
            if (Template.LevelMin > 0 && character.Level < Template.LevelMin)
            {
                logger.Debug($"QuestReward.GiveReward: Skipped RewardId={Template.Id} - character level {character.Level} < LevelMin {Template.LevelMin}");
                return;
            }
            if (Template.LevelMax > 0 && character.Level > Template.LevelMax)
            {
                logger.Debug($"QuestReward.GiveReward: Skipped RewardId={Template.Id} - character level {character.Level} > LevelMax {Template.LevelMax}");
                return;
            }

            // Give Items
            if (Template.ItemsReward != null && Template.ItemQuantitiesReward != null && Template.ItemsReward.Length == Template.ItemQuantitiesReward.Length)
            {
                logger.Info($"QuestReward.GiveReward: Giving {Template.ItemsReward.Length} item(s) for RewardId={Template.Id}");
                for (int i = 0; i < Template.ItemsReward.Length; i++)
                {
                    var itemTemplate = ItemManager.Instance.TryGetTemplate(Template.ItemsReward[i]);
                    if (itemTemplate == null)
                    {
                        logger.Error($"QuestReward: Item {Template.ItemsReward[i]} not found for reward {Template.Id}");
                        continue;
                    }

                    var quantity = Template.ItemQuantitiesReward[i];
                    logger.Info($"QuestReward.GiveReward: Adding item {itemTemplate.Name} (ID={itemTemplate.Id}) x{quantity} to {character.Name}");
                    character.Inventory.AddItem(itemTemplate, quantity);
                    character.SendInformationMessage(
                        TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE,
                        21,
                        quantity,
                        itemTemplate.Id);
                }
            }
            else if (Template.ItemsReward != null && Template.ItemsReward.Length > 0)
            {
                logger.Error($"QuestReward: Mismatch in Items/Quantities for reward {Template.Id} - " +
                    $"ItemsReward.Length={Template.ItemsReward?.Length ?? -1}, ItemQuantitiesReward.Length={Template.ItemQuantitiesReward?.Length ?? -1}");
            }

            // Give Titles
            if (Template.TitlesReward != null)
            {
                foreach (var titleId in Template.TitlesReward)
                {
                    character.AddTitle((short)titleId);
                }
            }

            // Give Ornaments
            if (Template.OrnamentsReward != null)
            {
                foreach (var ornamentId in Template.OrnamentsReward)
                {
                    character.AddOrnament((short)ornamentId);
                }
            }
        }
    }
}
