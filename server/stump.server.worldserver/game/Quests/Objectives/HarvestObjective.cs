using System;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Exchanges.Craft;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;

namespace Stump.Server.WorldServer.Game.Quests.Objectives
{
    public class HarvestObjective : QuestObjective
    {
        private int m_completion;

        public HarvestObjective(Character character, QuestObjectiveTemplate template, bool finished, int itemId, int amount)
            : base(character, template, finished)
        {
            Item = ItemManager.Instance.TryGetTemplate(itemId);
            Amount = amount;
        }

        public HarvestObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus finished, int itemId, int amount)
          : base(character, template, finished)
        {
            Item = ItemManager.Instance.TryGetTemplate(itemId);
            Amount = amount;
        }

        public ItemTemplate Item
        {
            get;
        }

        public int Amount
        {
            get;
        }

        public int Completions
        {
            get { return ObjectiveRecord.Completion; }
            private set
            {
                m_completion = value;
                ObjectiveRecord.Completion = value;
            }
        }

        public override void EnableObjective()
        {
            Character.HarvestItem += OnItemHarvested;
        }

        private void OnItemHarvested(ItemTemplate item, int amount)
        {
            if (item.Id != Item.Id)
                return;

            Completions += amount;

            if (Completions >= Amount)
            {
                CompleteObjective();
            }
            else
            {
                SendProgressUpdate();
            }
        }

        public override void DisableObjective()
        {
            Character.HarvestItem -= OnItemHarvested;
        }

        public override QuestObjectiveInformations GetQuestObjectiveInformations()
        {
            var displayedCompletion = Math.Min(Completions, Amount);
            // Protocol: objectiveStatus = true means ACTIVE, false means COMPLETED
            return new QuestObjectiveInformationsWithCompletion((ushort)Template.Id, !ObjectiveRecord.Status, new string[0], (ushort)displayedCompletion, (ushort)Amount);
        }

        public override bool CanSee()
        {
            return true;
        }

        public override int Completion()
        {
            return Completions;
        }
    }
}
