using System;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public enum EffectCategory
    {
        None = 0,

        Damage, DamagePercent, DamagePerHPLost, DamagePerAP, DamageRemainingMP, DamageFixed, DamagePunishment,

        Heal, HealPercent, HealPerDamage, HealOrMultiply,

        StealHP, StealAP, StealMP, StealRange, StealStats,

        BuffAP, BuffMP, BuffRange, BuffDamage, BuffDamagePercent,
        BuffCritical, BuffCriticalDamage,
        BuffShield, BuffResistance, BuffVitality, BuffVitalityPercent,
        BuffStrength, BuffAgility, BuffIntelligence, BuffChance, BuffWisdom,
        BuffHealBonus, BuffProspecting, BuffInitiative, BuffLock, BuffDodge,
        BuffPushDamage, BuffReflectDamage, BuffSummonLimit,
        BuffPhysicalDamage, BuffMagicalDamage, BuffGlobalDamageReduction,
        BuffSpellReflection, BuffInvisibility,

        DebuffAP, DebuffMP, DebuffRange, DebuffDamage, DebuffDamagePercent, DebuffCritical,
        DebuffResistance, DebuffVitality, DebuffStrength, DebuffAgility, DebuffIntelligence,
        DebuffChance, DebuffWisdom, DebuffHealBonus, DebuffProspecting, DebuffInitiative,
        DebuffLock, DebuffDodge, DebuffPushDamage, DebuffPhysicalDamageReduction, DebuffMagicalDamageReduction,

        Teleport, Push, Pull, Attract, Repel, SwitchPosition, Carry, Throw, Advance, Retreat,

        SkipTurn, Kill, Dispel, RevealInvisible, Erosion,

        SummonCreature, SummonDouble, SummonStatic, SummonBomb, SummonTurret, SummonClone, SummonImage, SummonLivingChest,

        Glyph, Trap, Rune, Portal,

        TriggerBuff, CastAnotherSpell, Revive, DamageIntercept, Rollback,
        SpellModifier, Appearance, Technical, DisableState, RandomModifier, TakeControl, ClassResource,

        AddState, RemoveState, AddHealth, AddEnergy, AddHealthPercent,

        TelefragSetup, TelefragActivation,
    }
}
