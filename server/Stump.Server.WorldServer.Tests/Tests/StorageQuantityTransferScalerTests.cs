using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Exchanges;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class StorageQuantityTransferScalerTests
    {
        [Fact]
        public void FullRequest_IsAppliedWithoutRecipeLookupWhenItFits()
        {
            var scenario = new WithdrawalScenario(availableWeight: 1000)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 10)
                .AddStack(22, templateId: 2, quantity: 5, unitWeight: 10);

            var result = scenario.Execute(
                Request((11, 10), (22, 5)),
                Array.Empty<RecipeIngredientSet>());

            Assert.Equal(StorageWithdrawalStatus.Applied, result.Status);
            Assert.Equal(new[] { 10, 5 }, result.MovedItems.Select(item => item.Quantity));
            Assert.Equal(0, scenario.QuantityOf(11));
            Assert.Equal(0, scenario.QuantityOf(22));
        }

        [Fact]
        public void LimitedPods_KeepWholeCraftsAcrossStacksOfTheSameTemplate()
        {
            var scenario = new WithdrawalScenario(availableWeight: 150)
                .AddStack(11, templateId: 1, quantity: 7, unitWeight: 10)
                .AddStack(12, templateId: 1, quantity: 23, unitWeight: 10)
                .AddStack(22, templateId: 2, quantity: 15, unitWeight: 10);
            var recipes = new[]
            {
                new RecipeIngredientSet(new[] { 1, 2 }, new long[] { 10, 5 })
            };

            var result = scenario.Execute(Request((11, 7), (12, 23), (22, 15)), recipes);

            Assert.Equal(StorageWithdrawalStatus.Applied, result.Status);
            Assert.Equal(new uint[] { 11, 12, 22 }, result.MovedItems.Select(item => item.ItemGuid));
            Assert.Equal(new[] { 7, 3, 5 }, result.MovedItems.Select(item => item.Quantity));
            Assert.Equal(0, scenario.QuantityOf(11));
            Assert.Equal(20, scenario.QuantityOf(12));
            Assert.Equal(10, scenario.QuantityOf(22));
        }

        [Fact]
        public void NoCapacity_DoesNotMoveZeroWeightIngredientAlone()
        {
            var scenario = new WithdrawalScenario(availableWeight: 0)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 10)
                .AddStack(22, templateId: 2, quantity: 5, unitWeight: 0);

            var result = scenario.Execute(
                Request((11, 10), (22, 5)),
                new[] { new RecipeIngredientSet(new[] { 1, 2 }, new long[] { 10, 5 }) });

            Assert.Equal(StorageWithdrawalStatus.NoCapacity, result.Status);
            Assert.Empty(result.MovedItems);
            Assert.Equal(10, scenario.QuantityOf(11));
            Assert.Equal(5, scenario.QuantityOf(22));
        }

        [Fact]
        public void ZeroWeightRequest_IsAppliedWhileInventoryIsOverweight()
        {
            var scenario = new WithdrawalScenario(availableWeight: -100)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 0);

            var result = scenario.Execute(
                Request((11, 10)),
                Array.Empty<RecipeIngredientSet>());

            Assert.Equal(StorageWithdrawalStatus.Applied, result.Status);
            Assert.Equal(0, scenario.QuantityOf(11));
        }

        [Fact]
        public void MissingRecipe_DoesNotInventAGcdBatch()
        {
            var scenario = new WithdrawalScenario(availableWeight: 100)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 10)
                .AddStack(22, templateId: 2, quantity: 5, unitWeight: 10);

            var result = scenario.Execute(
                Request((11, 10), (22, 5)),
                Array.Empty<RecipeIngredientSet>());

            Assert.Equal(StorageWithdrawalStatus.AmbiguousRecipe, result.Status);
            Assert.Empty(result.MovedItems);
        }

        [Fact]
        public void ConflictingExactRecipes_AreRejected()
        {
            var scenario = new WithdrawalScenario(availableWeight: 50)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 10)
                .AddStack(22, templateId: 2, quantity: 5, unitWeight: 10);
            var recipes = new[]
            {
                new RecipeIngredientSet(new[] { 1, 2 }, new long[] { 10, 5 }),
                new RecipeIngredientSet(new[] { 1, 2 }, new long[] { 2, 1 })
            };

            var result = scenario.Execute(Request((11, 10), (22, 5)), recipes);

            Assert.Equal(StorageWithdrawalStatus.AmbiguousRecipe, result.Status);
            Assert.Empty(result.MovedItems);
        }

        [Fact]
        public void SubsetRecipe_CanScaleIngredientsAlreadyPresentInInventory()
        {
            var scenario = new WithdrawalScenario(availableWeight: 100)
                .AddStack(11, templateId: 1, quantity: 30, unitWeight: 10);
            var recipes = new[]
            {
                new RecipeIngredientSet(new[] { 1, 2 }, new long[] { 10, 5 })
            };

            var result = scenario.Execute(Request((11, 30)), recipes);

            Assert.Equal(StorageWithdrawalStatus.Applied, result.Status);
            Assert.Single(result.MovedItems);
            Assert.Equal(10, result.MovedItems[0].Quantity);
            Assert.Equal(20, scenario.QuantityOf(11));
        }

        [Fact]
        public void StorageChangeBeforeApply_RejectsTheWholePlan()
        {
            var lookupCount = 0;
            var requests = Request((11, 10));

            var result = StorageQuantityWithdrawal.Execute(
                requests,
                itemGuid => new StorageWithdrawalStack(
                    itemGuid,
                    templateId: 1,
                    quantity: ++lookupCount == 1 ? 10 : 9,
                    unitWeight: 1),
                () => 100,
                Array.Empty<RecipeIngredientSet>(),
                plan => true);

            Assert.Equal(StorageWithdrawalStatus.StorageChanged, result.Status);
            Assert.Empty(result.MovedItems);
        }

        [Fact]
        public void InvalidRequests_AreRejectedBeforeMutation()
        {
            var scenario = new WithdrawalScenario(availableWeight: long.MaxValue)
                .AddStack(11, templateId: 1, quantity: 10, unitWeight: 1);

            var duplicate = scenario.Execute(
                Request((11, 5), (11, 5)),
                Array.Empty<RecipeIngredientSet>());
            var overStack = scenario.Execute(
                Request((11, 11)),
                Array.Empty<RecipeIngredientSet>());
            var tooMany = scenario.Execute(
                Enumerable.Range(1, StorageQuantityWithdrawal.MaxRequestCount + 1)
                    .Select(index => new StorageQuantityRequest((uint)index, 1))
                    .ToArray(),
                Array.Empty<RecipeIngredientSet>());

            Assert.Equal(StorageWithdrawalStatus.InvalidRequest, duplicate.Status);
            Assert.Equal(StorageWithdrawalStatus.InvalidRequest, overStack.Status);
            Assert.Equal(StorageWithdrawalStatus.InvalidRequest, tooMany.Status);
            Assert.Equal(10, scenario.QuantityOf(11));
        }

        [Fact]
        public void WeightOverflow_IsRejectedBeforeMutation()
        {
            var scenario = new WithdrawalScenario(availableWeight: long.MaxValue)
                .AddStack(11, templateId: 1, quantity: 2, unitWeight: long.MaxValue);

            var result = scenario.Execute(
                Request((11, 2)),
                Array.Empty<RecipeIngredientSet>());

            Assert.Equal(StorageWithdrawalStatus.InvalidRequest, result.Status);
            Assert.Empty(result.MovedItems);
            Assert.Equal(2, scenario.QuantityOf(11));
        }

        [Fact]
        public void PodsLimitedExplicitQuantity_IsScaledToWholeCrafts()
        {
            // Repro prod 01/09 : transfert de recette = 100 unites (poids 10),
            // pods libres pour 35. Comportement retenu : la demande est reduite
            // en crafts entiers (3 x 10 = 30), le reste reste au stockage ;
            // le handler doit le signaler au client (voir BankTransferProtocolTests).
            var scenario = new WithdrawalScenario(availableWeight: 350)
                .AddStack(11, templateId: 1, quantity: 100, unitWeight: 10);
            var recipes = new[]
            {
                new RecipeIngredientSet(new[] { 1 }, new long[] { 10 })
            };

            var result = scenario.Execute(Request((11, 100)), recipes);

            Assert.Equal(StorageWithdrawalStatus.Applied, result.Status);
            Assert.Equal(new[] { 30 }, result.MovedItems.Select(item => item.Quantity));
            Assert.Equal(70, scenario.QuantityOf(11));
        }

        [Fact]
        public void PodsTooSmallForOneCraft_MovesNothing()
        {
            var scenario = new WithdrawalScenario(availableWeight: 5)
                .AddStack(11, templateId: 1, quantity: 100, unitWeight: 10);
            var recipes = new[]
            {
                new RecipeIngredientSet(new[] { 1 }, new long[] { 10 })
            };

            var result = scenario.Execute(Request((11, 100)), recipes);

            Assert.Equal(StorageWithdrawalStatus.NoCapacity, result.Status);
            Assert.Empty(result.MovedItems);
            Assert.Equal(100, scenario.QuantityOf(11));
        }

        private static StorageQuantityRequest[] Request(params (uint Guid, int Quantity)[] lines)
        {
            return lines.Select(line => new StorageQuantityRequest(line.Guid, line.Quantity)).ToArray();
        }

        private sealed class WithdrawalScenario
        {
            private readonly Dictionary<uint, MutableStack> m_stacks = new Dictionary<uint, MutableStack>();
            private readonly long m_availableWeight;

            public WithdrawalScenario(long availableWeight)
            {
                m_availableWeight = availableWeight;
            }

            public WithdrawalScenario AddStack(
                uint itemGuid,
                int templateId,
                long quantity,
                long unitWeight)
            {
                m_stacks.Add(itemGuid, new MutableStack(templateId, quantity, unitWeight));
                return this;
            }

            public long QuantityOf(uint itemGuid)
            {
                return m_stacks[itemGuid].Quantity;
            }

            public StorageWithdrawalResult Execute(
                IReadOnlyList<StorageQuantityRequest> requests,
                IEnumerable<RecipeIngredientSet> recipes)
            {
                return StorageQuantityWithdrawal.Execute(
                    requests,
                    GetStack,
                    () => m_availableWeight,
                    recipes,
                    Apply);
            }

            private StorageWithdrawalStack GetStack(uint itemGuid)
            {
                if (!m_stacks.TryGetValue(itemGuid, out var stack))
                    return null;

                return new StorageWithdrawalStack(
                    itemGuid,
                    stack.TemplateId,
                    stack.Quantity,
                    stack.UnitWeight);
            }

            private bool Apply(IReadOnlyList<StorageQuantityRequest> plan)
            {
                foreach (var request in plan)
                    m_stacks[request.ItemGuid].Quantity -= request.Quantity;

                return true;
            }
        }

        private sealed class MutableStack
        {
            public MutableStack(int templateId, long quantity, long unitWeight)
            {
                TemplateId = templateId;
                Quantity = quantity;
                UnitWeight = unitWeight;
            }

            public int TemplateId { get; }

            public long Quantity { get; set; }

            public long UnitWeight { get; }
        }
    }
}
