using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.HavenBags;
using Stump.Server.WorldServer.Database.Items.Craft;
using Stump.Server.WorldServer.Database.Quests;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class SaveDirtyRecordTests
    {
        [Fact]
        public void QuestRecord_BecomesDirtyWhenMutableDataChanges()
        {
            var record = new QuestRecord { StepId = 10, Finished = false };
            record.IsDirty = false;

            record.StepId = 11;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void QuestObjectiveStatus_BecomesDirtyWhenProgressChanges()
        {
            var record = new QuestObjectiveStatus { Status = false, Completion = 1 };
            record.IsDirty = false;

            record.Completion = 2;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void AccountRelation_BecomesDirtyWhenTypeChanges()
        {
            var record = new AccountRelation { Type = AccountRelationType.Friend };
            record.IsDirty = false;

            record.Type = AccountRelationType.Ignored;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void CharacterSpellRecord_BecomesDirtyWhenLevelChanges()
        {
            var record = new CharacterSpellRecord { Level = 1 };
            record.IsDirty = false;

            record.Level = 2;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void CraftItemRecord_BecomesDirtyWhenAmountChanges()
        {
            var record = new CraftItemRecord { Amount = 1 };
            record.IsDirty = false;

            record.Amount = 2;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void HavenBagRecord_BecomesDirtyWhenThemeChanges()
        {
            var record = new HavenBagRecord { ThemeId = 1 };
            record.IsDirty = false;

            record.ThemeId = 2;

            Assert.True(record.IsDirty);
        }

        [Fact]
        public void HavenBagFurnitureRecord_BecomesDirtyWhenCellChanges()
        {
            var record = new HavenBagFurnitureRecord { CellId = 1 };
            record.IsDirty = false;

            record.CellId = 2;

            Assert.True(record.IsDirty);
        }
    }
}
