using System;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    [Flags]
    public enum SpellCapability : ulong
    {
        None = 0,

        DealsDamage = 1UL << 0,
        StealsHp = 1UL << 1,
        DealsDamageFire = 1UL << 2,
        DealsDamageWater = 1UL << 3,
        DealsDamageEarth = 1UL << 4,
        DealsDamageAir = 1UL << 5,
        DealsDamageNeutral = 1UL << 6,

        HealsHp = 1UL << 7,
        RestoresHpPercent = 1UL << 8,

        BuffsAp = 1UL << 9,
        BuffsMp = 1UL << 10,
        BuffsRange = 1UL << 11,
        BuffsDamage = 1UL << 12,
        BuffsCritical = 1UL << 13,
        BuffsResistance = 1UL << 14,
        BuffsShield = 1UL << 15,
        BuffsVitality = 1UL << 16,
        BuffsStrength = 1UL << 17,
        BuffsAgility = 1UL << 18,
        BuffsIntelligence = 1UL << 19,
        BuffsChance = 1UL << 20,
        BuffsWisdom = 1UL << 21,

        DebuffsAp = 1UL << 22,
        DebuffsMp = 1UL << 23,
        DebuffsRange = 1UL << 24,
        DebuffsDamage = 1UL << 25,
        DebuffsResistance = 1UL << 26,

        StealsAp = 1UL << 27,
        StealsMp = 1UL << 28,
        SkipsTurn = 1UL << 29,
        Kills = 1UL << 30,
        ReflectsSpell = 1UL << 31,
        Dispels = 1UL << 32,
        RevealsInvisible = 1UL << 33,

        Teleports = 1UL << 34,
        Pushes = 1UL << 35,
        Pulls = 1UL << 36,
        Attracts = 1UL << 37,
        Repels = 1UL << 38,
        SwitchesPosition = 1UL << 39,
        Carries = 1UL << 40,
        Throws = 1UL << 41,

        SummonsCreature = 1UL << 42,
        CreatesDouble = 1UL << 43,
        PlacesGlyph = 1UL << 44,
        PlacesTrap = 1UL << 45,

        AreaOfEffect = 1UL << 46,
        LinearAoE = 1UL << 47,
        DiagonalAoE = 1UL << 48,
        CrossAoE = 1UL << 49,

        Invisibility = 1UL << 50,
        TriggerBuff = 1UL << 51,
        CastAnotherSpell = 1UL << 52,
        Erosion = 1UL << 53,
        Revive = 1UL << 54,

        AppliesTelefrag = 1UL << 55,
        ConsumesTelefrag = 1UL << 56,
        AppliesState = 1UL << 57,
    }
}
