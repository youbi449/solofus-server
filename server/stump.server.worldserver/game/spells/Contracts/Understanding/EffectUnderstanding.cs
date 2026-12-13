using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class EffectUnderstanding
    {
        public int RawEffectId { get; set; }
        public string EffectName { get; set; }
        public int DiceNum { get; set; }
        public int DiceFace { get; set; }
        public int Value { get; set; }
        public int Duration { get; set; }
        public int Delay { get; set; }
        public string TargetMask { get; set; }
        public bool ForClientOnly { get; set; }
        public EffectIntentKind PrimaryIntent { get; set; } = EffectIntentKind.Unknown;
        public UnderstandingConfidence Confidence { get; set; } = UnderstandingConfidence.Unknown;
        public bool IsUnconditional { get; set; }
        public bool RequiresPortal { get; set; }
        public bool RequiresTelefrag { get; set; }
        public bool RequiresJustSummoned { get; set; }
        public bool IsCasterPredicate { get; set; }
        public int? SubSpellId { get; set; }
        public int? SubSpellLevel { get; set; }
        public int? StateId { get; set; }
        public int? SummonEntityId { get; set; }
        public string EffectHandlerType { get; set; }
        public BombUnderstanding Bomb { get; set; }
        public List<EffectIntentKind> Intents { get; } = new List<EffectIntentKind>();
        public List<TargetPredicateKind> TargetPredicateKinds { get; } = new List<TargetPredicateKind>();
        public List<string> Conditions { get; } = new List<string>();
        public List<SubSpellUnderstanding> SubSpells { get; } = new List<SubSpellUnderstanding>();
    }
}
