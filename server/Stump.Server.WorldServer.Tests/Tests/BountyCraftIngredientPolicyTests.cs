using System.Collections.Generic;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyCraftIngredientPolicyTests
    {
        [Fact]
        public void IncarnamRequiresEveryCraftIngredientToBeLocal()
        {
            Assert.True(BountyZoneItemsResolver.RequiresAllBountyIngredients(BountySlotManager.INCARNAM_AREA_ID));
        }

        [Fact]
        public void MainlandKeepsTheOpenIngredientRule()
        {
            Assert.False(BountyZoneItemsResolver.RequiresAllBountyIngredients(1));
        }

        [Fact]
        public void StrictRuleRejectsRecipeWithOneMissingIngredient()
        {
            var availableIngredients = new HashSet<int> { 100, 200 };

            var result = BountyZoneItemsResolver.AreRecipeIngredientsAvailable(
                new[] { 100, 200, 300 }, availableIngredients, requireAll: true);

            Assert.False(result);
        }

        [Fact]
        public void StrictRuleAcceptsRecipeWhenEveryIngredientIsLocal()
        {
            var availableIngredients = new HashSet<int> { 100, 200, 300 };

            var result = BountyZoneItemsResolver.AreRecipeIngredientsAvailable(
                new[] { 100, 200, 300 }, availableIngredients, requireAll: true);

            Assert.True(result);
        }

        [Fact]
        public void OpenRuleStillAcceptsRecipeWithOneLocalIngredient()
        {
            var availableIngredients = new HashSet<int> { 100 };

            var result = BountyZoneItemsResolver.AreRecipeIngredientsAvailable(
                new[] { 100, 200, 300 }, availableIngredients, requireAll: false);

            Assert.True(result);
        }
    }
}
