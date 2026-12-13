using System.Collections.Concurrent;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Breeds;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Reuses pre-built looks when ghosts are materialized into live actors.
    /// </summary>
    public static class PopulationLookPool
    {
        private static readonly ConcurrentDictionary<string, ActorLook> s_lookCache =
            new ConcurrentDictionary<string, ActorLook>();

        public static ActorLook GetOrCreate(PopulationGhost ghost)
        {
            if (ghost == null)
                return null;

            var cacheKey = BuildCacheKey(ghost);
            return s_lookCache.GetOrAdd(cacheKey, _ => PopulationLookBuilder.BuildLookFromRecipe(
                ghost.BreedId,
                ghost.Sex,
                ghost.Level,
                ghost.PreferredElement,
                ghost.PaletteIndex,
                ghost.HeadSkinIndex));
        }

        internal static string BuildCacheKey(PopulationGhost ghost)
        {
            return string.Join(
                ":",
                ghost.BreedId,
                (int)ghost.Sex,
                ghost.Level,
                (int)ghost.PreferredElement,
                ghost.PaletteIndex,
                ghost.HeadSkinIndex);
        }

        internal static void ClearCacheForTests()
        {
            s_lookCache.Clear();
        }
    }
}
