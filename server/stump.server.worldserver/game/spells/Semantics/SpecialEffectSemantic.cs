namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class SpecialEffectSemantic
    {
        public SpecialType Type { get; set; }
        public int Duration { get; set; }
        public int TriggerSpellId { get; set; }
        public int TriggerSpellLevel { get; set; }
    }
}
