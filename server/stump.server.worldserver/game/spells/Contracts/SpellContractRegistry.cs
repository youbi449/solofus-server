using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellContractRegistry
    {
        private readonly Dictionary<string, SpellLevelMechanicalContract> m_levelsByFingerprint =
            new Dictionary<string, SpellLevelMechanicalContract>();

        public List<SpellMechanicalContract> Spells { get; } = new List<SpellMechanicalContract>();

        public IReadOnlyDictionary<string, SpellLevelMechanicalContract> LevelsByFingerprint => m_levelsByFingerprint;

        public void Add(SpellMechanicalContract spell)
        {
            if (spell == null)
                return;

            Spells.Add(spell);
            foreach (var level in spell.Levels.Where(level => !string.IsNullOrWhiteSpace(level.Fingerprint)))
            {
                if (!m_levelsByFingerprint.ContainsKey(level.Fingerprint))
                    m_levelsByFingerprint.Add(level.Fingerprint, level);
            }
        }
    }
}
