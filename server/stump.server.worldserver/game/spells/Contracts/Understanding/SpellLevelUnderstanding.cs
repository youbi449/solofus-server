using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class SpellLevelUnderstanding
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public uint SpellLevelRowId { get; set; }
        public string Fingerprint { get; set; }
        public SpellCastConstraintContract Constraints { get; set; }
        public List<EffectUnderstanding> Effects { get; } = new List<EffectUnderstanding>();
    }
}
