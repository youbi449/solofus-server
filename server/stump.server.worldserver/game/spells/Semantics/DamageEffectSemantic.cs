namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class DamageEffectSemantic
    {
        public ElementType Element { get; set; }
        public bool IsBestElement { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public bool IsPercent { get; set; }
        public bool IsPerHPLost { get; set; }
        public bool IsSteal { get; set; }
        public bool IsPerAP { get; set; }
        public bool IsRemainingMP { get; set; }
        public int Duration { get; set; }
        public int Delay { get; set; }

        public int AverageValue => Min == 0 && Max == 0 ? 0 : (Min + Max) / 2;
    }
}
