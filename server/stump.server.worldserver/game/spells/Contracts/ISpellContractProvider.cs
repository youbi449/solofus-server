namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public interface ISpellContractProvider
    {
        string HandlerType { get; }
        void DescribeContract(SpellContractBuilder builder, SpellContractProviderContext context);
    }
}
