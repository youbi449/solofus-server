namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class StateTransitionContract
    {
        public int StateId { get; set; }
        public string Operation { get; set; }
        public int Duration { get; set; }
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.AutoDerived;
    }
}
