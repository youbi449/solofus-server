namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellContractBuilder
    {
        private readonly SpellMechanicalContract m_contract;

        public SpellContractBuilder(SpellMechanicalContract contract)
        {
            m_contract = contract;
            if (m_contract.CustomHandlerContract == null)
                m_contract.CustomHandlerContract = new CustomHandlerContract();
        }

        public CustomHandlerContract CustomHandler => m_contract.CustomHandlerContract;

        public void MarkHandlerProvided(string providerType, string summary)
        {
            CustomHandler.ProviderType = providerType;
            CustomHandler.Status = ContractVerificationStatus.HandlerProvided;
            CustomHandler.Summary = summary;
        }

        public void AddPrecondition(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !CustomHandler.Preconditions.Contains(value))
                CustomHandler.Preconditions.Add(value);
        }

        public void AddTargetingRule(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !CustomHandler.TargetingRules.Contains(value))
                CustomHandler.TargetingRules.Add(value);
        }

        public void AddPostcondition(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !CustomHandler.Postconditions.Contains(value))
                CustomHandler.Postconditions.Add(value);
        }

        public void AddNoEffectCase(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !CustomHandler.NoEffectCases.Contains(value))
                CustomHandler.NoEffectCases.Add(value);
        }

        public void AddRedundancyKey(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && !CustomHandler.RedundancyKeys.Contains(value))
                CustomHandler.RedundancyKeys.Add(value);
        }
    }
}
