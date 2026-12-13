using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Exchanges
{
    internal static class StorageQuantityTransferScaler
    {
        internal static bool TryInferRequestedCraftCount(
            IReadOnlyDictionary<int, long> aggregatedQuantities,
            IEnumerable<RecipeIngredientSet> recipes,
            out int craftCount)
        {
            craftCount = 0;
            if (aggregatedQuantities == null || aggregatedQuantities.Count == 0 || recipes == null)
                return false;

            var exact = new CraftCountMatch();
            var subset = new CraftCountMatch();

            foreach (var recipe in recipes)
            {
                if (!IsValidRecipe(recipe) ||
                    !TryGetCraftCount(aggregatedQuantities, recipe, out var candidateCraftCount))
                {
                    continue;
                }

                var target = recipe.IngredientIds.Length == aggregatedQuantities.Count
                    ? exact
                    : subset;
                target.Add(candidateCraftCount);
            }

            var selected = exact.HasMatches ? exact : subset;
            if (!selected.HasMatches || selected.IsAmbiguous)
                return false;

            craftCount = selected.CraftCount;
            return craftCount > 0;
        }

        internal static StorageQuantityRequest[] ScaleToCraftCount(
            IReadOnlyList<StorageWithdrawalLine> lines,
            IReadOnlyDictionary<int, long> aggregatedQuantities,
            int requestedCraftCount,
            int craftCount)
        {
            if (lines == null || aggregatedQuantities == null || requestedCraftCount <= 0 ||
                craftCount <= 0 || craftCount > requestedCraftCount)
            {
                throw new ArgumentException("Invalid storage withdrawal scale request.");
            }

            var remainingByTemplate = aggregatedQuantities.ToDictionary(
                pair => pair.Key,
                pair => pair.Value / requestedCraftCount * craftCount);
            var scaled = new List<StorageQuantityRequest>(lines.Count);

            foreach (var line in lines)
            {
                var remaining = remainingByTemplate[line.Stack.TemplateId];
                var quantity = (int)Math.Min(line.Request.Quantity, remaining);
                if (quantity <= 0)
                    continue;

                scaled.Add(new StorageQuantityRequest(line.Request.ItemGuid, quantity));
                remainingByTemplate[line.Stack.TemplateId] -= quantity;
            }

            if (remainingByTemplate.Values.Any(quantity => quantity != 0))
                throw new InvalidOperationException("Unable to distribute the storage withdrawal plan.");

            return scaled.ToArray();
        }

        private static bool IsValidRecipe(RecipeIngredientSet recipe)
        {
            return recipe.IngredientIds != null &&
                   recipe.Quantities != null &&
                   recipe.IngredientIds.Length > 0 &&
                   recipe.IngredientIds.Length == recipe.Quantities.Length &&
                   recipe.IngredientIds.Distinct().Count() == recipe.IngredientIds.Length;
        }

        private static bool TryGetCraftCount(
            IReadOnlyDictionary<int, long> aggregatedQuantities,
            RecipeIngredientSet recipe,
            out int craftCount)
        {
            craftCount = 0;
            long? inferred = null;

            foreach (var pair in aggregatedQuantities)
            {
                var index = Array.IndexOf(recipe.IngredientIds, pair.Key);
                if (index < 0)
                    return false;

                var perCraft = recipe.Quantities[index];
                if (perCraft <= 0 || pair.Value % perCraft != 0)
                    return false;

                var candidate = pair.Value / perCraft;
                if (candidate <= 0 || candidate > int.MaxValue)
                    return false;

                if (inferred == null)
                    inferred = candidate;
                else if (inferred.Value != candidate)
                    return false;
            }

            if (inferred == null)
                return false;

            craftCount = (int)inferred.Value;
            return true;
        }

        private sealed class CraftCountMatch
        {
            public bool HasMatches { get; private set; }

            public bool IsAmbiguous { get; private set; }

            public int CraftCount { get; private set; }

            public void Add(int craftCount)
            {
                if (!HasMatches)
                {
                    HasMatches = true;
                    CraftCount = craftCount;
                    return;
                }

                if (CraftCount != craftCount)
                    IsAmbiguous = true;
            }
        }
    }

    internal struct RecipeIngredientSet
    {
        public RecipeIngredientSet(int[] ingredientIds, long[] quantities)
        {
            IngredientIds = ingredientIds;
            Quantities = quantities;
        }

        public int[] IngredientIds { get; }

        public long[] Quantities { get; }
    }
}
