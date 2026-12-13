using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Core.Reflection;
using Stump.Core.Threading;
using Stump.Server.BaseServer;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;

namespace Stump.Server.WorldServer.Game.Bounties
{
	public static class BountyCycleService
	{
		private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

		private static readonly BountyCycleCategory[] OrderedCategories = new BountyCycleCategory[3]
		{
			BountyCycleCategory.Hunting,
			BountyCycleCategory.Crafting,
			BountyCycleCategory.War
		};

		public static void EnsureTable()
		{
			try
			{
				ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Execute("\nCREATE TABLE IF NOT EXISTS bounty_cycle_states (\n    Id INT AUTO_INCREMENT PRIMARY KEY,\n    CharacterId INT NOT NULL,\n    AreaId INT NOT NULL,\n    Category TINYINT NOT NULL,\n    Step TINYINT NOT NULL DEFAULT 0,\n    Route VARCHAR(64) NULL,\n    PendingCheckpoint TINYINT NOT NULL DEFAULT 0,\n    MasteryStars INT NOT NULL DEFAULT 0,\n    DeferredCompletions INT NOT NULL DEFAULT 0,\n    UpdatedAt DATETIME NOT NULL,\n    UNIQUE KEY uniq_bounty_cycle_state (CharacterId, AreaId, Category),\n    INDEX idx_bounty_cycle_character (CharacterId),\n    INDEX idx_bounty_cycle_area (AreaId)\n) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));
				int deferredColumnCount = ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_cycle_states'
  AND COLUMN_NAME = 'DeferredCompletions'").FirstOrDefault());
				if (deferredColumnCount == 0)
				{
					ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Execute(
						"ALTER TABLE bounty_cycle_states ADD COLUMN DeferredCompletions INT NOT NULL DEFAULT 0 AFTER MasteryStars"));
				}
				ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Execute(
					"DELETE FROM bounty_cycle_states WHERE Category = @0",
					new object[1] { (int)BountyCycleCategory.Gathering }));
			}
			catch (Exception exception)
			{
				Logger.Warn(exception, "[BountyCycleService] Could not ensure bounty cycle table");
			}
		}

		public static IReadOnlyList<BountyCycleState> GetStates(int characterId, int areaId)
		{
			if (characterId <= 0 || areaId <= 0)
			{
				return OrderedCategories.Select((BountyCycleCategory category) => new BountyCycleState(characterId, areaId, category, 0, null, BountyCycleCheckpoint.None, 0)).ToArray();
			}
			List<BountyCycleStateRecord> records = ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Query<BountyCycleStateRecord>("SELECT * FROM bounty_cycle_states WHERE CharacterId = @0 AND AreaId = @1", new object[2] { characterId, areaId }).ToList());
			foreach (BountyCycleCategory item in OrderedCategories.Where((BountyCycleCategory category) => records.All((BountyCycleStateRecord record) => record.Category != (int)category)))
			{
				Dictionary<int, int> legacyCounts = BountyContractCompletionService.CountByAreaByObjectiveType(characterId, areaId);
				int value;
				int completionCount = GetObjectiveTypes(item).Sum((BountyObjectiveType type) => legacyCounts.TryGetValue((int)type, out value) ? value : 0);
				BountyCycleState state = BuildLegacyState(characterId, areaId, item, completionCount);
				BountyCycleStateRecord inserted = ToRecord(state);
				ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Insert(inserted));
				records.Add(inserted);
			}
			return OrderedCategories.Select((BountyCycleCategory category) => FromRecord(records.First((BountyCycleStateRecord record) => record.Category == (int)category))).ToArray();
		}

		public static IReadOnlyList<BountyCycleState> EnsureAreaInitialized(Character character, int subAreaId)
		{
			if (character == null)
			{
				return new BountyCycleState[0];
			}
			return GetStates(character.Id, ResolveAreaId(subAreaId));
		}

		public static BountyCycleState RecordNormalCompletion(Character character, BountySlotRecord contract)
		{
			if (character == null || contract == null)
			{
				return null;
			}
			int num = ResolveAreaId(contract.SubAreaId);
			BountyCycleCategory category = ResolveCategory(contract.ObjectiveTypeEnum);
			if (!IsTrackedCategory(category))
			{
				return null;
			}
			BountyCycleState bountyCycleState = GetStates(character.Id, num).FirstOrDefault((BountyCycleState state) => state.Category == category);
			if (bountyCycleState == null)
			{
				return null;
			}
			BountyCycleState bountyCycleState2 = AdvanceNormal(bountyCycleState);
			Save(bountyCycleState2);
			if (!bountyCycleState.Route.HasValue &&
				bountyCycleState.PendingCheckpoint == BountyCycleCheckpoint.None &&
				bountyCycleState2.PendingCheckpoint == BountyCycleCheckpoint.Choice)
			{
				character.SendServerMessage(
					"Votre série attend un choix de voie. Retournez voir le recruteur pour continuer.",
					System.Drawing.Color.Goldenrod);
			}
			else if (bountyCycleState2.DeferredCompletions > bountyCycleState.DeferredCompletions)
			{
				character.SendServerMessage(
					"Progression de série en attente : " + bountyCycleState2.DeferredCompletions +
					" contrat(s) conservé(s). Retournez voir le recruteur.",
					System.Drawing.Color.Goldenrod);
			}
			Logger.Info("[BountyCycleService] Normal completion: Character={0}, Area={1}, Category={2}, Step={3}->{4}, Route={5}, Checkpoint={6}, Targets={7}, Fallback=none, Rarity={8}",
				character.Id, num, category, bountyCycleState.Step, bountyCycleState2.Step,
				bountyCycleState2.Route?.ToString() ?? "none", bountyCycleState2.PendingCheckpoint,
				string.Join(",", (contract.Targets ?? new List<BountyTarget>()).Select(target => target.MonsterId + "x" + target.TargetCount)),
				contract.Rarity);
			return bountyCycleState2;
		}

		public static BountyCycleState RecordMilestoneCompletion(Character character, BountySlotRecord contract)
		{
			if (character == null || contract == null || !contract.IsCycleMilestone)
			{
				return null;
			}
			if (!Enum.TryParse<BountyCycleRoute>(contract.CycleRoute, ignoreCase: true, out var result) || !Enum.IsDefined(typeof(BountyCycleCheckpoint), contract.CycleCheckpoint))
			{
				return null;
			}
			int num = ResolveAreaId(contract.SubAreaId);
			BountyCycleCategory category = ResolveCategory(contract.ObjectiveTypeEnum);
			if (result == BountyCycleRoute.HuntingDungeonAssault)
			{
				category = BountyCycleCategory.Hunting;
			}
			if (!IsTrackedCategory(category))
			{
				return null;
			}
			BountyCycleState bountyCycleState = GetStates(character.Id, num).FirstOrDefault((BountyCycleState state) => state.Category == category);
			if (bountyCycleState == null)
			{
				return null;
			}
			BountyCycleCheckpoint cycleCheckpoint = (BountyCycleCheckpoint)contract.CycleCheckpoint;
			if (bountyCycleState.Route != result || bountyCycleState.PendingCheckpoint != cycleCheckpoint)
			{
				return bountyCycleState;
			}
			BountyCycleState bountyCycleState2 = CompleteMilestone(bountyCycleState, cycleCheckpoint);
			Save(bountyCycleState2);
			Logger.Info("[BountyCycleService] Milestone completion: Character={0}, Area={1}, Category={2}, Step={3}->{4}, Route={5}, Checkpoint={6}, Targets={7}, Fallback={8}, Rarity={9}, Stars={10}",
				character.Id, num, category, bountyCycleState.Step, bountyCycleState2.Step, result, cycleCheckpoint,
				string.Join(",", (contract.Targets ?? new List<BountyTarget>()).Select(target => target.MonsterId + "x" + target.TargetCount)),
				contract.DisplayName != null && contract.DisplayName.IndexOf("Prédateur dominant", StringComparison.OrdinalIgnoreCase) >= 0
					? "no_suitable_dungeon"
					: "none",
				contract.Rarity, bountyCycleState2.MasteryStars);
			return bountyCycleState2;
		}

		public static void Save(BountyCycleState state)
		{
			if (state == null || state.CharacterId <= 0 || state.AreaId <= 0)
			{
				return;
			}
			BountyCycleStateRecord bountyCycleStateRecord = ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Query<BountyCycleStateRecord>("SELECT * FROM bounty_cycle_states WHERE CharacterId = @0 AND AreaId = @1 AND Category = @2 LIMIT 1", new object[3]
			{
				state.CharacterId,
				state.AreaId,
				(int)state.Category
			}).FirstOrDefault());
			BountyCycleStateRecord record = ToRecord(state);
			if (bountyCycleStateRecord == null)
			{
				ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Insert(record));
				return;
			}
			record.Id = bountyCycleStateRecord.Id;
			ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Update(record));
		}

		public static BountyCycleCategory ResolveCategory(BountyObjectiveType objectiveType)
		{
			switch (objectiveType)
			{
			case BountyObjectiveType.HarvestItems:
				return BountyCycleCategory.Gathering;
			case BountyObjectiveType.CraftItems:
				return BountyCycleCategory.Crafting;
			case BountyObjectiveType.PvpHunt:
			case BountyObjectiveType.PvpKolizeum1v1:
			case BountyObjectiveType.PvpKolizeum3v3:
				return BountyCycleCategory.War;
			default:
				return BountyCycleCategory.Hunting;
			}
		}

		public static BountyCycleState AdvanceNormal(BountyCycleState state)
		{
			if (state == null)
			{
				throw new ArgumentNullException("state");
			}
			if (state.PendingCheckpoint == BountyCycleCheckpoint.Special ||
				state.PendingCheckpoint == BountyCycleCheckpoint.Finale ||
				(!state.Route.HasValue && (state.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
				 state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred)))
			{
				return state.With(deferredCompletions: state.DeferredCompletions + 1);
			}
			BountyCycleCheckpoint? pendingCheckpoint;
			if (!state.Route.HasValue && state.Step >= 5)
			{
				int? step = 5;
				pendingCheckpoint = state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred
					? BountyCycleCheckpoint.ChoiceDeferred
					: BountyCycleCheckpoint.Choice;
				return state.With(step, null, clearRoute: false, pendingCheckpoint);
			}
			int num = Math.Min(9, state.Step + 1);
			BountyCycleCheckpoint value = BountyCycleCheckpoint.None;
			if (!state.Route.HasValue && num >= 3)
			{
				value = state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred
					? BountyCycleCheckpoint.ChoiceDeferred
					: BountyCycleCheckpoint.Choice;
			}
			else if (state.Route.HasValue && num == 5)
			{
				value = BountyCycleCheckpoint.Special;
			}
			else if (state.Route.HasValue && num == 9)
			{
				value = BountyCycleCheckpoint.Finale;
			}
			int? step2 = num;
			pendingCheckpoint = value;
			return state.With(step2, null, clearRoute: false, pendingCheckpoint);
		}

		public static BountyCycleState CompleteMilestone(BountyCycleState state, BountyCycleCheckpoint checkpoint)
		{
			if (state == null)
			{
				throw new ArgumentNullException("state");
			}
			if (state.PendingCheckpoint != checkpoint)
			{
				return state;
			}
			if (checkpoint == BountyCycleCheckpoint.Special && state.Step == 5)
			{
				int? step = 6;
				BountyCycleCheckpoint? pendingCheckpoint = BountyCycleCheckpoint.None;
				return ReplayDeferredCompletions(
					state.With(step, null, clearRoute: false, pendingCheckpoint));
			}
			if (checkpoint == BountyCycleCheckpoint.Finale && state.Step == 9)
			{
				int? step2 = 0;
				BountyCycleCheckpoint? pendingCheckpoint = BountyCycleCheckpoint.None;
				int? masteryStars = state.MasteryStars + 1;
				return ReplayDeferredCompletions(
					state.With(step2, null, clearRoute: true, pendingCheckpoint, masteryStars));
			}
			return state;
		}

		public static bool IsRouteAllowed(BountyCycleCategory category, BountyCycleRoute route)
		{
			switch (category)
			{
			case BountyCycleCategory.Hunting:
				return route == BountyCycleRoute.HuntingGreatHunt || route == BountyCycleRoute.HuntingDungeonAssault;
			case BountyCycleCategory.Gathering:
				return route == BountyCycleRoute.GatheringVariedTour || route == BountyCycleRoute.GatheringFocusedVein;
			case BountyCycleCategory.Crafting:
				return route == BountyCycleRoute.CraftingBatchOrder || route == BountyCycleRoute.CraftingMasterpiece;
			case BountyCycleCategory.War:
				return route == BountyCycleRoute.WarTracker || route == BountyCycleRoute.WarGladiator;
			default:
				return false;
			}
		}

		public static bool IsNewContractBlockedByRouteChoice(BountyCycleState state,
			bool isCycleMilestone)
		{
			return state != null && !isCycleMilestone && !state.Route.HasValue &&
				(state.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
				 state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred);
		}

		public static bool IsNewContractBlockedByRouteChoice(IEnumerable<BountyCycleState> states,
			bool isCycleMilestone)
		{
			return states != null && states.Any(state =>
				IsNewContractBlockedByRouteChoice(state, isCycleMilestone));
		}

		public static bool TrySelectRoute(BountyCycleState state, BountyCycleRoute route, out BountyCycleState selected)
		{
			selected = state;
			if (state == null || !IsRouteAllowed(state.Category, route))
			{
				return false;
			}
			if (state.Route.HasValue)
			{
				return state.Route.Value == route;
			}
			if (state.Step < 3 || (state.PendingCheckpoint != BountyCycleCheckpoint.Choice &&
				state.PendingCheckpoint != BountyCycleCheckpoint.ChoiceDeferred))
			{
				return false;
			}
			BountyCycleRoute? route2 = route;
			BountyCycleCheckpoint? pendingCheckpoint = ((state.Step >= 5) ? BountyCycleCheckpoint.Special : BountyCycleCheckpoint.None);
			selected = state.With(null, route2, clearRoute: false, pendingCheckpoint);
			selected = ReplayDeferredCompletions(selected);
			return true;
		}

		private static BountyCycleState ReplayDeferredCompletions(BountyCycleState state)
		{
			while (state.DeferredCompletions > 0 &&
				state.PendingCheckpoint == BountyCycleCheckpoint.None)
			{
				state = state.With(deferredCompletions: state.DeferredCompletions - 1);
				state = AdvanceNormal(state);
			}
			return state;
		}

		public static bool TrySelectRoute(int characterId, int areaId, BountyCycleCategory category, BountyCycleRoute route, out BountyCycleState selected)
		{
			BountyCycleState state = GetStates(characterId, areaId).First((BountyCycleState item) => item.Category == category);
			if (!TrySelectRoute(state, route, out selected))
			{
				return false;
			}
			Save(selected);
			return true;
		}

		public static BountyCycleState BuildLegacyState(int characterId, int areaId, BountyCycleCategory category, int completionCount)
		{
			int val = Math.Max(0, completionCount) % 10;
			val = Math.Min(5, val);
			BountyCycleCheckpoint pendingCheckpoint = ((val >= 3) ? BountyCycleCheckpoint.Choice : BountyCycleCheckpoint.None);
			return new BountyCycleState(characterId, areaId, category, val, null, pendingCheckpoint, 0);
		}

		public static object[] BuildOverlayPayload(IEnumerable<BountyCycleState> states)
		{
			Dictionary<BountyCycleCategory, BountyCycleState> byCategory = (from state in states ?? Enumerable.Empty<BountyCycleState>()
				group state by state.Category).ToDictionary((IGrouping<BountyCycleCategory, BountyCycleState> group) => group.Key, (IGrouping<BountyCycleCategory, BountyCycleState> group) => group.First());
			return ((IEnumerable<BountyCycleCategory>)OrderedCategories).Select((Func<BountyCycleCategory, object>)delegate(BountyCycleCategory category)
			{
				if (!byCategory.TryGetValue(category, out var value))
				{
					value = new BountyCycleState(0, 0, category, 0, null, BountyCycleCheckpoint.None, 0);
				}
				return new Dictionary<string, object>
				{
					{ "id", GetCategoryId(category) },
					{ "label", GetCategoryLabel(category) },
					{ "icon", GetCategoryIcon(category) },
					{ "color", GetCategoryColor(category) },
					{ "step", value.Step },
					{ "current", value.Step },
					{ "target", 10 },
					{ "nextPip", GetNextPip(value) },
					{ "nextKind", GetNextKind(value) },
					{ "ready", IsCheckpointReady(value) },
					{
						"route",
						value.Route.HasValue ? GetRouteId(value.Route.Value) : null
					},
					{
						"badge",
						value.Route.HasValue ? GetRouteBadge(value.Route.Value) : null
					},
					{
						"pending",
						GetCheckpointId(value.PendingCheckpoint)
					},
					{ "deferred", value.DeferredCompletions },
					{ "stars", value.MasteryStars },
					{ "reward", GetNextRewardLabel(value) }
				};
			}).ToArray();
		}

		private static bool IsTrackedCategory(BountyCycleCategory category)
		{
			return OrderedCategories.Contains(category);
		}

		private static IEnumerable<BountyObjectiveType> GetObjectiveTypes(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Gathering:
				return new BountyObjectiveType[1] { BountyObjectiveType.HarvestItems };
			case BountyCycleCategory.Crafting:
				return new BountyObjectiveType[1] { BountyObjectiveType.CraftItems };
			case BountyCycleCategory.War:
				return new BountyObjectiveType[3]
				{
					BountyObjectiveType.PvpHunt,
					BountyObjectiveType.PvpKolizeum1v1,
					BountyObjectiveType.PvpKolizeum3v3
				};
			default:
				return new BountyObjectiveType[2]
				{
					BountyObjectiveType.DefeatMonsters,
					BountyObjectiveType.DefeatDungeon
				};
			}
		}

		private static BountyCycleStateRecord ToRecord(BountyCycleState state)
		{
			return new BountyCycleStateRecord
			{
				CharacterId = state.CharacterId,
				AreaId = state.AreaId,
				Category = (int)state.Category,
				Step = state.Step,
				Route = state.Route?.ToString(),
				PendingCheckpoint = (int)state.PendingCheckpoint,
				MasteryStars = state.MasteryStars,
				DeferredCompletions = state.DeferredCompletions,
				UpdatedAt = state.UpdatedAt
			};
		}

		private static BountyCycleState FromRecord(BountyCycleStateRecord record)
		{
			BountyCycleRoute result;
			BountyCycleRoute? route = ((!string.IsNullOrWhiteSpace(record.Route) && Enum.TryParse<BountyCycleRoute>(record.Route, ignoreCase: true, out result)) ? new BountyCycleRoute?(result) : ((BountyCycleRoute?)null));
			BountyCycleCategory category = (Enum.IsDefined(typeof(BountyCycleCategory), record.Category) ? ((BountyCycleCategory)record.Category) : BountyCycleCategory.Hunting);
			BountyCycleCheckpoint pendingCheckpoint = (Enum.IsDefined(typeof(BountyCycleCheckpoint), record.PendingCheckpoint) ? ((BountyCycleCheckpoint)record.PendingCheckpoint) : BountyCycleCheckpoint.None);
			return new BountyCycleState(record.CharacterId, record.AreaId, category, record.Step, route,
				pendingCheckpoint, record.MasteryStars, record.UpdatedAt, record.DeferredCompletions);
		}

		private static int ResolveAreaId(int subAreaId)
		{
			if (subAreaId <= 0)
			{
				return 0;
			}
			SubArea subArea = Singleton<World>.Instance.GetSubArea(subAreaId);
			if (subArea?.Area != null)
			{
				return subArea.Area.Id;
			}
			return ExecuteDb(() => ServerBase<WorldServer>.Instance.DBAccessor.Database.Query<int>("SELECT AreaId FROM world_subareas WHERE Id = @0", new object[1] { subAreaId }).FirstOrDefault());
		}

		private static void ExecuteDb(Action action)
		{
			ExecuteDb(delegate
			{
				action();
				return true;
			});
		}

		private static T ExecuteDb<T>(Func<T> func)
		{
			SelfRunningTaskPool selfRunningTaskPool = ServerBase<WorldServer>.Instance?.IOTaskPool;
			if (selfRunningTaskPool == null || selfRunningTaskPool.IsInContext || !selfRunningTaskPool.IsRunning)
			{
				return func();
			}
			T result = default(T);
			ExceptionDispatchInfo captured = null;
			ManualResetEventSlim done = new ManualResetEventSlim(initialState: false);
			try
			{
				selfRunningTaskPool.AddMessage(delegate
				{
					try
					{
						result = func();
					}
					catch (Exception source)
					{
						captured = ExceptionDispatchInfo.Capture(source);
					}
					finally
					{
						done.Set();
					}
				});
				done.Wait();
			}
			finally
			{
				if (done != null)
				{
					((IDisposable)done).Dispose();
				}
			}
			captured?.Throw();
			return result;
		}

		public static string GetCategoryId(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Gathering:
				return "gathering";
			case BountyCycleCategory.Crafting:
				return "crafting";
			case BountyCycleCategory.War:
				return "war";
			default:
				return "hunting";
			}
		}

		public static string GetCategoryLabel(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Gathering:
				return "Récolte";
			case BountyCycleCategory.Crafting:
				return "Atelier";
			case BountyCycleCategory.War:
				return "Guerre";
			default:
				return "Chasse";
			}
		}

		public static string GetRouteId(BountyCycleRoute route)
		{
			return route.ToString();
		}

		public static string GetRouteDisplayName(BountyCycleRoute route)
		{
			return GetRouteDisplayName(route, true);
		}

		public static string GetRouteDisplayName(BountyCycleRoute route, bool dungeonAvailable)
		{
			switch (route)
			{
			case BountyCycleRoute.HuntingGreatHunt:
				return "Grande traque";
			case BountyCycleRoute.HuntingDungeonAssault:
				return dungeonAvailable ? "Assaut du donjon" : "Prédateur dominant";
			case BountyCycleRoute.GatheringVariedTour:
				return "Tournée variée";
			case BountyCycleRoute.GatheringFocusedVein:
				return "Filon ciblé";
			case BountyCycleRoute.CraftingBatchOrder:
				return "Commande en série";
			case BountyCycleRoute.CraftingMasterpiece:
				return "Chef-d'œuvre";
			case BountyCycleRoute.WarTracker:
				return "Traqueur";
			case BountyCycleRoute.WarGladiator:
				return "Gladiateur";
			default:
				return route.ToString();
			}
		}

		public static string GetRouteDescription(BountyCycleRoute route, bool dungeonAvailable)
		{
			if (route == BountyCycleRoute.HuntingDungeonAssault && !dungeonAvailable)
			{
				return "Affrontez le monstre local de plus haut niveau.";
			}

			return GetRouteDescription(route);
		}

		public static bool TryResolveGladiatorObjective(string mode, out BountyObjectiveType objectiveType)
		{
			if (string.Equals(mode, "1v1", StringComparison.OrdinalIgnoreCase))
			{
				objectiveType = BountyObjectiveType.PvpKolizeum1v1;
				return true;
			}
			if (string.Equals(mode, "3v3", StringComparison.OrdinalIgnoreCase))
			{
				objectiveType = BountyObjectiveType.PvpKolizeum3v3;
				return true;
			}

			objectiveType = BountyObjectiveType.PvpKolizeum1v1;
			return false;
		}

		public static string GetRouteDescription(BountyCycleRoute route)
		{
			switch (route)
			{
			case BountyCycleRoute.HuntingGreatHunt:
				return "Affrontez plusieurs familles de monstres de la zone.";
			case BountyCycleRoute.HuntingDungeonAssault:
				return "Préparez un assaut lié au donjon de la zone.";
			case BountyCycleRoute.GatheringVariedTour:
				return "Récoltez plusieurs ressources adaptées à vos métiers.";
			case BountyCycleRoute.GatheringFocusedVein:
				return "Concentrez-vous sur une ressource en grande quantité.";
			case BountyCycleRoute.CraftingBatchOrder:
				return "Fabriquez une série d'objets simples.";
			case BountyCycleRoute.CraftingMasterpiece:
				return "Réalisez des objets complexes ou une panoplie.";
			case BountyCycleRoute.WarTracker:
				return "Pourchassez des cibles JcJ générées pour vous.";
			case BountyCycleRoute.WarGladiator:
				return "Remportez des combats de Kolizéum.";
			default:
				return string.Empty;
			}
		}

		public static string GetRouteBadge(BountyCycleRoute route)
		{
			switch (route)
			{
			case BountyCycleRoute.HuntingGreatHunt:
				return "GT";
			case BountyCycleRoute.HuntingDungeonAssault:
				return "DJ";
			case BountyCycleRoute.GatheringVariedTour:
				return "TV";
			case BountyCycleRoute.GatheringFocusedVein:
				return "FC";
			case BountyCycleRoute.CraftingBatchOrder:
				return "SE";
			case BountyCycleRoute.CraftingMasterpiece:
				return "CF";
			case BountyCycleRoute.WarTracker:
				return "TR";
			case BountyCycleRoute.WarGladiator:
				return "GL";
			default:
				return "?";
			}
		}

		public static string GetRouteMilestoneSummary(BountyCycleRoute route,
			BountyCycleCheckpoint checkpoint, bool dungeonAvailable)
		{
			bool finale = checkpoint == BountyCycleCheckpoint.Finale;
			switch (route)
			{
			case BountyCycleRoute.HuntingGreatHunt:
				return finale ? "4 familles × 4" : "3 familles × 2";
			case BountyCycleRoute.HuntingDungeonAssault:
				if (!dungeonAvailable)
					return finale ? "Prédateur local × 4" : "Prédateur local × 2";
				return finale ? "Terminer 1 donjon" : "3 familles × 2";
			case BountyCycleRoute.GatheringVariedTour:
				return finale ? "4 ressources variées" : "3 ressources variées";
			case BountyCycleRoute.GatheringFocusedVein:
				return finale ? "1 ressource • quantité ×4" : "1 ressource • quantité ×2";
			case BountyCycleRoute.CraftingBatchOrder:
				return finale ? "Série d'objets • base 12" : "Série d'objets • base 6";
			case BountyCycleRoute.CraftingMasterpiece:
				return finale ? "Panoplie ou 3 objets" : "2 objets complexes";
			case BountyCycleRoute.WarTracker:
				return finale ? "Vaincre 2 cibles JcJ" : "Vaincre 1 cible JcJ";
			case BountyCycleRoute.WarGladiator:
				return finale ? "2 victoires Kolizéum" : "1 victoire Kolizéum";
			default:
				return string.Empty;
			}
		}

		public static IReadOnlyList<BountyCycleRoute> GetRoutes(BountyCycleCategory category)
		{
			return (from BountyCycleRoute route in Enum.GetValues(typeof(BountyCycleRoute))
				where IsRouteAllowed(category, route)
				select route).ToArray();
		}

		public static BountyCycleContractPlan BuildContractPlan(BountyCycleRoute route, BountyCycleCheckpoint checkpoint)
		{
			bool flag = checkpoint == BountyCycleCheckpoint.Finale;
			switch (route)
			{
			case BountyCycleRoute.HuntingGreatHunt:
				return new BountyCycleContractPlan(BountyObjectiveType.DefeatMonsters, flag ? 4 : 3, flag ? 4 : 2, flag ? "Finale : Grande traque" : "Spécial : Grande traque");
			case BountyCycleRoute.HuntingDungeonAssault:
				return new BountyCycleContractPlan(flag ? BountyObjectiveType.DefeatDungeon : BountyObjectiveType.DefeatMonsters, flag ? 1 : 3, flag ? 1 : 2, flag ? "Finale : Assaut du donjon" : "Spécial : Avant-garde du donjon");
			case BountyCycleRoute.GatheringVariedTour:
				return new BountyCycleContractPlan(BountyObjectiveType.HarvestItems, flag ? 4 : 3, 1, flag ? "Finale : Tournée variée" : "Spécial : Tournée variée");
			case BountyCycleRoute.GatheringFocusedVein:
				return new BountyCycleContractPlan(BountyObjectiveType.HarvestItems, 1, flag ? 4 : 2, flag ? "Finale : Filon ciblé" : "Spécial : Filon ciblé");
			case BountyCycleRoute.CraftingBatchOrder:
				return new BountyCycleContractPlan(BountyObjectiveType.CraftItems, 1, flag ? 12 : 6, flag ? "Finale : Commande en série" : "Spécial : Commande en série");
			case BountyCycleRoute.CraftingMasterpiece:
				return new BountyCycleContractPlan(BountyObjectiveType.CraftItems, flag ? 3 : 2, 1, flag ? "Finale : Chef-d'œuvre" : "Spécial : Chef-d'œuvre");
			case BountyCycleRoute.WarTracker:
				return new BountyCycleContractPlan(BountyObjectiveType.PvpHunt, (!flag) ? 1 : 2, 1, flag ? "Finale : Double traque" : "Spécial : Traqueur");
			case BountyCycleRoute.WarGladiator:
				return new BountyCycleContractPlan(BountyObjectiveType.PvpKolizeum1v1, 1, (!flag) ? 1 : 2, flag ? "Finale : Gladiateur" : "Spécial : Gladiateur");
			default:
				throw new ArgumentOutOfRangeException("route");
			}
		}

		public static BountyRarity GetMilestoneMinimumRarity(BountyCycleCheckpoint checkpoint, int rank)
		{
			if (checkpoint == BountyCycleCheckpoint.Finale)
			{
				return (rank >= BountyReputationService.MaxRank) ? BountyRarity.Legendary : BountyRarity.Epic;
			}
			return BountyRarity.Rare;
		}

		private static string GetNextRewardLabel(BountyCycleState state)
		{
			if (state.DeferredCompletions > 0)
				return "+" + state.DeferredCompletions;
			if (!state.Route.HasValue)
				return state.Step >= 3 ? "VOIE" : "Voie au 3";
			if (IsSpecialReady(state))
				return "SPÉCIAL";
			if (state.Step < 5)
				return "Spécial au 6";
			if (IsFinaleReady(state))
				return "FINALE";
			return "Finale au 10";
		}

		private static string GetNextKind(BountyCycleState state)
		{
			if (!state.Route.HasValue)
				return "choice";
			if (IsSpecialReady(state) || state.Step < 5)
				return "special";
			return "finale";
		}

		private static int GetNextPip(BountyCycleState state)
		{
			if (!state.Route.HasValue || state.Step < 3)
				return 3;
			if (IsSpecialReady(state) || state.Step < 5)
				return 6;
			return 10;
		}

		private static bool IsCheckpointReady(BountyCycleState state)
		{
			return state.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
				state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred ||
				IsSpecialReady(state) ||
				IsFinaleReady(state);
		}

		private static bool IsSpecialReady(BountyCycleState state)
		{
			return state.Route.HasValue &&
				(state.PendingCheckpoint == BountyCycleCheckpoint.Special || state.Step == 5);
		}

		private static bool IsFinaleReady(BountyCycleState state)
		{
			return state.Route.HasValue &&
				(state.PendingCheckpoint == BountyCycleCheckpoint.Finale || state.Step >= 9);
		}

		public static string GetCategoryIcon(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Crafting:
				return "A";
			case BountyCycleCategory.War:
				return "G";
			default:
				return "C";
			}
		}

		public static int GetCategoryColor(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Crafting:
				return 11048745;
			case BountyCycleCategory.War:
				return 13369344;
			default:
				return 12628275;
			}
		}

		private static string GetCheckpointId(BountyCycleCheckpoint checkpoint)
		{
			if (checkpoint == BountyCycleCheckpoint.None)
				return null;
			return checkpoint == BountyCycleCheckpoint.ChoiceDeferred
				? "choice"
				: checkpoint.ToString().ToLowerInvariant();
		}
	}
}
