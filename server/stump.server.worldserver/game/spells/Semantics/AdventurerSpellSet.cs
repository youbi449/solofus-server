using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class AdventurerSpellSet
    {
        private readonly Dictionary<int, Spell> m_spellsById;
        private IReadOnlyList<Spell> m_damageSpells;
        private IReadOnlyList<Spell> m_healSpells;
        private IReadOnlyList<Spell> m_buffSpells;
        private IReadOnlyList<Spell> m_controlSpells;
        private IReadOnlyList<Spell> m_summonSpells;
        private IReadOnlyList<Spell> m_movementSpells;
        private IReadOnlyList<Spell> m_specialSpells;

        public AdventurerSpellSet(IEnumerable<Spell> spells)
        {
            m_spellsById = spells?.ToDictionary(s => s.Id) ?? new Dictionary<int, Spell>();
            AllSpells = m_spellsById.Values.ToList();
        }

        public IReadOnlyList<Spell> AllSpells { get; }

        public IReadOnlyList<Spell> DamageSpells
        {
            get
            {
                if (m_damageSpells == null)
                    m_damageSpells = Filter(SpellCapability.DealsDamage);
                return m_damageSpells;
            }
        }
        public IReadOnlyList<Spell> HealSpells
        {
            get
            {
                if (m_healSpells == null)
                    m_healSpells = Filter(SpellCapability.HealsHp);
                return m_healSpells;
            }
        }
        public IReadOnlyList<Spell> BuffSpells
        {
            get
            {
                if (m_buffSpells == null)
                    m_buffSpells = Filter(
                        SpellCapability.BuffsAp | SpellCapability.BuffsMp | SpellCapability.BuffsDamage |
                        SpellCapability.BuffsShield | SpellCapability.BuffsResistance | SpellCapability.BuffsRange |
                        SpellCapability.BuffsCritical | SpellCapability.BuffsVitality | SpellCapability.BuffsStrength |
                        SpellCapability.BuffsAgility | SpellCapability.BuffsIntelligence | SpellCapability.BuffsChance |
                        SpellCapability.BuffsWisdom);
                return m_buffSpells;
            }
        }
        public IReadOnlyList<Spell> ControlSpells
        {
            get
            {
                if (m_controlSpells == null)
                    m_controlSpells = Filter(
                        SpellCapability.StealsAp | SpellCapability.StealsMp | SpellCapability.DebuffsAp |
                        SpellCapability.DebuffsMp | SpellCapability.SkipsTurn | SpellCapability.Kills |
                        SpellCapability.Dispels);
                return m_controlSpells;
            }
        }
        public IReadOnlyList<Spell> SummonSpells
        {
            get
            {
                if (m_summonSpells == null)
                    m_summonSpells = Filter(SpellCapability.SummonsCreature | SpellCapability.CreatesDouble);
                return m_summonSpells;
            }
        }
        public IReadOnlyList<Spell> MovementSpells
        {
            get
            {
                if (m_movementSpells == null)
                    m_movementSpells = Filter(SpellCapability.Teleports | SpellCapability.Pushes | SpellCapability.Pulls);
                return m_movementSpells;
            }
        }
        public IReadOnlyList<Spell> SpecialSpells
        {
            get
            {
                if (m_specialSpells == null)
                    m_specialSpells = Filter(SpellCapability.PlacesGlyph);
                return m_specialSpells;
            }
        }

        public bool HasHeal => HealSpells.Any();
        public bool HasBuff => BuffSpells.Any();
        public bool HasDamage => DamageSpells.Any();
        public bool HasControl => ControlSpells.Any();
        public bool HasSummon => SummonSpells.Any();
        public bool HasMovement => MovementSpells.Any();

        public IReadOnlyList<Spell> GetSpellsWithCapability(SpellCapability cap) => Filter(cap);

        public IReadOnlyList<Spell> GetSpellsByElement(ElementType element)
        {
            SpellCapability cap;
            switch (element)
            {
                case ElementType.Fire:
                    cap = SpellCapability.DealsDamageFire;
                    break;
                case ElementType.Water:
                    cap = SpellCapability.DealsDamageWater;
                    break;
                case ElementType.Earth:
                    cap = SpellCapability.DealsDamageEarth;
                    break;
                case ElementType.Air:
                    cap = SpellCapability.DealsDamageAir;
                    break;
                case ElementType.Neutral:
                    cap = SpellCapability.DealsDamageNeutral;
                    break;
                default:
                    cap = SpellCapability.DealsDamage;
                    break;
            }
            return Filter(cap);
        }

        public Spell GetBestDamageSpell()
        {
            return DamageSpells
                .OrderByDescending(s => GetSemantic(s).TotalAverageDamage)
                .FirstOrDefault();
        }

        public Spell GetBestDamageSpell(ElementType element)
        {
            return GetSpellsByElement(element)
                .OrderByDescending(s => GetSemantic(s).TotalAverageDamage)
                .FirstOrDefault();
        }

        public Spell GetBestHealSpell() => HealSpells
            .OrderByDescending(s => GetSemantic(s).TotalAverageHeal)
            .FirstOrDefault();

        public Spell GetBuffSpell(BuffType type) => BuffSpells
            .Where(s =>
            {
                var semantic = GetSemantic(s);
                return !semantic.IsOffensive
                    && !semantic.TargetsEnemies
                    && semantic.Buffs.Any(b => b.Type == type);
            })
            .FirstOrDefault();

        public Spell GetDebuffSpell(DebuffType type) => ControlSpells
            .Where(s => GetSemantic(s).Debuffs.Any(d => d.Type == type))
            .FirstOrDefault();

        public Spell GetControlSpell(ControlType type) => ControlSpells
            .Where(s => GetSemantic(s).Controls.Any(c => c.Type == type))
            .FirstOrDefault();

        public Spell GetMovementSpell(MovementType type) => MovementSpells
            .Where(s => GetSemantic(s).Movements.Any(m => m.Type == type))
            .FirstOrDefault();

        public Spell GetSummonSpell(SummonType type) => SummonSpells
            .Where(s => GetSemantic(s).Summons.Any(su => su.Type == type))
            .FirstOrDefault();

        public Spell GetSpellById(int id) => m_spellsById.TryGetValue(id, out var spell) ? spell : null;

        private IReadOnlyList<Spell> Filter(SpellCapability cap)
            => AllSpells.Where(s => (GetSemantic(s).Capabilities & cap) != 0).ToList();

        private static SpellSemantic GetSemantic(Spell spell)
            => SpellSemanticCache.Get(spell);
    }
}
