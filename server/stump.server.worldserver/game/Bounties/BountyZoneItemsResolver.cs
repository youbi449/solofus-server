using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyZoneItemsResolver
    {
        public static BountyZoneItemsResolver Instance { get; } = new BountyZoneItemsResolver();

        private readonly Dictionary<int, List<int>> _harvestableItemsCache = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, List<HarvestableItemTarget>> _harvestableTargetsCache = new Dictionary<int, List<HarvestableItemTarget>>();
        private readonly Dictionary<int, List<HarvestableItemTarget>> _bountyHarvestableTargetsCache = new Dictionary<int, List<HarvestableItemTarget>>();
        private readonly Dictionary<int, List<int>> _craftableItemsCache = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, List<int>> _bountyCraftableItemsCache = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, List<int>> _bountyCraftableItemsByLevelCache = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, int> _craftIngredientLevelCache = new Dictionary<int, int>();
        private readonly object _sync = new object();

        private enum CraftIngredientMode
        {
            RequireAllAreaIngredients,
            RequireAnyAreaIngredient,
            IgnoreAreaIngredients
        }

        public struct HarvestableItemTarget
        {
            public HarvestableItemTarget(int itemId, int jobId)
                : this(itemId, jobId, 1)
            {
            }

            public HarvestableItemTarget(int itemId, int jobId, int levelMin)
            {
                ItemId = itemId;
                JobId = jobId;
                LevelMin = levelMin;
            }

            public int ItemId { get; }
            public int JobId { get; }
            public int LevelMin { get; }
        }

        public bool HasHarvestableItems(int subAreaId) => GetHarvestableItems(subAreaId).Count > 0;

        public bool HasCraftableItems(int subAreaId) => GetCraftableItems(subAreaId).Count > 0;

        public void ClearCaches()
        {
            lock (_sync)
            {
                _harvestableItemsCache.Clear();
                _harvestableTargetsCache.Clear();
                _bountyHarvestableTargetsCache.Clear();
                _craftableItemsCache.Clear();
                _bountyCraftableItemsCache.Clear();
                _bountyCraftableItemsByLevelCache.Clear();
                _craftIngredientLevelCache.Clear();
            }
        }

        public bool IsValidHarvestableItem(int itemId)
        {
            return IsOverlaySafeItemTemplate(ItemManager.Instance.TryGetTemplate(itemId));
        }

        public bool IsValidCraftableItem(int itemId)
        {
            return IsValidCraftableItem(itemId, 0);
        }

        public bool IsValidCraftableItem(int itemId, int subAreaId)
        {
            if (itemId <= 0)
                return false;

            var bounds = subAreaId > 0
                ? ResolveBountyCraftLevelBounds(subAreaId)
                : new CraftLevelBounds(1, int.MaxValue);
            var availableIngredients = subAreaId > 0
                ? ResolveAvailableCraftIngredients(subAreaId)
                : null;

            return JobManager.Instance.Recipes.Values.Any(recipe =>
                recipe != null &&
                recipe.Id == itemId &&
                IsValidCraftRecipe(recipe, bounds.MinLevel, bounds.MaxLevel, availableIngredients,
                    subAreaId > 0 ? CraftIngredientMode.RequireAnyAreaIngredient : CraftIngredientMode.IgnoreAreaIngredients));
        }

        /// <summary>
        /// Returns the highest level needed by the ingredients of a recipe.
        /// Crafted ingredients are inspected recursively so a low-level result
        /// cannot hide a high-level sub-recipe.
        /// </summary>
        public int GetCraftIngredientLevel(int itemId)
        {
            if (itemId <= 0 || !JobManager.Instance.Recipes.ContainsKey(itemId))
                return 0;

            lock (_sync)
            {
                if (_craftIngredientLevelCache.TryGetValue(itemId, out var cached))
                    return cached;
            }

            var level = ResolveCraftIngredientLevel(itemId, new HashSet<int>());

            lock (_sync)
            {
                _craftIngredientLevelCache[itemId] = level;
            }

            return level;
        }

        public List<HarvestableItemTarget> GetHarvestableTargets(int subAreaId)
        {
            if (subAreaId <= 0)
                return new List<HarvestableItemTarget>();

            lock (_sync)
            {
                if (_harvestableTargetsCache.TryGetValue(subAreaId, out var cached))
                    return cached;
            }

            var items = ResolveHarvestableTargets(subAreaId);

            lock (_sync)
            {
                _harvestableTargetsCache[subAreaId] = items;
            }

            return items;
        }

        public List<int> GetHarvestableItems(int subAreaId)
        {
            if (subAreaId <= 0)
                return new List<int>();

            lock (_sync)
            {
                if (_harvestableItemsCache.TryGetValue(subAreaId, out var cached))
                    return cached;
            }

            var items = GetHarvestableTargets(subAreaId)
                .Select(target => target.ItemId)
                .Distinct()
                .ToList();

            lock (_sync)
            {
                _harvestableItemsCache[subAreaId] = items;
            }

            return items;
        }

        public List<HarvestableItemTarget> GetBountyHarvestableTargets(int subAreaId)
        {
            if (subAreaId <= 0)
                return new List<HarvestableItemTarget>();

            var cacheKey = GetCraftableCacheKey(subAreaId);
            lock (_sync)
            {
                if (_bountyHarvestableTargetsCache.TryGetValue(cacheKey, out var cached))
                    return cached;
            }

            var items = ResolveBountyHarvestableTargets(subAreaId);

            lock (_sync)
            {
                _bountyHarvestableTargetsCache[cacheKey] = items;
            }

            return items;
        }

        public List<int> GetCraftableItems(int subAreaId)
        {
            if (subAreaId <= 0)
                return new List<int>();

            var cacheKey = GetCraftableCacheKey(subAreaId);
            lock (_sync)
            {
                if (_craftableItemsCache.TryGetValue(cacheKey, out var cached))
                    return cached;
            }

            var items = ResolveCraftableItems(subAreaId);

            lock (_sync)
            {
                _craftableItemsCache[cacheKey] = items;
            }

            return items;
        }

        public List<int> GetBountyCraftableItems(int subAreaId)
        {
            if (subAreaId <= 0)
                return new List<int>();

            var cacheKey = GetCraftableCacheKey(subAreaId);
            lock (_sync)
            {
                if (_bountyCraftableItemsCache.TryGetValue(cacheKey, out var cached))
                    return cached;
            }

            var ingredientMode = RequiresAllBountyIngredients(GetAreaIdFromSubArea(subAreaId))
                ? CraftIngredientMode.RequireAllAreaIngredients
                : CraftIngredientMode.RequireAnyAreaIngredient;
            var items = ResolveCraftableItems(subAreaId, ingredientMode,
                ResolveBountyCraftLevelBounds(subAreaId));

            lock (_sync)
            {
                _bountyCraftableItemsCache[cacheKey] = items;
            }

            return items;
        }

        public List<int> GetBountyCraftableItemsForLevel(int maxLevel)
        {
            var safeMaxLevel = Math.Max(1, Math.Min(200, maxLevel));
            lock (_sync)
            {
                if (_bountyCraftableItemsByLevelCache.TryGetValue(safeMaxLevel, out var cached))
                    return cached;
            }

            var bounds = new CraftLevelBounds(1, safeMaxLevel);
            var items = JobManager.Instance.Recipes.Values
                .Where(recipe => IsValidCraftRecipe(recipe, bounds.MinLevel, bounds.MaxLevel, null,
                    CraftIngredientMode.IgnoreAreaIngredients))
                .Select(recipe => recipe.Id)
                .Distinct()
                .ToList();

            lock (_sync)
            {
                _bountyCraftableItemsByLevelCache[safeMaxLevel] = items;
            }

            return items;
        }

        private static List<HarvestableItemTarget> ResolveHarvestableTargets(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return new List<HarvestableItemTarget>();

            return subArea.Maps
                .SelectMany(map => map.GetInteractiveObjects())
                .SelectMany(interactive => interactive.GetSkills().OfType<SkillHarvest>())
                .Where(skill => skill.SkillTemplate != null)
                .Select(skill => new
                {
                    Template = ItemManager.Instance.TryGetTemplate(skill.SkillTemplate.GatheredRessourceItem),
                    JobId = skill.SkillTemplate.ParentJobId,
                    LevelMin = (int)skill.SkillTemplate.LevelMin
                })
                .Where(entry => entry.JobId > 0 && IsOverlaySafeItemTemplate(entry.Template))
                .Select(entry => new HarvestableItemTarget(entry.Template.Id, entry.JobId, entry.LevelMin))
                .GroupBy(target => new { target.ItemId, target.JobId })
                .Select(group => group.OrderBy(target => target.LevelMin).First())
                .ToList();
        }

        private static List<HarvestableItemTarget> ResolveBountyHarvestableTargets(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return new List<HarvestableItemTarget>();

            var subAreaIds = subArea.Area?.SubAreas
                .Select(entry => entry.Id)
                .Where(id => id > 0)
                .Distinct()
                .ToList() ?? new List<int> { subAreaId };

            return subAreaIds
                .SelectMany(ResolveHarvestableTargets)
                .GroupBy(target => new { target.ItemId, target.JobId })
                .Select(group => group.OrderBy(target => target.LevelMin).First())
                .ToList();
        }

        private static List<int> ResolveCraftableItems(int subAreaId)
        {
            return ResolveCraftableItems(subAreaId, CraftIngredientMode.RequireAllAreaIngredients);
        }

        private static List<int> ResolveCraftableItems(int subAreaId, CraftIngredientMode ingredientMode,
            CraftLevelBounds? explicitBounds = null)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return new List<int>();

            var bounds = explicitBounds ?? ResolveCraftLevelBounds(subAreaId);
            var availableIngredients = ingredientMode != CraftIngredientMode.IgnoreAreaIngredients
                ? ResolveAvailableCraftIngredients(subAreaId)
                : null;

            var craftableItems = JobManager.Instance.Recipes.Values
                .Where(recipe => IsValidCraftRecipe(recipe, bounds.MinLevel, bounds.MaxLevel, availableIngredients, ingredientMode))
                .Select(recipe => recipe.Id)
                .Distinct()
                .ToList();

            return craftableItems;
        }

        private static CraftLevelBounds ResolveCraftLevelBounds(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return new CraftLevelBounds(1, int.MaxValue);

            var areaLevel = ResolveAreaLevel(subArea.Area, subArea);
            var minLevel = 1;
            var maxLevel = areaLevel + 20;
            return new CraftLevelBounds(minLevel, maxLevel);
        }

        private static CraftLevelBounds ResolveBountyCraftLevelBounds(int subAreaId)
        {
            return new CraftLevelBounds(1, int.MaxValue);
        }

        private static int ResolveAreaLevel(Maps.Area area, Maps.SubArea fallbackSubArea)
        {
            var levels = area?.SubAreas
                .Select(sub => (int)sub.Record.Level)
                .Where(level => level > 0)
                .ToList();

            if (levels == null || levels.Count == 0)
                return (int)(fallbackSubArea?.Record?.Level ?? 1);

            return (int)Math.Round(levels.Average());
        }

        private static int GetCraftableCacheKey(int subAreaId)
        {
            var areaId = GetAreaIdFromSubArea(subAreaId);
            return areaId > 0 ? areaId : subAreaId;
        }

        private static int GetAreaIdFromSubArea(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            return subArea?.Area?.Id ?? 0;
        }

        private static HashSet<int> ResolveAvailableCraftIngredients(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return new HashSet<int>();

            var subAreaIds = subArea.Area?.SubAreas
                .Select(entry => entry.Id)
                .Where(id => id > 0)
                .Distinct()
                .ToList() ?? new List<int> { subAreaId };

            var itemIds = new HashSet<int>();

            foreach (var id in subAreaIds)
            {
                foreach (var target in ResolveHarvestableTargets(id))
                    itemIds.Add(target.ItemId);

                foreach (var drop in BountyLootManager.Instance.GetMonsterDropsForSubArea(id))
                    if (drop != null && drop.ItemId > 0)
                        itemIds.Add(drop.ItemId);
            }

            AddAreaNpcShopItems(subArea.Area?.Id ?? 0, itemIds);

            return itemIds;
        }

        private static void AddAreaNpcShopItems(int areaId, HashSet<int> itemIds)
        {
            if (areaId <= 0 || itemIds == null)
                return;

            var shopActions = NpcManager.Instance.GetNpcSpawns()
                .Where(spawn => World.Instance.GetMap(spawn.MapId)?.SubArea?.Area?.Id == areaId)
                .SelectMany(spawn => spawn.Template?.Actions ?? new List<NpcActionDatabase>())
                .OfType<NpcBuySellAction>()
                .Where(action => action.TokenId <= 0)
                .GroupBy(action => action.Record.Id)
                .Select(group => group.First());

            foreach (var action in shopActions)
            {
                foreach (var item in action.Items)
                {
                    if (item?.Item != null && item.Item.Id > 0)
                        itemIds.Add(item.Item.Id);
                }
            }
        }

        internal static bool RequiresAllBountyIngredients(int areaId)
        {
            return areaId == BountySlotManager.INCARNAM_AREA_ID;
        }

        internal static bool AreRecipeIngredientsAvailable(IEnumerable<int> ingredientIds,
            ISet<int> availableIngredients, bool requireAll)
        {
            if (ingredientIds == null || availableIngredients == null || availableIngredients.Count == 0)
                return false;

            return requireAll
                ? ingredientIds.All(availableIngredients.Contains)
                : ingredientIds.Any(availableIngredients.Contains);
        }

        private static bool IsValidCraftRecipe(RecipeRecord recipe, int minLevel, int maxLevel,
            HashSet<int> availableIngredients, CraftIngredientMode ingredientMode = CraftIngredientMode.RequireAllAreaIngredients)
        {
            if (recipe == null)
                return false;

            if (recipe.Id <= 0 || recipe.ResultLevel < minLevel || recipe.ResultLevel > maxLevel)
                return false;

            if (recipe.JobId <= 0 || JobManager.Instance.GetJobTemplate(recipe.JobId) == null)
                return false;

            if (recipe.SkillId <= 0 || !InteractiveManager.Instance.SkillsTemplates.TryGetValue(recipe.SkillId, out var skillTemplate))
                return false;

            if (skillTemplate.IsForgemagus || !skillTemplate.ClientDisplay)
                return false;

            if (skillTemplate.CraftableItemIds == null || !skillTemplate.CraftableItemIds.Contains(recipe.Id))
                return false;

            if (!IsOverlaySafeItemTemplate(recipe.ItemTemplate))
                return false;

            if (recipe.ItemTemplate.Cursed || recipe.ItemTemplate.Etheral)
                return false;

            if (recipe.IngredientIds == null || recipe.Quantities == null || recipe.IngredientIds.Length == 0)
                return false;

            if (recipe.IngredientIds.Length != recipe.Quantities.Length)
                return false;

            if (recipe.Ingredients == null || recipe.Ingredients.Length != recipe.IngredientIds.Length)
                return false;

            if (availableIngredients != null && ingredientMode != CraftIngredientMode.IgnoreAreaIngredients)
            {
                if (availableIngredients.Count == 0)
                    return false;

                if (ingredientMode == CraftIngredientMode.RequireAllAreaIngredients &&
                    !AreRecipeIngredientsAvailable(recipe.IngredientIds, availableIngredients, requireAll: true))
                    return false;

                if (ingredientMode == CraftIngredientMode.RequireAnyAreaIngredient &&
                    !AreRecipeIngredientsAvailable(recipe.IngredientIds, availableIngredients, requireAll: false))
                    return false;
            }

            return true;
        }

        private static int ResolveCraftIngredientLevel(int recipeItemId, HashSet<int> visited)
        {
            if (recipeItemId <= 0 || visited == null || !visited.Add(recipeItemId))
                return 0;

            if (!JobManager.Instance.Recipes.TryGetValue(recipeItemId, out var recipe) || recipe == null ||
                recipe.IngredientIds == null)
            {
                visited.Remove(recipeItemId);
                return 0;
            }

            var highestLevel = 0;
            for (var index = 0; index < recipe.IngredientIds.Length; index++)
            {
                var ingredientId = recipe.IngredientIds[index];
                var ingredientTemplate = ItemManager.Instance.TryGetTemplate(ingredientId);
                if (ingredientTemplate == null && recipe.Ingredients != null && index < recipe.Ingredients.Length)
                    ingredientTemplate = recipe.Ingredients[index];

                if (ingredientTemplate != null)
                    highestLevel = Math.Max(highestLevel, (int)ingredientTemplate.Level);

                if (JobManager.Instance.Recipes.ContainsKey(ingredientId))
                {
                    var ingredientRecipe = JobManager.Instance.Recipes[ingredientId];
                    if (ingredientRecipe != null)
                        highestLevel = Math.Max(highestLevel, (int)ingredientRecipe.ResultLevel);

                    highestLevel = Math.Max(highestLevel,
                        ResolveCraftIngredientLevel(ingredientId, visited));
                }
            }

            visited.Remove(recipeItemId);
            return highestLevel;
        }

        private static bool IsOverlaySafeItemTemplate(ItemTemplate template)
        {
            if (template == null || template.Id <= 0 || template.Id > short.MaxValue)
                return false;

            var itemType = template.Type;
            if (itemType == null)
                return false;

            return true;
        }

        private struct CraftLevelBounds
        {
            public CraftLevelBounds(int minLevel, int maxLevel)
            {
                MinLevel = minLevel;
                MaxLevel = maxLevel;
            }

            public int MinLevel { get; }
            public int MaxLevel { get; }
        }
    }
}
