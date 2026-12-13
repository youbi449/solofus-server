using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class SubSpellUnderstanding
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public bool IsImmediate { get; set; }
        public bool IsDelayedOrTriggered { get; set; }
        public List<EffectIntentKind> Intents { get; } = new List<EffectIntentKind>();
    }
}
