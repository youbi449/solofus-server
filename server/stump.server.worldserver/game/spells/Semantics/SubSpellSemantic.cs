namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class SubSpellSemantic
    {
        public int SubSpellId { get; set; }
        public int SubSpellLevel { get; set; }
        public SpellSemantic Spell { get; set; }
    }
}
