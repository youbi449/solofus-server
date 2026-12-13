namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class HealEffectSemantic
    {
        public int Min { get; set; }
        public int Max { get; set; }
        public bool IsPercent { get; set; }
        public bool IsPerHPLost { get; set; }
        public bool IsPerDamage { get; set; }

        public int AverageValue => Min == 0 && Max == 0 ? 0 : (Min + Max) / 2;
    }
}
