using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class SpellUnderstanding
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public bool HasCustomCastHandler { get; set; }
        public string CustomCastHandlerType { get; set; }
        public UnderstandingConfidence Confidence { get; set; } = UnderstandingConfidence.Unknown;
        public List<SpellLevelUnderstanding> Levels { get; } = new List<SpellLevelUnderstanding>();
    }
}
