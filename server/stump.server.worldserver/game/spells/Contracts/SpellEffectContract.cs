using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellEffectContract
    {
        public int RawEffectId { get; set; }
        public int Uid { get; set; }
        public string EffectEnumName { get; set; }
        public int DiceNum { get; set; }
        public int DiceFace { get; set; }
        public int Value { get; set; }
        public int Modificator { get; set; }
        public int Duration { get; set; }
        public int Delay { get; set; }
        public int Random { get; set; }
        public int Group { get; set; }
        public bool Hidden { get; set; }
        public int SpellId { get; set; }
        public int Order { get; set; }
        public string Triggers { get; set; }
        public bool Trigger { get; set; }
        public int Dispellable { get; set; }
        public bool ForClientOnly { get; set; }
        public int EffectElement { get; set; }
        public string TargetMask { get; set; }
        public TargetPredicateNode TargetPredicate { get; set; }
        public string ZoneShape { get; set; }
        public uint ZoneSize { get; set; }
        public uint ZoneMinSize { get; set; }
        public int ZoneEfficiencyPercent { get; set; }
        public int ZoneMaxEfficiency { get; set; }
        public string EffectHandlerType { get; set; }
        public string CustomCastHandlerType { get; set; }
        public int? SubSpellId { get; set; }
        public int? SubSpellLevel { get; set; }
        public int? StateId { get; set; }
        public int? SummonEntityId { get; set; }
        public string ExpectedOwnership { get; set; }
        public string Source { get; set; }
        public SpellEffectFixContract EffectFix { get; set; }
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.AutoDerived;
        public List<OutcomeContract> ExpectedOutcomes { get; } = new List<OutcomeContract>();
        public List<StateTransitionContract> StateTransitions { get; } = new List<StateTransitionContract>();
        public List<EntityTransitionContract> EntityTransitions { get; } = new List<EntityTransitionContract>();
    }

    public sealed class SpellEffectFixContract
    {
        public int Id { get; set; }
        public int? SpellId { get; set; }
        public int? SpellLevelId { get; set; }
        public int? EffectId { get; set; }
        public int? EffectIndex { get; set; }
        public int? TriggerBuffDuration { get; set; }
        public int? Dispellable { get; set; }
        public int? ActionId { get; set; }
        public int? ClientEffectId { get; set; }
        public int? Priority { get; set; }
    }
}
