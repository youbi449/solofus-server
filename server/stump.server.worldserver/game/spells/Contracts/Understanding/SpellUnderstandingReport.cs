using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class SpellUnderstandingReport
    {
        public int SpellCount { get; set; }
        public int LevelCount { get; set; }
        public int EffectCount { get; set; }
        public int UnknownEffectCount { get; set; }
        public int ConditionalEffectCount { get; set; }
        public int SubSpellEffectCount { get; set; }
        public int BombEffectCount { get; set; }
        public int CustomHandlerSpellCount { get; set; }
        public List<string> UnknownEffects { get; } = new List<string>();
    }
}
