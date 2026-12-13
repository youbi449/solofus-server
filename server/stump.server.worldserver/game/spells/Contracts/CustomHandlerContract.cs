using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class CustomHandlerContract
    {
        public string HandlerType { get; set; }
        public string ProviderType { get; set; }
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.Unresolved;
        public string Summary { get; set; }
        public List<string> Preconditions { get; } = new List<string>();
        public List<string> TargetingRules { get; } = new List<string>();
        public List<string> Postconditions { get; } = new List<string>();
        public List<string> NoEffectCases { get; } = new List<string>();
        public List<string> RedundancyKeys { get; } = new List<string>();
    }
}
