using System.Collections.Generic;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellLevelMechanicalContract
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public uint SpellLevelRowId { get; set; }
        public string SpellName { get; set; }
        public PlayableBreedEnum Breed { get; set; }
        public bool IsVariant { get; set; }
        public int? VariantPairSpellId { get; set; }
        public string Source { get; set; }
        public string Fingerprint { get; set; }
        public bool HasCustomCastHandler { get; set; }
        public string CustomCastHandlerType { get; set; }
        public ContractVerificationStatus CustomHandlerStatus { get; set; } = ContractVerificationStatus.AutoDerived;
        public SpellCastConstraintContract Constraints { get; set; } = new SpellCastConstraintContract();
        public List<SpellEffectContract> NormalEffects { get; } = new List<SpellEffectContract>();
        public List<SpellEffectContract> CriticalEffects { get; } = new List<SpellEffectContract>();
        public ContractVerificationStatus Status { get; set; } = ContractVerificationStatus.AutoDerived;
    }
}
