using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public enum TargetPredicateKind
    {
        UnknownCriterion,
        TargetType,
        HasState,
        NotHasState,
        MonsterId,
        NotMonsterId,
        BreedId,
        NotBreedId,
        LifeAbove,
        LifeBelow,
        Carried,
        NearPortal,
        NotNearPortal,
        TelefragEligible,
        IsSummoner,
        NotSummoner,
        HasFreeSummonSlot,
        SummonLimitReached,
        JustSummoned,
        ClientIgnored,
        LastAttacker,
        NotLastAttacker,
        AllTargets,
        AppliesToCaster,
        And,
        Or
    }

    public sealed class TargetPredicateNode
    {
        public TargetPredicateKind Kind { get; set; }
        public string Raw { get; set; }
        public string Value { get; set; }
        public List<TargetPredicateNode> Children { get; } = new List<TargetPredicateNode>();
    }
}
