using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Items;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class FightLootTests
    {
        [Fact]
        public void PetLootKeepsNormalAndProdigyCountsSeparate()
        {
            var loot = new FightLoot();

            loot.AddItem(new DroppedItem(1728, 1));
            loot.AddItem(new DroppedItem(1728, 1)
            {
                IsProdigy = true,
                ProdigyAmount = 1,
            });

            var item = loot.Items[1728];

            Assert.Equal((uint)2, item.Amount);
            Assert.Equal((uint)1, item.ProdigyAmount);
            Assert.Equal((uint)1, item.NormalAmount);
        }

        [Fact]
        public void AddItemAmountKeepsTheRequestedQuantity()
        {
            var loot = new FightLoot();

            loot.AddItem(1728, 3);
            loot.AddItem(1728, 2);

            Assert.Equal((uint)5, loot.Items[1728].Amount);
        }
    }
}
