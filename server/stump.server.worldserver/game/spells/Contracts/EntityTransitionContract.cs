namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class EntityTransitionContract
    {
        public string Operation { get; set; }
        public int EntityId { get; set; }
        public string Ownership { get; set; }
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.AutoDerived;
    }
}
