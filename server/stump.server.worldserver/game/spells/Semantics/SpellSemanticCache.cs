using System.Collections.Concurrent;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public static class SpellSemanticCache
    {
        private static readonly ConcurrentDictionary<int, SpellSemantic> s_cache = new ConcurrentDictionary<int, SpellSemantic>();

        public static SpellSemantic Get(Spell spell)
        {
            if (spell == null) return null;
            var key = spell.Id * 100 + spell.CurrentLevel;
            return s_cache.GetOrAdd(key, _ => SpellSemanticBuilder.Build(spell));
        }

        public static void Invalidate(int spellId)
        {
            foreach (var key in s_cache.Keys.Where(k => k / 100 == spellId).ToList())
                s_cache.TryRemove(key, out _);
        }

        public static void Clear()
        {
            s_cache.Clear();
        }
    }
}
