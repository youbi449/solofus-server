using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Jobs;

namespace Stump.Server.WorldServer.Game.Exchanges
{
    public enum StorageWithdrawalStatus
    {
        Applied,
        NoCapacity,
        InvalidRequest,
        AmbiguousRecipe,
        StorageChanged
    }

    public struct StorageQuantityRequest
    {
        public StorageQuantityRequest(uint itemGuid, int quantity)
        {
            ItemGuid = itemGuid;
            Quantity = quantity;
        }

        public uint ItemGuid { get; }

        public int Quantity { get; }
    }

    public sealed class StorageWithdrawalResult
    {
        private static readonly IReadOnlyList<StorageQuantityRequest> EmptyItems =
            Array.Empty<StorageQuantityRequest>();

        internal StorageWithdrawalResult(
            StorageWithdrawalStatus status,
            IReadOnlyList<StorageQuantityRequest> movedItems = null,
            IReadOnlyList<StorageQuantityRequest> requestedItems = null)
        {
            Status = status;
            MovedItems = movedItems ?? EmptyItems;
            RequestedItems = requestedItems ?? EmptyItems;
        }

        public StorageWithdrawalStatus Status { get; }

        public IReadOnlyList<StorageQuantityRequest> MovedItems { get; }

        /// <summary>
        /// Demande initiale du client, telle quelle (utile pour expliquer
        /// une reduction aux pods ou un refus).
        /// </summary>
        public IReadOnlyList<StorageQuantityRequest> RequestedItems { get; }
    }

    internal sealed class StorageWithdrawalStack
    {
        public StorageWithdrawalStack(uint itemGuid, int templateId, long quantity, long unitWeight)
        {
            ItemGuid = itemGuid;
            TemplateId = templateId;
            Quantity = quantity;
            UnitWeight = unitWeight;
        }

        public uint ItemGuid { get; }

        public int TemplateId { get; }

        public long Quantity { get; }

        public long UnitWeight { get; }
    }

    internal static class StorageQuantityWithdrawal
    {
        internal const int MaxRequestCount = 400;

        internal static StorageWithdrawalResult Execute(
            IReadOnlyList<StorageQuantityRequest> requests,
            Func<uint, StorageWithdrawalStack> getStack,
            Func<long> getAvailableWeight,
            Func<IReadOnlyList<StorageQuantityRequest>, bool> applyPlan)
        {
            return Execute(requests, getStack, getAvailableWeight, GetLoadedRecipes(), applyPlan);
        }

        internal static StorageWithdrawalResult Execute(
            IReadOnlyList<StorageQuantityRequest> requests,
            Func<uint, StorageWithdrawalStack> getStack,
            Func<long> getAvailableWeight,
            IEnumerable<RecipeIngredientSet> recipes,
            Func<IReadOnlyList<StorageQuantityRequest>, bool> applyPlan)
        {
            if (requests == null || getStack == null || getAvailableWeight == null || applyPlan == null ||
                requests.Count < 1 || requests.Count > MaxRequestCount)
            {
                return Failed(StorageWithdrawalStatus.InvalidRequest);
            }

            var itemGuids = new HashSet<uint>();
            var lines = new List<StorageWithdrawalLine>(requests.Count);
            var aggregated = new Dictionary<int, AggregatedStorageIngredient>();
            long totalWeight = 0;

            try
            {
                foreach (var request in requests)
                {
                    if (request.ItemGuid == 0 || request.Quantity <= 0 || !itemGuids.Add(request.ItemGuid))
                        return Failed(StorageWithdrawalStatus.InvalidRequest);

                    var stack = getStack(request.ItemGuid);
                    if (!IsValidStack(stack, request))
                        return Failed(StorageWithdrawalStatus.InvalidRequest);

                    lines.Add(new StorageWithdrawalLine(request, stack));

                    if (!aggregated.TryGetValue(stack.TemplateId, out var ingredient))
                    {
                        ingredient = new AggregatedStorageIngredient(stack.UnitWeight);
                        aggregated.Add(stack.TemplateId, ingredient);
                    }
                    else if (ingredient.UnitWeight != stack.UnitWeight)
                    {
                        return Failed(StorageWithdrawalStatus.InvalidRequest);
                    }

                    ingredient.Quantity = checked(ingredient.Quantity + request.Quantity);
                    totalWeight = checked(totalWeight + checked(stack.UnitWeight * request.Quantity));
                }
            }
            catch (OverflowException)
            {
                return Failed(StorageWithdrawalStatus.InvalidRequest, requests);
            }

            var availableWeight = getAvailableWeight();
            IReadOnlyList<StorageQuantityRequest> plan;

            if (totalWeight == 0 || totalWeight <= availableWeight)
            {
                plan = requests.ToArray();
            }
            else
            {
                if (availableWeight <= 0)
                    return Failed(StorageWithdrawalStatus.NoCapacity);

                var quantitiesByTemplate = aggregated.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.Quantity);

                if (!StorageQuantityTransferScaler.TryInferRequestedCraftCount(
                        quantitiesByTemplate,
                        recipes,
                        out var requestedCraftCount))
                {
                    return Failed(StorageWithdrawalStatus.AmbiguousRecipe);
                }

                var weightPerCraft = totalWeight / requestedCraftCount;
                if (weightPerCraft <= 0)
                    return Failed(StorageWithdrawalStatus.InvalidRequest);

                var craftCount = (int)Math.Min(requestedCraftCount, availableWeight / weightPerCraft);
                if (craftCount <= 0)
                    return Failed(StorageWithdrawalStatus.NoCapacity);

                plan = StorageQuantityTransferScaler.ScaleToCraftCount(
                    lines,
                    quantitiesByTemplate,
                    requestedCraftCount,
                    craftCount);
            }

            if (!IsUnchanged(lines, availableWeight, getStack, getAvailableWeight))
                return Failed(StorageWithdrawalStatus.StorageChanged, requests);

            return applyPlan(plan)
                ? new StorageWithdrawalResult(StorageWithdrawalStatus.Applied, plan, requests)
                : Failed(StorageWithdrawalStatus.StorageChanged, requests);
        }

        private static bool IsValidStack(StorageWithdrawalStack stack, StorageQuantityRequest request)
        {
            return stack != null &&
                   stack.ItemGuid == request.ItemGuid &&
                   stack.TemplateId > 0 &&
                   stack.Quantity >= request.Quantity &&
                   stack.UnitWeight >= 0;
        }

        private static bool IsUnchanged(
            IEnumerable<StorageWithdrawalLine> lines,
            long availableWeight,
            Func<uint, StorageWithdrawalStack> getStack,
            Func<long> getAvailableWeight)
        {
            if (getAvailableWeight() != availableWeight)
                return false;

            foreach (var line in lines)
            {
                var current = getStack(line.Request.ItemGuid);
                if (current == null ||
                    current.ItemGuid != line.Stack.ItemGuid ||
                    current.TemplateId != line.Stack.TemplateId ||
                    current.Quantity != line.Stack.Quantity ||
                    current.UnitWeight != line.Stack.UnitWeight)
                {
                    return false;
                }
            }

            return true;
        }

        private static IEnumerable<RecipeIngredientSet> GetLoadedRecipes()
        {
            var recipes = JobManager.Instance?.Recipes;
            if (recipes == null)
                return Array.Empty<RecipeIngredientSet>();

            return recipes.Values.Select(recipe => new RecipeIngredientSet(
                    recipe.IngredientIds,
                    recipe.Quantities?.Select(quantity => (long)quantity).ToArray() ?? Array.Empty<long>()))
                .ToArray();
        }

        private static StorageWithdrawalResult Failed(StorageWithdrawalStatus status,
            IReadOnlyList<StorageQuantityRequest> requestedItems = null)
        {
            return new StorageWithdrawalResult(status, null, requestedItems);
        }
    }

    internal sealed class StorageWithdrawalLine
    {
        public StorageWithdrawalLine(StorageQuantityRequest request, StorageWithdrawalStack stack)
        {
            Request = request;
            Stack = stack;
        }

        public StorageQuantityRequest Request { get; }

        public StorageWithdrawalStack Stack { get; }
    }

    internal sealed class AggregatedStorageIngredient
    {
        public AggregatedStorageIngredient(long unitWeight)
        {
            UnitWeight = unitWeight;
        }

        public long Quantity { get; set; }

        public long UnitWeight { get; }
    }
}
