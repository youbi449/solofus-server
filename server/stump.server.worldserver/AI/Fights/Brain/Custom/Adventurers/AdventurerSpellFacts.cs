using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerSpellFacts
    {
        public AdventurerSpellFacts(int spellId, Spell spell, SpellSemantic semantic)
        {
            SpellId = spellId;
            Spell = spell;
            Semantic = semantic;
        }

        public int SpellId { get; private set; }

        public Spell Spell { get; private set; }

        public SpellSemantic Semantic { get; private set; }
    }
}
