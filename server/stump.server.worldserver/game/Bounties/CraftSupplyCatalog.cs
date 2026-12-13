using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Interactives.Skills;

namespace Stump.Server.WorldServer.Game.Bounties
{
    internal static class CraftSupplyCatalog
    {
        private static readonly object Sync = new object();
        private static CraftAccessibility evaluator;
        private static List<CraftAccessibility.Source> sources;

        [Stump.Server.BaseServer.Initialization.Initialization(Stump.Server.BaseServer.Initialization.InitializationPass.Last)]
        public static void Initialize()
        {
            EnsureLoaded();
            NLog.LogManager.GetCurrentClassLogger().Info("[CraftSupply] Indexed {0} supported supply routes", sources.Count);
        }

        internal static CraftAccessibility.Result Evaluate(Character character, int itemId, int quantity = 1)
        {
            EnsureLoaded();
            var area = character?.Map?.SubArea?.Area?.Id ?? 0;
            return evaluator.Evaluate(itemId, (character?.Level ?? 1) + 10,
                job => job == (int)Stump.DofusProtocol.Enums.JobEnum.BASE ? 200 : character?.Jobs?.FirstOrDefault(j => j.Id == job)?.Level ?? 0,
                area == BountySlotManager.INCARNAM_AREA_ID ? area : 0, quantity);
        }

        internal static bool CanOffer(Character character, BountySlotRecord slot)
        {
            return slot.ObjectiveTypeEnum != BountyObjectiveType.CraftItems ||
                (slot.Targets.Count > 0 && slot.Targets.All(t => Evaluate(character, t.MonsterId, t.TargetCount).Accessible));
        }

        internal static string NextMilestoneHint(Character character)
        {
            if (character?.Jobs == null || character.Map?.Area == null)
                return "Les commandes suivent vos métiers et les ressources accessibles.";
            EnsureLoaded();
            var levels = character.Jobs.ToDictionary(j => j.Id, j => (int)j.Level);
            var localRecipes = new HashSet<int>(BountyZoneItemsResolver.Instance.GetBountyCraftableItems(character.Map.SubArea.Id));
            var next = JobManager.Instance.Recipes.Values.Where(r => r.ItemTemplate != null &&
                    localRecipes.Contains(r.Id) && levels.ContainsKey(r.JobId) && r.ResultLevel > levels[r.JobId])
                .OrderBy(r => r.ResultLevel - levels[r.JobId]).ThenBy(r => r.Id)
                .Take(100).FirstOrDefault(r => evaluator.Evaluate(r.Id, character.Level + 10,
                    job => job == r.JobId ? (int)r.ResultLevel : levels.TryGetValue(job, out var level) ? level : 0,
                    character.Map.Area.Id == BountySlotManager.INCARNAM_AREA_ID ? character.Map.Area.Id : 0).Accessible);
            return next == null ? "Les commandes suivent vos métiers et les ressources accessibles."
                : "Prochaine recette : " + BountyQuestBridge.ResolveLocalizedTargetName(next.ItemTemplate.NameId) +
                  " (" + BountyQuestBridge.ResolveLocalizedTargetName(JobManager.Instance.GetJobTemplate(next.JobId)?.NameId ?? 0) +
                  " niveau " + next.ResultLevel + ").";
        }

        internal static int Quantity(Character character, int itemId, int desired)
        {
            // Equipment is a piece of work, never a mass-production quota.
            var item = ItemManager.Instance.TryGetTemplate(itemId);
            var equipment = item != null && EquipmentTypes.Contains((int)item.TypeId);
            for (int amount = equipment ? 1 : Math.Min(6, desired); amount > 0; amount--)
                if (Evaluate(character, itemId, amount).Accessible) return amount;
            return 0;
        }

        internal static readonly HashSet<int> EquipmentTypes = new HashSet<int>
            { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 16, 17, 19, 81, 82 };

        private static void EnsureLoaded()
        {
            lock (Sync)
            {
                if (evaluator != null) return;
                var result = new List<CraftAccessibility.Source>();
                // Only ordinary, enabled spawns are admitted. Dungeon-only, conditional,
                // event and unknown drops cannot silently unlock mandatory orders.
                foreach (var spawn in MonsterManager.Instance.GetMonsterSpawns().Where(s => !s.IsDisabled && s.Frequency > 0))
                {
                    var sub = World.Instance.GetSubArea(spawn.SubAreaId ?? World.Instance.GetMap(spawn.MapId ?? 0)?.SubArea?.Id ?? 0);
                    if (sub == null || !(spawn.MapId.HasValue
                        ? IsSupplyMap(World.Instance.GetMap(spawn.MapId.Value), true)
                        : sub.Maps.Any(map => IsSupplyMap(map, true)))) continue;
                    var monster = MonsterManager.Instance.GetTemplate(spawn.MonsterId);
                    if (monster == null) continue;
                    foreach (var grade in monster.Grades.Where(g => g.GradeId >= spawn.MinGrade && g.GradeId <= spawn.MaxGrade))
                    foreach (var drop in monster.DroppableItems.Where(d => string.IsNullOrWhiteSpace(d.Condition) && d.ProspectingLock <= 100))
                    {
                        var rates = new[] { drop.DropRateForGrade1, drop.DropRateForGrade2, drop.DropRateForGrade3, drop.DropRateForGrade4, drop.DropRateForGrade5 };
                        var rate = grade.GradeId > 0 && grade.GradeId <= rates.Length ? rates[grade.GradeId - 1] : 0;
                        if (rate <= 0) continue;
                        result.Add(new CraftAccessibility.Source { ItemId = drop.ItemId,
                            Level = Math.Max((int)grade.Level, (int)sub.Record.Level), AreaId = sub.Area.Id,
                            SubAreaId = sub.Id, Effort = 100 / rate, Kind = "drop:" + monster.Id });
                    }
                }
                foreach (var sub in World.Instance.GetSubAreas())
                foreach (var map in sub.Maps.Where(m => IsSupplyMap(m, false)))
                foreach (var skill in map.GetInteractiveObjects().SelectMany(i => i.GetSkills()).OfType<SkillHarvest>())
                {
                    var target = skill.SkillTemplate;
                    if (target == null || target.GatheredRessourceItem <= 0) continue;
                    result.Add(new CraftAccessibility.Source { ItemId = target.GatheredRessourceItem, Level = Math.Max(1, (int)sub.Record.Level),
                        JobId = target.ParentJobId, JobLevel = (int)target.LevelMin, AreaId = sub.Area.Id,
                        SubAreaId = sub.Id, Kind = "harvest" });
                }
                foreach (var spawn in NpcManager.Instance.GetNpcSpawns())
                {
                    var map = World.Instance.GetMap(spawn.MapId);
                    var sub = map?.SubArea;
                    if (sub == null || spawn.Template == null || !IsSupplyMap(map, false)) continue;
                    foreach (var shop in spawn.Template.Actions.OfType<NpcBuySellAction>()
                        .Where(a => a.TokenId <= 0 && a.ConditionExpression == null))
                    foreach (var entry in shop.Items.Where(i => i.Item != null && string.IsNullOrWhiteSpace(i.BuyCriterion) && i.Price >= 0 && i.Price <= 100))
                        result.Add(new CraftAccessibility.Source { ItemId = entry.Item.Id, Level = Math.Max(1, (int)sub.Record.Level),
                            AreaId = sub.Area.Id, SubAreaId = sub.Id, Effort = Math.Max(1, entry.Price / 10), Kind = "shop" });
                }
                sources = result.GroupBy(s => new { s.ItemId, s.Level, s.JobId, s.JobLevel, s.AreaId, s.SubAreaId, s.Kind })
                    .Select(g => g.OrderBy(s => s.Effort).First()).ToList();
                evaluator = new CraftAccessibility(JobManager.Instance.Recipes, sources);
            }
        }

        public static string AuditJson()
        {
            EnsureLoaded();
            var rows = JobManager.Instance.Recipes.Values
                .Where(r => r.ItemTemplate != null && r.ItemTemplate.Level <= 60 && EquipmentTypes.Contains((int)r.ItemTemplate.TypeId))
                .OrderBy(r => r.ItemTemplate.Level).ThenBy(r => r.Id)
                .Select(r => new { id = r.Id, name = BountyQuestBridge.ResolveLocalizedTargetName(r.ItemTemplate.NameId),
                    level = r.ItemTemplate.Level, recipeLevel = r.ResultLevel,
                    assessment = evaluator.Evaluate(r.Id, (int)r.ItemTemplate.Level + 10, job => (int)r.ItemTemplate.Level + 10),
                    ingredients = r.IngredientIds.Select((id, i) => new { id, quantity = r.Quantities[i],
                        name = BountyQuestBridge.ResolveLocalizedTargetName(ItemManager.Instance.TryGetTemplate(id)?.NameId ?? 0),
                        sources = sources.Where(s => s.ItemId == id).OrderBy(s => Math.Max(s.Level, s.JobLevel)).Take(3) }) });
            var corrections = LowLevelRecipeOverrides.Changes.Select(change => {
                var recipe = JobManager.Instance.Recipes[change.Id];
                var signature = RecipeSignature(recipe);
                var matches = Stump.Server.WorldServer.Game.Interactives.InteractiveManager.Instance.SkillsTemplates[recipe.SkillId].Recipes
                    .Where(r => RecipeSignature(r) == signature).Select(r => r.Id).ToArray();
                return new { id = recipe.Id, ingredients = recipe.IngredientIdsCSV, quantities = recipe.QuantitiesBin,
                    applied = recipe.IngredientIdsCSV == change.AfterIds && recipe.QuantitiesBin == change.AfterQuantities,
                    matchingRecipes = matches,
                    accessibleForRoutineOrder = evaluator.Evaluate(recipe.Id, (int)recipe.ResultLevel + 10, job => (int)recipe.ResultLevel).Accessible };
            }).ToArray();
            return JsonConvert.SerializeObject(new { scope = "Equipment level 1-60; ordinary spawns, harvest, unconditional cheap shops; unknown is not inaccessible",
                corrections, recipes = rows }, Formatting.Indented);
        }

        private static bool IsSupplyMap(Map map, bool forMonsters)
        {
            return map != null && ClientMapCatalog.IsClientCompatible(map.Id) && !map.IsDungeon() &&
                !map.IsInstantiated && (!forMonsters || !map.Record.SpawnDisabled);
        }

        private static string RecipeSignature(Stump.Server.WorldServer.Database.Jobs.RecipeRecord recipe)
        {
            return string.Join(";", recipe.IngredientIds.Select((id, index) => new { id, quantity = recipe.Quantities[index] })
                .OrderBy(x => x.id).Select(x => x.id + ":" + x.quantity));
        }
    }
}
