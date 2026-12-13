namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class BuffEffectSemantic
    {
        public BuffType Type { get; set; }
        public int Value { get; set; }
        public int Duration { get; set; }
        public bool IsPercent { get; set; }
    }
}
