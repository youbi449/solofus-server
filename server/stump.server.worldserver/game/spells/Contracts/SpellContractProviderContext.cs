namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellContractProviderContext
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string CustomCastHandlerType { get; set; }
        public SpellMechanicalContract Contract { get; set; }
    }
}
