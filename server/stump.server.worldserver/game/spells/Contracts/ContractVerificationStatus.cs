namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public enum ContractVerificationStatus
    {
        AutoDerived,
        HandlerProvided,
        RuntimeVerified,
        ClientOnly,
        ClientServerDrift,
        Unresolved,
        Unsupported
    }
}
