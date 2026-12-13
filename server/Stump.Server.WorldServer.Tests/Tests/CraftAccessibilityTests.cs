using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class CraftAccessibilityTests
    {
        private static RecipeRecord Recipe(int id, uint level, params int[] ingredients) => new RecipeRecord
        { Id = id, ResultLevel = level, JobId = 16, IngredientIds = ingredients,
            Quantities = System.Linq.Enumerable.Repeat(1u, ingredients.Length).ToArray() };

        [Fact]
        public void InsufficientCraftLevelDoesNotBecomeAvailableBecauseIngredientsAreEasy()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 40, 2) },
                new[] { new CraftAccessibility.Source { ItemId = 2, Level = 1 } });
            Assert.False(graph.Evaluate(1, 100, job => 39).Accessible);
            Assert.True(graph.Evaluate(1, 100, job => 40).Accessible);
        }

        [Fact]
        public void OneEasyIngredientCannotHideTheHighLevelIngredient()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 20, 2, 3) },
                new[] { new CraftAccessibility.Source { ItemId = 2, Level = 1 }, new CraftAccessibility.Source { ItemId = 3, Level = 100 } });
            Assert.Equal(3, graph.Evaluate(1, 40, job => 40).BlockingItemId);
        }

        [Fact]
        public void AlternativeLowLevelDropMakesAResourceAccessible()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 20, 2) },
                new[] { new CraftAccessibility.Source { ItemId = 2, Level = 100 }, new CraftAccessibility.Source { ItemId = 2, Level = 10 } });
            Assert.True(graph.Evaluate(1, 20, job => 20).Accessible);
        }

        [Fact]
        public void SubRecipeRequiresItsOwnJobAndSources()
        {
            var sub = Recipe(2, 60, 3); sub.JobId = 2;
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 20, 2), [2] = sub },
                new[] { new CraftAccessibility.Source { ItemId = 3, Level = 1 } });
            Assert.False(graph.Evaluate(1, 40, job => job == 16 ? 100 : 1).Accessible);
            Assert.True(graph.Evaluate(1, 40, job => 100).Accessible);
        }

        [Fact]
        public void CyclesAndUnknownSourcesFailClosed()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 1, 2), [2] = Recipe(2, 1, 1) },
                new CraftAccessibility.Source[0]);
            Assert.False(graph.Evaluate(1, 100, job => 100).Accessible);
            Assert.False(graph.Evaluate(3, 100, job => 100).Accessible);
        }

        [Fact]
        public void SharedIngredientIsNotMistakenForCycleAndQuantityCounts()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 1, 2, 2) },
                new[] { new CraftAccessibility.Source { ItemId = 2, Level = 1, Effort = 30 } });
            Assert.Equal(60d, graph.Evaluate(1, 1, job => 1).Effort);
            Assert.False(graph.Evaluate(1, 1, job => 1, quantity: 3).Accessible);
        }

        [Fact]
        public void HarvestLevelAndIncarnamBoundaryAreRespected()
        {
            var graph = new CraftAccessibility(new Dictionary<int, RecipeRecord> { [1] = Recipe(1, 1, 2) },
                new[] { new CraftAccessibility.Source { ItemId = 2, Level = 1, JobId = 2, JobLevel = 80, AreaId = 1 } });
            Assert.False(graph.Evaluate(1, 100, job => job == 2 ? 79 : 100).Accessible);
            Assert.True(graph.Evaluate(1, 100, job => 100).Accessible);
            Assert.False(graph.Evaluate(1, 100, job => 100, areaId: 45).Accessible);
        }
    }
}
