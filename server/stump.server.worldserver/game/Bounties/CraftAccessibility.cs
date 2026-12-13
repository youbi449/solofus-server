using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.Jobs;

namespace Stump.Server.WorldServer.Game.Bounties
{
    // A recipe is affordable in effort only when every ingredient has a known route.
    // Inventory and the player market deliberately do not unlock mandatory orders.
    internal sealed class CraftAccessibility
    {
        internal sealed class Source
        {
            public int ItemId, Level, JobId, JobLevel, AreaId, SubAreaId;
            public double Effort = 1;
            public string Kind;
        }

        internal sealed class Result
        {
            public bool Accessible;
            public string Reason;
            public int BlockingItemId;
            public double Effort;
        }

        private readonly IReadOnlyDictionary<int, RecipeRecord> recipes;
        private readonly Dictionary<int, List<Source>> sources;

        internal CraftAccessibility(IReadOnlyDictionary<int, RecipeRecord> recipes, IEnumerable<Source> sources)
        {
            this.recipes = recipes;
            this.sources = sources.GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => g.ToList());
        }

        internal Result Evaluate(int itemId, int characterLevel, Func<int, int> jobLevel, int areaId = 0, int quantity = 1)
        {
            return Visit(itemId, characterLevel, jobLevel, areaId, quantity, new HashSet<int>(), true);
        }

        private Result Visit(int id, int level, Func<int, int> jobs, int area, double quantity, HashSet<int> path, bool root)
        {
            if (quantity <= 0 || quantity > 10000 || path.Count >= 16 || !path.Add(id))
                return Fail(id, "Recette cyclique ou quantité invalide");
            try
            {
                Result best = null;
                if (!root && sources.TryGetValue(id, out var alternatives))
                {
                    var source = alternatives.Where(s => s.Level <= level &&
                        (s.JobId == 0 || jobs(s.JobId) >= s.JobLevel) &&
                        (area == 0 || s.AreaId == area))
                        .OrderBy(s => s.Effort).FirstOrDefault();
                    if (source != null)
                        best = new Result { Accessible = true, Effort = quantity * source.Effort };
                }
                if (!recipes.TryGetValue(id, out var recipe))
                    return Bound(best ?? Fail(id, "Source accessible non confirmée"), id);
                if (jobs(recipe.JobId) < recipe.ResultLevel)
                    return Bound(best ?? Fail(id, "Niveau de métier insuffisant : " + recipe.ResultLevel), id);
                if (recipe.IngredientIds == null || recipe.Quantities == null || recipe.IngredientIds.Length == 0 ||
                    recipe.IngredientIds.Length != recipe.Quantities.Length)
                    return Bound(best ?? Fail(id, "Recette incomplète"), id);
                double effort = 0;
                for (int i = 0; i < recipe.IngredientIds.Length; i++)
                {
                    var ingredient = Visit(recipe.IngredientIds[i], level, jobs, area,
                        quantity * recipe.Quantities[i], path, false);
                    if (!ingredient.Accessible)
                        return Bound(best ?? ingredient, id);
                    effort += ingredient.Effort;
                }
                var crafted = new Result { Accessible = true, Effort = effort };
                return Bound(best != null && best.Effort < effort ? best : crafted, id);
            }
            finally { path.Remove(id); }
        }

        private static Result Bound(Result result, int id)
        {
            return result.Accessible && result.Effort > 160
                ? Fail(id, "Approvisionnement trop long pour une commande") : result;
        }

        private static Result Fail(int id, string reason)
        {
            return new Result { BlockingItemId = id, Reason = reason };
        }
    }
}
