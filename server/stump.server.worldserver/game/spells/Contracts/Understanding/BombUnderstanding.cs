namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class BombUnderstanding
    {
        public int BombId { get; set; }
        public int InstantSpellId { get; set; }
        public int ChainReactionSpellId { get; set; }
        public int ExplosionSpellId { get; set; }
        public int WallId { get; set; }
        public int ComboCoeff { get; set; }
    }
}
