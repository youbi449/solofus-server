namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public enum OutcomeContractKind
    {
        Damage,
        EffectiveHeal,
        EffectiveBuff,
        EffectiveDebuff,
        Movement,
        SummonCreated,
        SetupCreated,
        RedundantBuff,
        EmptyTarget,
        WrongTarget,
        NoEffect,
        Unsupported,
        Unresolved,
        Shield,
        Removal,
        AllyDanger,
        NullOutcome
    }

    public sealed class OutcomeContract
    {
        public OutcomeContractKind Kind { get; set; }
        public string Detail { get; set; }
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.AutoDerived;
    }
}
