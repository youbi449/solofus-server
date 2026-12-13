using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    /// <summary>
    /// Canonical spell inspection result assembled from server-side spell data.
    /// Stable DTO shared by human-readable and machine-readable output paths.
    /// </summary>
    public class SpellInspectionModel
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public uint NameId { get; set; }
        public uint DescriptionId { get; set; }
        public string FrenchName { get; set; }
        public string FrenchDescription { get; set; }
        public int TypeId { get; set; }
        public string TypeShortName { get; set; }
        public string TypeLongName { get; set; }

        /// <summary>Whether a custom SpellCastHandler is registered for this spell.</summary>
        public bool HasCustomCastHandler { get; set; }

        /// <summary>Type name of the custom handler, or null when default cast path is used.</summary>
        public string CastHandlerTypeName { get; set; }

        /// <summary>
        /// Advisory tactical role derived from canonical effect data.
        /// Advisory only — never authoritative. Always verify against raw Levels data.
        /// </summary>
        public string TacticalSummary { get; set; }

        public List<SpellLevelInspection> Levels { get; set; } = new List<SpellLevelInspection>();
        public List<SpellAiReference> AiReferences { get; set; } = new List<SpellAiReference>();

        /// <summary>Where the inspection was assembled from: live server data or a generated artifact.</summary>
        public string InspectionSource { get; set; }

        /// <summary>Full path of the generated artifact when InspectionSource is artifact.</summary>
        public string ArtifactPath { get; set; }

        /// <summary>Last write time of the generated artifact in local time, formatted as ISO-8601.</summary>
        public string ArtifactLastWriteTime { get; set; }

        /// <summary>Human-readable warning for snapshot inspection modes.</summary>
        public string ArtifactWarning { get; set; }
    }

    /// <summary>Per-level canonical spell data including cast constraints and effects.</summary>
    public class SpellLevelInspection
    {
        public int LevelNumber { get; set; }
        public uint LevelRowId { get; set; }

        // Cast constraints
        public uint ApCost { get; set; }
        public uint Range { get; set; }
        public uint MinRange { get; set; }
        public bool CastInLine { get; set; }
        public bool CastInDiagonal { get; set; }
        public bool CastTestLos { get; set; }
        public bool RangeCanBeBoosted { get; set; }

        public uint CriticalHitProbability { get; set; }
        public uint CriticalFailureProbability { get; set; }
        public uint MaxCastPerTurn { get; set; }
        public uint MaxCastPerTarget { get; set; }
        public uint InitialCooldown { get; set; }
        public int GlobalCooldown { get; set; }
        public uint MinPlayerLevel { get; set; }

        public List<EffectInspection> Effects { get; set; } = new List<EffectInspection>();
        public List<EffectInspection> CriticalEffects { get; set; } = new List<EffectInspection>();
    }

    /// <summary>Canonical effect data from a spell level.</summary>
    public class EffectInspection
    {
        public int EffectId { get; set; }
        public string EffectName { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public int Value { get; set; }
        public int Duration { get; set; }
        public int Delay { get; set; }
        public string ZoneShape { get; set; }
        public int ZoneSize { get; set; }
        public string TargetMask { get; set; }
    }

    /// <summary>
    /// Reference to a adventurer AI tactical mapping that includes this spell ID.
    /// Helps operators detect mismatches between canonical spell behavior and AI categorization.
    /// </summary>
    public class SpellAiReference
    {
        /// <summary>Breed/class owning the tactical mapping (e.g. "Xelor", "Iop").</summary>
        public string BreedName { get; set; }

        /// <summary>Name of the spell-ID array (e.g. "AllDamageSpells", "AllHealSpells").</summary>
        public string ArrayName { get; set; }

        /// <summary>Zero-based index of this spell ID within the array.</summary>
        public int Index { get; set; }
    }
}
