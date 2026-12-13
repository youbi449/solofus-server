using System.Linq;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Game.Jobs;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class LowLevelRecipeOverrideTests
    {
        [Fact]
        public void CorrectionsPreserveRecipeIdentityAndHaveValidIngredients()
        {
            Assert.Equal(9, LowLevelRecipeOverrides.Changes.Select(c => c.Id).Distinct().Count());
            foreach (var change in LowLevelRecipeOverrides.Changes)
            {
                var recipe = new RecipeRecord { Id = change.Id, IngredientIdsCSV = change.BeforeIds,
                    QuantitiesBin = change.BeforeQuantities, JobId = 16, SkillId = 12, ResultLevel = 40 };
                Assert.True(LowLevelRecipeOverrides.TryApply(recipe, change));
                Assert.Equal(40u, recipe.ResultLevel);
                Assert.Equal(16, recipe.JobId);
                Assert.Equal(12, recipe.SkillId);
                Assert.Equal(recipe.IngredientIds.Length, recipe.Quantities.Length);
                Assert.Equal(recipe.IngredientIds.Length, recipe.IngredientIds.Distinct().Count());
                Assert.All(recipe.Quantities, q => Assert.True(q > 0));
                var after = recipe.IngredientIdsCSV;
                Assert.False(LowLevelRecipeOverrides.TryApply(recipe, change));
                Assert.Equal(after, recipe.IngredientIdsCSV);
            }
        }

        [Fact]
        public void DivergedDatabaseRecipeIsNeverSilentlyOverwritten()
        {
            var change = LowLevelRecipeOverrides.Changes[0];
            var recipe = new RecipeRecord { Id = change.Id, IngredientIdsCSV = change.BeforeIds,
                QuantitiesBin = "99,99,99" };
            Assert.False(LowLevelRecipeOverrides.TryApply(recipe, change));
            Assert.Equal("99,99,99", recipe.QuantitiesBin);
        }

        [Fact]
        public void ReorderedIngredientCollisionCannotCraftTheWrongResult()
        {
            var change = LowLevelRecipeOverrides.Changes[0];
            var recipe = new RecipeRecord { Id = change.Id, SkillId = 12,
                IngredientIdsCSV = change.BeforeIds, QuantitiesBin = change.BeforeQuantities };
            var collision = new RecipeRecord { Id = 99, SkillId = 12,
                IngredientIds = new[] { 2425, 383 }, Quantities = new[] { 1u, 15u } };
            Assert.False(LowLevelRecipeOverrides.TryApply(recipe, change, new[] { recipe, collision }));
            Assert.Equal(change.BeforeIds, recipe.IngredientIdsCSV);
            collision.SkillId = 99;
            Assert.True(LowLevelRecipeOverrides.TryApply(recipe, change, new[] { recipe, collision }));
        }
    }
}
