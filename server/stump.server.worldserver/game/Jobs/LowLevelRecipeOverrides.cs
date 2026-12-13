using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Jobs
{
    // Explicit, reversible corrections. Never rewrite a recipe that has since changed.
    internal static class LowLevelRecipeOverrides
    {
        internal sealed class Change
        {
            internal readonly int Id;
            internal readonly string BeforeIds, BeforeQuantities, AfterIds, AfterQuantities;
            internal Change(int id, string before, string quantities, string after, string newQuantities)
            { Id = id; BeforeIds = before; BeforeQuantities = quantities; AfterIds = after; AfterQuantities = newQuantities; }
        }

        internal static readonly Change[] Changes = {
            new Change(7880, "7906,383,2425", "5,10,1", "383,2425", "15,1"),
            new Change(7881, "2419,7906,383,7903,2179", "1,5,10,10,1", "2419,383,2661,387", "1,15,4,1"),
            new Change(7883, "2422,7905,384,304,7907", "1,2,20,20,1", "2422,384,304", "1,22,21"),
            new Change(7884, "304,7905,384,8002,2414,7907", "30,2,30,5,1,1", "304,384,652,2414", "21,22,2,1"),
            new Change(7885, "304,7905,2428,7907,384", "20,2,1,2,20", "304,384,2428", "22,22,1"),
            new Change(7886, "2411,304,7907,7905,384", "1,30,2,3,30", "2411,304,384", "1,22,23"),
            new Change(1704, "1670,415,1690,649,651,418", "4,4,2,2,1,2", "6899,6900,1690,388,652", "4,4,4,2,1"),
            new Change(8619, "8994,8745,8763,8744,8749", "1,2,2,10,10", "8994,8745,1690,8744,8749", "1,2,2,10,10"),
            new Change(8634, "8994,8747,8744,8751,439", "1,2,10,10,14", "8994,8747,8744,8751,387", "1,2,10,10,6")
        };
        private static readonly List<RecipeRecord> Applied = new List<RecipeRecord>();

        internal static bool TryApply(RecipeRecord recipe, Change change, IEnumerable<RecipeRecord> workshopRecipes = null)
        {
            if (recipe == null || recipe.Id != change.Id || recipe.IngredientIdsCSV != change.BeforeIds || recipe.QuantitiesBin != change.BeforeQuantities)
                return false;
            var ids = change.AfterIds.Split(',').Select(int.Parse).ToArray();
            var quantities = change.AfterQuantities.Split(',').Select(uint.Parse).ToArray();
            if (ids.Length != quantities.Length || ids.Distinct().Count() != ids.Length || quantities.Any(q => q == 0))
                return false;
            // CraftDialog resolves by ingredients, not by the result selected in the UI.
            // A second recipe with the same ingredients would manufacture the wrong item.
            if (workshopRecipes != null && workshopRecipes.Any(other => other != null && other.Id != recipe.Id && other.SkillId == recipe.SkillId &&
                other.IngredientIds != null && other.Quantities != null &&
                other.IngredientIds.Length == ids.Length && other.Quantities.Length == ids.Length &&
                ids.Select((id, index) => new { id, quantity = quantities[index] }).All(i => {
                    var index = Array.IndexOf(other.IngredientIds, i.id);
                    return index >= 0 && other.Quantities[index] == i.quantity;
                }))) return false;
            recipe.IngredientIds = ids;
            recipe.Quantities = quantities;
            return true;
        }

        internal static void Apply(IReadOnlyDictionary<int, RecipeRecord> recipes)
        {
            Applied.Clear();
            foreach (var change in Changes)
            {
                recipes.TryGetValue(change.Id, out var recipe);
                if (TryApply(recipe, change, recipes.Values)) Applied.Add(recipe);
                else LogManager.GetCurrentClassLogger().Warn("[Recipes] Override {0} skipped: baseline differs or workshop collision; audit required", change.Id);
            }
            LogManager.GetCurrentClassLogger().Info("[Recipes] Applied {0}/{1} low-level corrections", Applied.Count, Changes.Length);
        }

        internal static void SendOverlay(WorldClient client)
        {
            if (client == null || !client.Connected || Applied.Count == 0) return;
            ClientOverlayService.Instance.SendOverlayDirect(client, "Recipes", Applied.Select(r => new ClientOverlayService.OverlayItem
            {
                Id = (uint)r.Id,
                Obj = new Dictionary<string, object> { ["resultId"] = r.Id, ["resultNameId"] = r.ResultNameId, ["resultTypeId"] = r.ResultTypeId,
                    ["resultLevel"] = r.ResultLevel, ["ingredientIds"] = r.IngredientIds, ["quantities"] = r.Quantities, ["jobId"] = r.JobId, ["skillId"] = r.SkillId }
            }).ToList());
        }
    }
}
