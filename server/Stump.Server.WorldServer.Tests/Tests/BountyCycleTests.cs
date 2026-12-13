using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
	public class BountyCycleTests
	{
		[Theory]
		[InlineData(new object[]
		{
			BountyObjectiveType.DefeatMonsters,
			BountyCycleCategory.Hunting
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.DefeatDungeon,
			BountyCycleCategory.Hunting
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.HarvestItems,
			BountyCycleCategory.Gathering
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.CraftItems,
			BountyCycleCategory.Crafting
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.PvpHunt,
			BountyCycleCategory.War
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.PvpKolizeum1v1,
			BountyCycleCategory.War
		})]
		[InlineData(new object[]
		{
			BountyObjectiveType.PvpKolizeum3v3,
			BountyCycleCategory.War
		})]
		public void ResolveCategory_UsesTheCompletedObjectiveEvenOnMixedBoards(BountyObjectiveType objectiveType, BountyCycleCategory expected)
		{
			Assert.Equal(expected, BountyCycleService.ResolveCategory(objectiveType));
		}

		[Theory]
		[InlineData(new object[]
		{
			2,
			null,
			3,
			BountyCycleCheckpoint.Choice
		})]
		[InlineData(new object[]
		{
			3,
			null,
			4,
			BountyCycleCheckpoint.Choice
		})]
		[InlineData(new object[]
		{
			4,
			null,
			5,
			BountyCycleCheckpoint.Choice
		})]
		[InlineData(new object[]
		{
			5,
			null,
			5,
			BountyCycleCheckpoint.Choice
		})]
		[InlineData(new object[]
		{
			4,
			BountyCycleRoute.HuntingGreatHunt,
			5,
			BountyCycleCheckpoint.Special
		})]
		[InlineData(new object[]
		{
			8,
			BountyCycleRoute.HuntingGreatHunt,
			9,
			BountyCycleCheckpoint.Finale
		})]
		public void AdvanceNormal_StopsAtRequiredCheckpoints(int step, BountyCycleRoute? route, int expectedStep, BountyCycleCheckpoint expectedCheckpoint)
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, step, route, BountyCycleCheckpoint.None, 0);
			BountyCycleState bountyCycleState = BountyCycleService.AdvanceNormal(state);
			Assert.Equal(expectedStep, bountyCycleState.Step);
			Assert.Equal(expectedCheckpoint, bountyCycleState.PendingCheckpoint);
		}

		[Fact]
		public void CompleteFinale_AddsOneStarAndResetsOnlyThatCycle()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 9, BountyCycleRoute.HuntingGreatHunt, BountyCycleCheckpoint.Finale, 2);
			BountyCycleState bountyCycleState = BountyCycleService.CompleteMilestone(state, BountyCycleCheckpoint.Finale);
			Assert.Equal(0, bountyCycleState.Step);
			Assert.Null(bountyCycleState.Route);
			Assert.Equal(BountyCycleCheckpoint.None, bountyCycleState.PendingCheckpoint);
			Assert.Equal(3, bountyCycleState.MasteryStars);
		}

		[Theory]
		[InlineData(new object[] { 0, 0 })]
		[InlineData(new object[] { 4, 4 })]
		[InlineData(new object[] { 15, 5 })]
		[InlineData(new object[] { 29, 5 })]
		public void BuildLegacyState_UsesModuloTenAndClampsRouteLessProgress(int completionCount, int expectedStep)
		{
			BountyCycleState bountyCycleState = BountyCycleService.BuildLegacyState(1, 18, BountyCycleCategory.Hunting, completionCount);
			Assert.Equal(expectedStep, bountyCycleState.Step);
			Assert.Null(bountyCycleState.Route);
			Assert.Equal(0, bountyCycleState.MasteryStars);
		}

		[Fact]
		public void BuildOverlayPayload_ExposesHuntingCraftingAndWarCycles()
		{
			BountyCycleState[] states = new BountyCycleState[3]
			{
				new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3, null, BountyCycleCheckpoint.Choice, 0),
				new BountyCycleState(1, 18, BountyCycleCategory.Crafting, 9, BountyCycleRoute.CraftingMasterpiece, BountyCycleCheckpoint.Finale, 2),
				new BountyCycleState(1, 18, BountyCycleCategory.War, 0, null, BountyCycleCheckpoint.None, 0)
			};
			Dictionary<string, object>[] array = BountyCycleService.BuildOverlayPayload(states).Cast<Dictionary<string, object>>().ToArray();
			Assert.Equal(3, array.Length);
			Assert.Equal(new string[3] { "hunting", "crafting", "war" }, array.Select((Dictionary<string, object> item) => (string)item["id"]));
			Assert.Equal(new int[3] { 3, 9, 0 }, array.Select((Dictionary<string, object> item) => (int)item["step"]));
			Assert.Equal(new[] { true, true, false }, array.Select((Dictionary<string, object> item) => (bool)item["ready"]));
			Assert.Equal(new[] { "choice", "finale", "choice" }, array.Select((Dictionary<string, object> item) => (string)item["nextKind"]));
			Assert.Equal("SPÉCIAL", BountyCycleService.BuildOverlayPayload(new[]
			{
				new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 5, BountyCycleRoute.HuntingGreatHunt, BountyCycleCheckpoint.Special, 0)
			}).Cast<Dictionary<string, object>>().First()["reward"]);
			Assert.All(array, delegate(Dictionary<string, object> item)
			{
				Assert.Equal(10, item["target"]);
			});
		}

		[Fact]
		public void BuildOverlayPayload_ExposesDeferredCompletionsAndReturnMessage()
		{
			var state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
				null, BountyCycleCheckpoint.Choice, 0, deferredCompletions: 2);

			var payload = BountyCycleService.BuildOverlayPayload(new[] { state })
				.Cast<Dictionary<string, object>>()
				.First(item => (string)item["id"] == "hunting");

            Assert.Equal(2, payload["deferred"]);
			Assert.Equal("+2", payload["reward"]);
			Assert.Equal(true, payload["ready"]);
			Assert.Equal("choice", payload["nextKind"]);
		}

		[Theory]
		[InlineData(BountyCycleCheckpoint.Choice, false, true)]
		[InlineData(BountyCycleCheckpoint.ChoiceDeferred, false, true)]
		[InlineData(BountyCycleCheckpoint.None, false, false)]
		[InlineData(BountyCycleCheckpoint.Special, true, false)]
		public void NewNormalContract_IsBlockedWhileRouteChoiceIsPending(
			BountyCycleCheckpoint checkpoint, bool isCycleMilestone, bool expected)
		{
			var state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
				null, checkpoint, 0);

			Assert.Equal(expected,
				BountyCycleService.IsNewContractBlockedByRouteChoice(state, isCycleMilestone));
		}

		[Fact]
		public void RouteChoiceInAnotherCategory_BlocksANewNormalContractInTheSameArea()
		{
			var states = new[]
			{
				new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
					null, BountyCycleCheckpoint.Choice, 0),
				new BountyCycleState(1, 18, BountyCycleCategory.Gathering, 0,
					null, BountyCycleCheckpoint.None, 0)
			};

			Assert.True(BountyCycleService.IsNewContractBlockedByRouteChoice(states,
				isCycleMilestone: false));
		}

		[Fact]
		public void HuntingLegacyRouteChoice_DoesNotBlockACraftingContract()
		{
			var craftSlot = new BountySlotRecord { CycleCheckpoint = 0 };
			var states = new[]
			{
				new BountyCycleState(985, 18, BountyCycleCategory.Hunting, 5,
					null, BountyCycleCheckpoint.Choice, 0),
				new BountyCycleState(985, 18, BountyCycleCategory.Crafting, 0,
					null, BountyCycleCheckpoint.None, 0)
			};

			Assert.False(BountySlotManager.IsAcceptanceBlockedByAreaCycleStates(craftSlot, states));
		}

		[Fact]
		public void CraftingRouteChoice_StillBlocksAGatheringContract()
		{
			var gatheringSlot = new BountySlotRecord { CycleCheckpoint = 0 };
			var states = new[]
			{
				new BountyCycleState(985, 18, BountyCycleCategory.Crafting, 3,
					null, BountyCycleCheckpoint.Choice, 0),
				new BountyCycleState(985, 18, BountyCycleCategory.Gathering, 0,
					null, BountyCycleCheckpoint.None, 0)
			};

			Assert.True(BountySlotManager.IsAcceptanceBlockedByAreaCycleStates(gatheringSlot, states));
		}

		[Fact]
		public void RouteSelectedBoard_WithCompletedAndActiveSlots_RefillsTheCompletedSlots()
		{
			var state = new BountyCycleState(985, 18, BountyCycleCategory.Hunting, 3,
				BountyCycleRoute.HuntingDungeonAssault, BountyCycleCheckpoint.None, 0);

			Assert.True(BountySlotManager.ShouldRefillCompletedSlotsAfterRouteChoice(
				state, availableCount: 0, activeCount: 1, completedCount: 3));
		}

		[Theory]
		[InlineData(new object[]
		{
			BountyCycleCategory.Hunting,
			BountyCycleRoute.HuntingGreatHunt,
			true
		})]
		[InlineData(new object[]
		{
			BountyCycleCategory.Hunting,
			BountyCycleRoute.HuntingDungeonAssault,
			true
		})]
		[InlineData(new object[]
		{
			BountyCycleCategory.Hunting,
			BountyCycleRoute.GatheringVariedTour,
			false
		})]
		[InlineData(new object[]
		{
			BountyCycleCategory.War,
			BountyCycleRoute.WarTracker,
			true
		})]
		public void IsRouteAllowed_RejectsRoutesFromAnotherCategory(BountyCycleCategory category, BountyCycleRoute route, bool expected)
		{
			Assert.Equal(expected, BountyCycleService.IsRouteAllowed(category, route));
		}

		[Fact]
		public void TrySelectRoute_IsIdempotentAndLocksAConflictingChoice()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3, null, BountyCycleCheckpoint.Choice, 0);
			Assert.True(BountyCycleService.TrySelectRoute(state, BountyCycleRoute.HuntingGreatHunt, out var selected));
			Assert.Equal(BountyCycleRoute.HuntingGreatHunt, selected.Route);
			Assert.Equal(BountyCycleCheckpoint.None, selected.PendingCheckpoint);
			Assert.True(BountyCycleService.TrySelectRoute(selected, BountyCycleRoute.HuntingGreatHunt, out var selected2));
			Assert.Equal(selected.Route, selected2.Route);
			Assert.False(BountyCycleService.TrySelectRoute(selected, BountyCycleRoute.HuntingDungeonAssault, out var selected3));
			Assert.Equal(selected.Route, selected3.Route);
		}

		[Fact]
		public void TrySelectRoute_AtStepFiveImmediatelyQueuesTheSpecialContract()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 5, null, BountyCycleCheckpoint.Choice, 0);
			Assert.True(BountyCycleService.TrySelectRoute(state, BountyCycleRoute.HuntingDungeonAssault, out var selected));
			Assert.Equal(BountyCycleCheckpoint.Special, selected.PendingCheckpoint);
		}

		[Fact]
		public void DeferredChoice_BanksProgressUntilRouteIsSelected()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3, null, BountyCycleCheckpoint.ChoiceDeferred, 0);
			BountyCycleState stepFour = BountyCycleService.AdvanceNormal(state);
			BountyCycleState stepFive = BountyCycleService.AdvanceNormal(stepFour);

			Assert.Equal(3, stepFive.Step);
			Assert.Equal(BountyCycleCheckpoint.ChoiceDeferred, stepFive.PendingCheckpoint);
			Assert.Equal(2, stepFive.DeferredCompletions);
			Assert.True(BountyCycleService.TrySelectRoute(stepFive, BountyCycleRoute.HuntingGreatHunt, out var selected));
			Assert.Equal(5, selected.Step);
			Assert.Equal(BountyCycleCheckpoint.Special, selected.PendingCheckpoint);
			Assert.Equal(0, selected.DeferredCompletions);
		}

		[Fact]
		public void ActiveNormalContracts_AfterThirdCompletion_AreDeferredWithoutLosingProgress()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 2,
				null, BountyCycleCheckpoint.None, 0);

			state = BountyCycleService.AdvanceNormal(state);
			state = BountyCycleService.AdvanceNormal(state);
			state = BountyCycleService.AdvanceNormal(state);
			state = BountyCycleService.AdvanceNormal(state);

			Assert.Equal(3, state.Step);
			Assert.Equal(BountyCycleCheckpoint.Choice, state.PendingCheckpoint);
			Assert.Equal(3, state.DeferredCompletions);
		}

		[Fact]
		public void SelectingRoute_ReplaysDeferredCompletionsUntilTheSpecialContract()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
				null, BountyCycleCheckpoint.Choice, 0, deferredCompletions: 3);

			Assert.True(BountyCycleService.TrySelectRoute(state,
				BountyCycleRoute.HuntingGreatHunt, out var selected));

			Assert.Equal(5, selected.Step);
			Assert.Equal(BountyCycleCheckpoint.Special, selected.PendingCheckpoint);
			Assert.Equal(1, selected.DeferredCompletions);
		}

		[Fact]
		public void CompletingSpecial_ReplaysTheRemainingDeferredCompletions()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 5,
				BountyCycleRoute.HuntingGreatHunt, BountyCycleCheckpoint.Special, 0,
				deferredCompletions: 1);

			BountyCycleState completed = BountyCycleService.CompleteMilestone(
				state, BountyCycleCheckpoint.Special);

			Assert.Equal(7, completed.Step);
			Assert.Equal(BountyCycleCheckpoint.None, completed.PendingCheckpoint);
			Assert.Equal(0, completed.DeferredCompletions);
		}

		[Fact]
		public void CompletingFinale_ReplaysDeferredCompletionsIntoTheNextCycle()
		{
			BountyCycleState state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 9,
				BountyCycleRoute.HuntingGreatHunt, BountyCycleCheckpoint.Finale, 2,
				deferredCompletions: 3);

			BountyCycleState completed = BountyCycleService.CompleteMilestone(
				state, BountyCycleCheckpoint.Finale);

			Assert.Equal(3, completed.Step);
			Assert.Null(completed.Route);
			Assert.Equal(BountyCycleCheckpoint.Choice, completed.PendingCheckpoint);
			Assert.Equal(0, completed.DeferredCompletions);
			Assert.Equal(3, completed.MasteryStars);
		}

		[Fact]
		public void GatheringTargetSelection_AllowsFourResourcesForTheFinale()
		{
			var targets = new[]
			{
				new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2),
				new BountyZoneItemsResolver.HarvestableItemTarget(1002, 2),
				new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24),
				new BountyZoneItemsResolver.HarvestableItemTarget(3001, 26)
			};

			var selected = BountySlotManager.SelectGatheringTargetIds(targets, 4, rng: new System.Random(7));

			Assert.Equal(4, selected.Count);
			Assert.Equal(4, selected.Distinct().Count());
		}

		[Theory]
		[InlineData(6, 1.0, 6)]
		[InlineData(6, 2.0, 3)]
		[InlineData(12, 3.0, 4)]
		public void BatchCraftQuantity_IsReducedByRecipeComplexity(int baseQuantity, double complexity, int expected)
		{
			Assert.Equal(expected, BountySlotManager.AdjustBatchCraftQuantity(baseQuantity, complexity));
		}

		[Theory]
		[InlineData("1v1", BountyObjectiveType.PvpKolizeum1v1)]
		[InlineData("3v3", BountyObjectiveType.PvpKolizeum3v3)]
		public void GladiatorMode_IsChosenByThePlayer(string mode, BountyObjectiveType expected)
		{
			Assert.True(BountyCycleService.TryResolveGladiatorObjective(mode, out var objective));
			Assert.Equal(expected, objective);
		}

		[Fact]
		public void DungeonRoute_UsesPredatorLabelWhenNoDungeonExists()
		{
			Assert.Equal("Prédateur dominant", BountyCycleService.GetRouteDisplayName(BountyCycleRoute.HuntingDungeonAssault, false));
			Assert.Equal("Assaut du donjon", BountyCycleService.GetRouteDisplayName(BountyCycleRoute.HuntingDungeonAssault, true));
		}

		[Theory]
		[InlineData(BountyCycleRoute.HuntingGreatHunt, true, "3 familles × 2", "4 familles × 4")]
		[InlineData(BountyCycleRoute.HuntingDungeonAssault, true, "3 familles × 2", "Terminer 1 donjon")]
		[InlineData(BountyCycleRoute.HuntingDungeonAssault, false, "Prédateur local × 2", "Prédateur local × 4")]
		public void RouteMilestoneSummary_ExplainsTheActualHuntingObjectives(BountyCycleRoute route,
			bool dungeonAvailable, string expectedSpecial, string expectedFinale)
		{
			Assert.Equal(expectedSpecial,
				BountyCycleService.GetRouteMilestoneSummary(route, BountyCycleCheckpoint.Special, dungeonAvailable));
			Assert.Equal(expectedFinale,
				BountyCycleService.GetRouteMilestoneSummary(route, BountyCycleCheckpoint.Finale, dungeonAvailable));
		}

		[Theory]
		[InlineData(BountyCycleRoute.HuntingGreatHunt)]
		[InlineData(BountyCycleRoute.HuntingDungeonAssault)]
		[InlineData(BountyCycleRoute.GatheringVariedTour)]
		[InlineData(BountyCycleRoute.GatheringFocusedVein)]
		[InlineData(BountyCycleRoute.CraftingBatchOrder)]
		[InlineData(BountyCycleRoute.CraftingMasterpiece)]
		[InlineData(BountyCycleRoute.WarTracker)]
		[InlineData(BountyCycleRoute.WarGladiator)]
		public void EveryRoute_HasConcreteSpecialAndFinaleSummaries(BountyCycleRoute route)
		{
			string special = BountyCycleService.GetRouteMilestoneSummary(route, BountyCycleCheckpoint.Special, true);
			string finale = BountyCycleService.GetRouteMilestoneSummary(route, BountyCycleCheckpoint.Finale, true);

			Assert.False(string.IsNullOrWhiteSpace(special));
			Assert.False(string.IsNullOrWhiteSpace(finale));
			Assert.NotEqual("Épreuve spéciale", special);
			Assert.NotEqual("Finale de la voie", finale);
		}

		[Theory]
		[InlineData(new object[]
		{
			BountyCycleRoute.HuntingGreatHunt,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.DefeatMonsters,
			3,
			2
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.HuntingGreatHunt,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.DefeatMonsters,
			4,
			4
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.HuntingDungeonAssault,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.DefeatMonsters,
			3,
			2
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.HuntingDungeonAssault,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.DefeatDungeon,
			1,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.GatheringVariedTour,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.HarvestItems,
			3,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.GatheringVariedTour,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.HarvestItems,
			4,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.GatheringFocusedVein,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.HarvestItems,
			1,
			2
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.GatheringFocusedVein,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.HarvestItems,
			1,
			4
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.CraftingBatchOrder,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.CraftItems,
			1,
			6
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.CraftingBatchOrder,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.CraftItems,
			1,
			12
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.CraftingMasterpiece,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.CraftItems,
			2,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.CraftingMasterpiece,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.CraftItems,
			3,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.WarTracker,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.PvpHunt,
			1,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.WarTracker,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.PvpHunt,
			2,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.WarGladiator,
			BountyCycleCheckpoint.Special,
			BountyObjectiveType.PvpKolizeum1v1,
			1,
			1
		})]
		[InlineData(new object[]
		{
			BountyCycleRoute.WarGladiator,
			BountyCycleCheckpoint.Finale,
			BountyObjectiveType.PvpKolizeum1v1,
			1,
			2
		})]
		public void BuildContractPlan_DescribesEverySpecialAndFinale(BountyCycleRoute route, BountyCycleCheckpoint checkpoint, BountyObjectiveType expectedType, int expectedTargets, int expectedQuantity)
		{
			BountyCycleContractPlan bountyCycleContractPlan = BountyCycleService.BuildContractPlan(route, checkpoint);
			Assert.Equal(expectedType, bountyCycleContractPlan.ObjectiveType);
			Assert.Equal(expectedTargets, bountyCycleContractPlan.TargetCount);
			Assert.Equal(expectedQuantity, bountyCycleContractPlan.QuantityPerTarget);
		}

		[Theory]
		[InlineData(new object[]
		{
			BountyCycleCheckpoint.Special,
			0,
			BountyRarity.Rare
		})]
		[InlineData(new object[]
		{
			BountyCycleCheckpoint.Finale,
			0,
			BountyRarity.Epic
		})]
		[InlineData(new object[]
		{
			BountyCycleCheckpoint.Finale,
			10,
			BountyRarity.Legendary
		})]
		public void GetMilestoneMinimumRarity_UsesCheckpointAndZoneRank(BountyCycleCheckpoint checkpoint, int rank, BountyRarity expected)
		{
			Assert.Equal(expected, BountyCycleService.GetMilestoneMinimumRarity(checkpoint, rank));
		}

		[Fact]
		public void ManualRefresh_DoesNotReplaceACycleMilestone()
		{
			BountySlotRecord bountySlotRecord = new BountySlotRecord
			{
				Status = BountySlotStatus.Available,
				CycleRoute = BountyCycleRoute.HuntingGreatHunt.ToString(),
				CycleCheckpoint = 2
			};
			Assert.True(bountySlotRecord.IsCycleMilestone);
			Assert.False(BountySlotManager.IsManualRefreshCandidate(bountySlotRecord));
		}

		[Theory]
		[InlineData(BountySlotStatus.Available, true)]
		[InlineData(BountySlotStatus.Active, false)]
		public void InvalidSlotRepairCandidate_ExcludesActiveContracts(BountySlotStatus status, bool expected)
		{
			var slot = new BountySlotRecord { Status = status };

			Assert.Equal(expected, BountySlotManager.IsInvalidSlotRepairCandidate(slot));
		}

		[Theory]
		[InlineData(BountyCycleCategory.Hunting, BountyCycleRoute.HuntingGreatHunt)]
		[InlineData(BountyCycleCategory.Hunting, BountyCycleRoute.HuntingDungeonAssault)]
		[InlineData(BountyCycleCategory.Gathering, BountyCycleRoute.GatheringVariedTour)]
		[InlineData(BountyCycleCategory.Gathering, BountyCycleRoute.GatheringFocusedVein)]
		[InlineData(BountyCycleCategory.Crafting, BountyCycleRoute.CraftingBatchOrder)]
		[InlineData(BountyCycleCategory.Crafting, BountyCycleRoute.CraftingMasterpiece)]
		[InlineData(BountyCycleCategory.War, BountyCycleRoute.WarTracker)]
		[InlineData(BountyCycleCategory.War, BountyCycleRoute.WarGladiator)]
		public void EveryRoute_CompletesTheChoiceSpecialAndFinaleFlow(BountyCycleCategory category, BountyCycleRoute route)
		{
			BountyCycleState state = new BountyCycleState(1, 18, category, 2, null, BountyCycleCheckpoint.None, 0);

			state = BountyCycleService.AdvanceNormal(state);
			Assert.Equal(BountyCycleCheckpoint.Choice, state.PendingCheckpoint);
			Assert.True(BountyCycleService.TrySelectRoute(state, route, out state));
			while (state.Step < 5)
				state = BountyCycleService.AdvanceNormal(state);
			Assert.Equal(BountyCycleCheckpoint.Special, state.PendingCheckpoint);
			Assert.Equal(BountyRarity.Rare, BountyCycleService.GetMilestoneMinimumRarity(state.PendingCheckpoint, 0));

			state = BountyCycleService.CompleteMilestone(state, BountyCycleCheckpoint.Special);
			while (state.Step < 9)
				state = BountyCycleService.AdvanceNormal(state);
			Assert.Equal(BountyCycleCheckpoint.Finale, state.PendingCheckpoint);
			Assert.Equal(BountyRarity.Epic, BountyCycleService.GetMilestoneMinimumRarity(state.PendingCheckpoint, 0));

			state = BountyCycleService.CompleteMilestone(state, BountyCycleCheckpoint.Finale);
			Assert.Equal(0, state.Step);
			Assert.Null(state.Route);
			Assert.Equal(BountyCycleCheckpoint.None, state.PendingCheckpoint);
			Assert.Equal(1, state.MasteryStars);
		}

		[Theory]
		[InlineData(new object[] { BountyCycleCheckpoint.Special })]
		[InlineData(new object[] { BountyCycleCheckpoint.Finale })]
		public void NormalCompletion_CannotBypassAPendingMilestone(BountyCycleCheckpoint checkpoint)
		{
			BountyCycleState bountyCycleState = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, (checkpoint == BountyCycleCheckpoint.Special) ? 5 : 9, BountyCycleRoute.HuntingGreatHunt, checkpoint, 0);
			BountyCycleState bountyCycleState2 = BountyCycleService.AdvanceNormal(bountyCycleState);
			Assert.Equal(bountyCycleState.Step, bountyCycleState2.Step);
			Assert.Equal(checkpoint, bountyCycleState2.PendingCheckpoint);
		}
	}
}
