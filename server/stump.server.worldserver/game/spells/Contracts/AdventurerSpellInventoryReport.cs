using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class AdventurerSpellInventoryReport
    {
        public int BreedCount { get; set; }
        public int SpellCount { get; set; }
        public int VariantCount { get; set; }
        public int LevelCount { get; set; }
        public int UniqueFingerprintCount { get; set; }
        public int CustomHandlerCount { get; set; }
        public int SubSpellCount { get; set; }
        public List<AdventurerBreedSpellInventory> Breeds { get; } = new List<AdventurerBreedSpellInventory>();
        public List<AdventurerSpellInventoryEntry> Spells { get; } = new List<AdventurerSpellInventoryEntry>();
        public List<int> EffectIds { get; } = new List<int>();
        public List<string> TargetMasks { get; } = new List<string>();
        public List<string> TargetPredicateKinds { get; } = new List<string>();
        public List<string> UnknownTargetMasks { get; } = new List<string>();
        public List<int> UnresolvedSpellIds { get; } = new List<int>();
        public List<string> UnresolvedCustomHandlers { get; } = new List<string>();
    }

    public sealed class AdventurerBreedSpellInventory
    {
        public int BreedId { get; set; }
        public string BreedName { get; set; }
        public int SpellSlots { get; set; }
        public int SpellCount { get; set; }
        public int VariantCount { get; set; }
        public int LevelCount { get; set; }
        public int UniqueFingerprintCount { get; set; }
    }

    public sealed class AdventurerSpellInventoryEntry
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public int TypeId { get; set; }
        public bool HasCustomCastHandler { get; set; }
        public string CustomCastHandlerType { get; set; }
        public string CustomHandlerContractStatus { get; set; }
        public string CustomHandlerContractProvider { get; set; }
        public List<AdventurerSpellCoverage> Coverage { get; } = new List<AdventurerSpellCoverage>();
        public List<AdventurerSpellLevelInventory> Levels { get; } = new List<AdventurerSpellLevelInventory>();
        public List<AdventurerSubSpellInventory> SubSpells { get; } = new List<AdventurerSubSpellInventory>();
        public List<int> EffectIds { get; } = new List<int>();
        public List<int> UnsupportedEffectIds { get; } = new List<int>();
        public List<string> EffectNames { get; } = new List<string>();
        public List<string> EffectHandlerTypes { get; } = new List<string>();
        public List<string> TargetMasks { get; } = new List<string>();
        public List<string> TargetPredicateKinds { get; } = new List<string>();
        public List<string> UnknownTargetMasks { get; } = new List<string>();
    }

    public sealed class AdventurerSpellCoverage
    {
        public int BreedId { get; set; }
        public string BreedName { get; set; }
        public bool IsVariant { get; set; }
        public int? VariantPairSpellId { get; set; }
        public int ObtainLevel { get; set; }
        public string Source { get; set; }
    }

    public sealed class AdventurerSpellLevelInventory
    {
        public int Level { get; set; }
        public uint LevelRowId { get; set; }
        public uint MinPlayerLevel { get; set; }
        public string Fingerprint { get; set; }
        public int NormalEffectCount { get; set; }
        public int CriticalEffectCount { get; set; }
    }

    public sealed class AdventurerSubSpellInventory
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public int SourceEffectId { get; set; }
    }
}
