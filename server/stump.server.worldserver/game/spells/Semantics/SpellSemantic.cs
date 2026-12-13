using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public class SpellSemantic
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }

        public int ApCost { get; set; }
        public int Range { get; set; }
        public int MinRange { get; set; }
        public bool CastInLine { get; set; }
        public bool CastInDiagonal { get; set; }
        public bool NeedsLos { get; set; }
        public bool RangeCanBeBoosted { get; set; }
        public int MaxCastPerTurn { get; set; }
        public int MaxCastPerTarget { get; set; }
        public int Cooldown { get; set; }
        public int ZoneSize { get; set; }
        public SpellShapeEnum ZoneShape { get; set; }
        public bool HasNonPointZone { get; set; }

        public SpellCapability Capabilities { get; set; }

        public List<DamageEffectSemantic> Damages { get; } = new List<DamageEffectSemantic>();
        public List<HealEffectSemantic> Heals { get; } = new List<HealEffectSemantic>();
        public List<BuffEffectSemantic> Buffs { get; } = new List<BuffEffectSemantic>();
        public List<DebuffEffectSemantic> Debuffs { get; } = new List<DebuffEffectSemantic>();
        public List<ControlEffectSemantic> Controls { get; } = new List<ControlEffectSemantic>();
        public List<MovementEffectSemantic> Movements { get; } = new List<MovementEffectSemantic>();
        public List<SummonEffectSemantic> Summons { get; } = new List<SummonEffectSemantic>();
        public List<SpecialEffectSemantic> Specials { get; } = new List<SpecialEffectSemantic>();
        public List<SubSpellSemantic> SubSpells { get; } = new List<SubSpellSemantic>();

        public SpellTargetType TargetTypes { get; set; }
        public SpellTargetType ZoneTargetTypes { get; set; }
        public TacticalRole Role { get; set; } = TacticalRole.Unknown;

        public bool HasCapability(SpellCapability cap) => (Capabilities & cap) != 0;
        public bool IsAttack => Damages.Any();
        public bool IsHeal => Heals.Any();
        public bool IsBuff => Buffs.Any();
        public bool IsDebuff => Debuffs.Any();
        public bool IsControl => Controls.Any();
        public bool IsMovement => Movements.Any();
        public bool IsSummon => Summons.Any();
        public bool TargetsSelf => (TargetTypes & SpellTargetType.SELF) != 0;
        public bool TargetsAllies => (TargetTypes & SpellTargetType.ALLY_ALL) != 0;
        public bool TargetsEnemies => (TargetTypes & SpellTargetType.ENEMY_ALL) != 0;
        public bool TargetsSelfOrAlly => TargetsSelf || TargetsAllies;
        public bool IsOffensive => Damages.Any() && TargetsEnemies;
        public bool IsZone => HasCapability(SpellCapability.AreaOfEffect);
        public ElementType? PrimaryElement => Damages.Count > 0 ? Damages[0].Element : (ElementType?)null;

        public int TotalAverageDamage => Damages.Sum(d => d.AverageValue) + SubSpells.Sum(s => s.Spell?.TotalAverageDamage ?? 0);
        public int TotalAverageHeal => Heals.Sum(h => h.AverageValue) + SubSpells.Sum(s => s.Spell?.TotalAverageHeal ?? 0);
        public bool HasSubSpellDamage => SubSpells.Any(s => s.Spell?.IsAttack == true);
        public bool HasSubSpellHeal => SubSpells.Any(s => s.Spell?.IsHeal == true);
    }
}
