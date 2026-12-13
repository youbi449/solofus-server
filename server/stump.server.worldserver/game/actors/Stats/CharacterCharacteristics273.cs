using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;

namespace Stump.Server.WorldServer.Game.Actors.Stats
{
    /// <summary>
    /// Builds 2.73 CharacterCharacteristicsInformations from server StatsFields.
    /// Wire format: CharacterCharacteristicsInformations.as (protocolId 4504).
    /// Stat ids: damageCalculation/tools/StatIds.as on the 2.73 client.
    /// </summary>
    internal static class CharacterCharacteristics273
    {
        const int LifePoints = 0;
        const int ActionPoints = 1;
        const int StatsPoints = 3;
        const int SpellPoints = 4;
        const int Strength = 10;
        const int Vitality = 11;
        const int Wisdom = 12;
        const int Chance = 13;
        const int Agility = 14;
        const int Intelligence = 15;
        const int AllDamagesBonus = 16;
        const int CriticalHit = 18;
        const int Range = 19;
        const int MovementPoints = 23;
        const int DamagesPercent = 25;
        const int MaxSummonedCreaturesBoost = 26;
        const int DodgePaLostProbability = 27;
        const int DodgePmLostProbability = 28;
        const int EnergyPoints = 29;
        const int WeaponDamagesPercent = 31;
        const int EarthElementResistPercent = 33;
        const int FireElementResistPercent = 34;
        const int WaterElementResistPercent = 35;
        const int AirElementResistPercent = 36;
        const int NeutralElementResistPercent = 37;
        const int CriticalMiss = 39;
        const int Weight = 40;
        const int Initiative = 44;
        const int MaxEnergyPoints = 47;
        const int MagicFind = 48;
        const int HealBonus = 49;
        const int ReflectDamage = 50;
        const int EarthElementReduction = 54;
        const int FireElementReduction = 55;
        const int WaterElementReduction = 56;
        const int AirElementReduction = 57;
        const int NeutralElementReduction = 58;
        const int PvpEarthElementResistPercent = 59;
        const int PvpFireElementResistPercent = 60;
        const int PvpWaterElementResistPercent = 61;
        const int PvpAirElementResistPercent = 62;
        const int PvpNeutralElementResistPercent = 63;
        const int PvpEarthElementReduction = 64;
        const int PvpFireElementReduction = 65;
        const int PvpWaterElementReduction = 66;
        const int PvpAirElementReduction = 67;
        const int PvpNeutralElementReduction = 68;
        const int TrapDamageBonusPercent = 69;
        const int TrapDamageBonus = 70;
        const int PermanentDamagePercent = 75;
        const int TackleEvade = 78;
        const int TackleBlock = 79;
        const int ApAttack = 82;
        const int MpAttack = 83;
        const int PushDamageBonus = 84;
        const int PushDamageReduction = 85;
        const int CriticalDamageBonus = 86;
        const int CriticalDamageReduction = 87;
        const int EarthDamageBonus = 88;
        const int FireDamageBonus = 89;
        const int WaterDamageBonus = 90;
        const int AirDamageBonus = 91;
        const int NeutralDamageBonus = 92;
        const int Shield = 96;
        const int CurLife = 97;
        const int CurPermanentDamage = 102;
        const int GlyphPower = 106;
        const int DealtDamageMultiplier = 107;
        const int RunePower = 110;
        const int DealtDamageMultiplierDistance = 120;
        const int ReceivedDamageMultiplierDistance = 121;
        const int DealtDamageMultiplierWeapon = 122;
        const int DealtDamageMultiplierSpells = 123;
        const int ReceivedDamageMultiplierMelee = 124;
        const int DealtDamageMultiplierMelee = 125;
        const int ReceivedDamageMultiplierSpells = 141;
        const int ReceivedDamageMultiplierWeapon = 142;

        public static CharacterCharacteristicsInformations Build(
            ulong experience,
            ulong experienceLevelFloor,
            ulong experienceNextLevelFloor,
            ulong experienceBonusLimit,
            ulong kamas,
            ActorExtendedAlignmentInformations alignment,
            ushort criticalHitWeapon,
            int energy,
            int maxEnergy,
            int statsPoints,
            int spellsPoints,
            StatsFields stats)
        {
            var list = new List<CharacterCharacteristic>
            {
                Value(LifePoints, HealthWithoutVitality(stats)),
                Value(CurLife, -stats.Health.DamageTaken),
                Value(CurPermanentDamage, stats.Health.PermanentDamages),
                Value(StatsPoints, statsPoints),
                Value(SpellPoints, spellsPoints),
                Value(EnergyPoints, energy),
                Value(MaxEnergyPoints, maxEnergy),
                Usable(ActionPoints, stats[PlayerFields.AP], ApUsed(stats)),
                Usable(MovementPoints, stats[PlayerFields.MP], MpUsed(stats)),
                Detailed(Initiative, stats[PlayerFields.Initiative]),
                Detailed(MagicFind, stats[PlayerFields.Prospecting]),
                Detailed(Strength, stats[PlayerFields.Strength]),
                Detailed(Vitality, stats[PlayerFields.Vitality]),
                Detailed(Wisdom, stats[PlayerFields.Wisdom]),
                Detailed(Chance, stats[PlayerFields.Chance]),
                Detailed(Agility, stats[PlayerFields.Agility]),
                Detailed(Intelligence, stats[PlayerFields.Intelligence]),
                Detailed(Range, stats[PlayerFields.Range]),
                Detailed(MaxSummonedCreaturesBoost, stats[PlayerFields.SummonLimit]),
                Detailed(ReflectDamage, stats[PlayerFields.DamageReflection]),
                Detailed(CriticalHit, stats[PlayerFields.CriticalHit]),
                Detailed(CriticalMiss, stats[PlayerFields.CriticalMiss]),
                Detailed(HealBonus, stats[PlayerFields.HealBonus]),
                Detailed(AllDamagesBonus, stats[PlayerFields.DamageBonus]),
                Detailed(WeaponDamagesPercent, stats[PlayerFields.WeaponDamageBonus]),
                Detailed(DamagesPercent, stats[PlayerFields.DamageBonusPercent]),
                Detailed(TrapDamageBonus, stats[PlayerFields.TrapBonus]),
                Detailed(TrapDamageBonusPercent, stats[PlayerFields.TrapBonusPercent]),
                Detailed(GlyphPower, stats[PlayerFields.GlyphBonusPercent]),
                Detailed(RunePower, stats[PlayerFields.RuneBonusPercent]),
                Detailed(PermanentDamagePercent, stats[PlayerFields.PermanentDamagePercent]),
                Detailed(TackleBlock, stats[PlayerFields.TackleBlock]),
                Detailed(TackleEvade, stats[PlayerFields.TackleEvade]),
                Detailed(ApAttack, stats[PlayerFields.APAttack]),
                Detailed(MpAttack, stats[PlayerFields.MPAttack]),
                Detailed(PushDamageBonus, stats[PlayerFields.PushDamageBonus]),
                Detailed(CriticalDamageBonus, stats[PlayerFields.CriticalDamageBonus]),
                Detailed(NeutralDamageBonus, stats[PlayerFields.NeutralDamageBonus]),
                Detailed(EarthDamageBonus, stats[PlayerFields.EarthDamageBonus]),
                Detailed(WaterDamageBonus, stats[PlayerFields.WaterDamageBonus]),
                Detailed(AirDamageBonus, stats[PlayerFields.AirDamageBonus]),
                Detailed(FireDamageBonus, stats[PlayerFields.FireDamageBonus]),
                Detailed(DodgePaLostProbability, stats[PlayerFields.DodgeAPProbability]),
                Detailed(DodgePmLostProbability, stats[PlayerFields.DodgeMPProbability]),
                Detailed(NeutralElementResistPercent, stats[PlayerFields.NeutralResistPercent]),
                Detailed(EarthElementResistPercent, stats[PlayerFields.EarthResistPercent]),
                Detailed(WaterElementResistPercent, stats[PlayerFields.WaterResistPercent]),
                Detailed(AirElementResistPercent, stats[PlayerFields.AirResistPercent]),
                Detailed(FireElementResistPercent, stats[PlayerFields.FireResistPercent]),
                Detailed(NeutralElementReduction, stats[PlayerFields.NeutralElementReduction]),
                Detailed(EarthElementReduction, stats[PlayerFields.EarthElementReduction]),
                Detailed(WaterElementReduction, stats[PlayerFields.WaterElementReduction]),
                Detailed(AirElementReduction, stats[PlayerFields.AirElementReduction]),
                Detailed(FireElementReduction, stats[PlayerFields.FireElementReduction]),
                Detailed(PushDamageReduction, stats[PlayerFields.PushDamageReduction]),
                Detailed(CriticalDamageReduction, stats[PlayerFields.CriticalDamageReduction]),
                Detailed(PvpNeutralElementResistPercent, stats[PlayerFields.PvpNeutralResistPercent]),
                Detailed(PvpEarthElementResistPercent, stats[PlayerFields.PvpEarthResistPercent]),
                Detailed(PvpWaterElementResistPercent, stats[PlayerFields.PvpWaterResistPercent]),
                Detailed(PvpAirElementResistPercent, stats[PlayerFields.PvpAirResistPercent]),
                Detailed(PvpFireElementResistPercent, stats[PlayerFields.PvpFireResistPercent]),
                Detailed(PvpNeutralElementReduction, stats[PlayerFields.PvpNeutralElementReduction]),
                Detailed(PvpEarthElementReduction, stats[PlayerFields.PvpEarthElementReduction]),
                Detailed(PvpWaterElementReduction, stats[PlayerFields.PvpWaterElementReduction]),
                Detailed(PvpAirElementReduction, stats[PlayerFields.PvpAirElementReduction]),
                Detailed(PvpFireElementReduction, stats[PlayerFields.PvpFireElementReduction]),
                Detailed(Weight, stats[PlayerFields.Weight]),
                Detailed(Shield, stats[PlayerFields.Shield])
            };
            list.AddRange(DamageMultipliers(stats));

            return new CharacterCharacteristicsInformations(
                experience,
                experienceLevelFloor,
                experienceNextLevelFloor,
                experienceBonusLimit,
                kamas,
                alignment,
                criticalHitWeapon,
                list.ToArray(),
                new SpellModifierMessage[0],
                0);
        }

        /// <summary>
        /// Stats the 2.73 client needs for damage preview (StatsManager + FighterDataTranslator).
        /// Skip vitality/life/AP/MP/shield/resists already sent by GameFightCharacteristics.FromMinimal.
        /// Use Value(total) so the 2.73 StatsManager stores an EntityStat.total the preview can read.
        /// </summary>
        public static CharacterCharacteristic[] BuildFightDamageStats(StatsFields stats)
        {
            if (stats == null)
                return new CharacterCharacteristic[0];

            var list = new List<CharacterCharacteristic>
            {
                Value(Strength, TotalOf(stats[PlayerFields.Strength])),
                Value(Wisdom, TotalOf(stats[PlayerFields.Wisdom])),
                Value(Chance, TotalOf(stats[PlayerFields.Chance])),
                Value(Agility, TotalOf(stats[PlayerFields.Agility])),
                Value(Intelligence, TotalOf(stats[PlayerFields.Intelligence])),
                Value(Range, TotalOf(stats[PlayerFields.Range])),
                Value(CriticalHit, TotalOf(stats[PlayerFields.CriticalHit])),
                Value(CriticalMiss, TotalOf(stats[PlayerFields.CriticalMiss])),
                Value(HealBonus, TotalOf(stats[PlayerFields.HealBonus])),
                Value(AllDamagesBonus, TotalOf(stats[PlayerFields.DamageBonus])),
                Value(WeaponDamagesPercent, TotalOf(stats[PlayerFields.WeaponDamageBonus])),
                Value(DamagesPercent, TotalOf(stats[PlayerFields.DamageBonusPercent])),
                Value(TrapDamageBonus, TotalOf(stats[PlayerFields.TrapBonus])),
                Value(TrapDamageBonusPercent, TotalOf(stats[PlayerFields.TrapBonusPercent])),
                Value(GlyphPower, TotalOf(stats[PlayerFields.GlyphBonusPercent])),
                Value(RunePower, TotalOf(stats[PlayerFields.RuneBonusPercent])),
                Value(ApAttack, TotalOf(stats[PlayerFields.APAttack])),
                Value(MpAttack, TotalOf(stats[PlayerFields.MPAttack])),
                Value(PushDamageBonus, TotalOf(stats[PlayerFields.PushDamageBonus])),
                Value(CriticalDamageBonus, TotalOf(stats[PlayerFields.CriticalDamageBonus])),
                Value(NeutralDamageBonus, TotalOf(stats[PlayerFields.NeutralDamageBonus])),
                Value(EarthDamageBonus, TotalOf(stats[PlayerFields.EarthDamageBonus])),
                Value(WaterDamageBonus, TotalOf(stats[PlayerFields.WaterDamageBonus])),
                Value(AirDamageBonus, TotalOf(stats[PlayerFields.AirDamageBonus])),
                Value(FireDamageBonus, TotalOf(stats[PlayerFields.FireDamageBonus]))
            };
            list.AddRange(DamageMultipliers(stats));
            return list.ToArray();
        }

        internal static CharacterCharacteristic[] DamageMultipliers(StatsFields stats)
        {
            return new CharacterCharacteristic[]
            {
                Value(DealtDamageMultiplier, Percent100(stats == null ? null : stats[PlayerFields.DamageMultiplicator])),
                Value(DealtDamageMultiplierMelee, Percent100(stats == null ? null : stats[PlayerFields.MeleeDamageDonePercent])),
                Value(ReceivedDamageMultiplierMelee, Percent100(stats == null ? null : stats[PlayerFields.MeleeDamageReceivedPercent])),
                Value(DealtDamageMultiplierDistance, Percent100(stats == null ? null : stats[PlayerFields.RangedDamageDonePercent])),
                Value(ReceivedDamageMultiplierDistance, Percent100(stats == null ? null : stats[PlayerFields.RangedDamageReceivedPercent])),
                Value(DealtDamageMultiplierWeapon, Percent100(stats == null ? null : stats[PlayerFields.WeaponDamageDonePercent])),
                Value(ReceivedDamageMultiplierWeapon, Percent100(stats == null ? null : stats[PlayerFields.WeaponDamageReceivedPercent])),
                Value(DealtDamageMultiplierSpells, Percent100(stats == null ? null : stats[PlayerFields.SpellDamageDonePercent])),
                Value(ReceivedDamageMultiplierSpells, Percent100(stats == null ? null : stats[PlayerFields.SpellDamageReceivedPercent]))
            };
        }

        static int TotalOf(StatsData data)
        {
            return data == null ? 0 : data.Total;
        }

        static int Percent100(StatsData data)
        {
            return 100 + TotalOf(data);
        }

        static int HealthWithoutVitality(StatsFields stats)
        {
            var health = stats.Health;
            return health.Base + health.Equiped + health.Given + health.Context + health.Additional;
        }

        static uint ApUsed(StatsFields stats)
        {
            var ap = stats[PlayerFields.AP] as StatsAP;
            return ap == null ? 0u : (uint)Math.Max(0, (int)ap.Used);
        }

        static uint MpUsed(StatsFields stats)
        {
            var mp = stats[PlayerFields.MP] as StatsMP;
            return mp == null ? 0u : (uint)Math.Max(0, (int)mp.Used);
        }

        static CharacterCharacteristicValue Value(int id, int total)
        {
            return new CharacterCharacteristicValue(id, total);
        }

        static CharacterCharacteristicDetailed Detailed(int id, StatsData data)
        {
            if (data == null)
                return new CharacterCharacteristicDetailed(id, 0, 0, 0, 0, 0);
            CharacterBaseCharacteristic c = data;
            return new CharacterCharacteristicDetailed(id, c.@base, c.Additionnal, c.ObjectsAndMountBonus, c.AlignGiftBonus, c.ContextModif);
        }

        static CharacterUsableCharacteristicDetailed Usable(int id, StatsData data, uint used)
        {
            if (data == null)
                return new CharacterUsableCharacteristicDetailed(id, 0, 0, 0, 0, 0, used);
            CharacterBaseCharacteristic c = data;
            // 2.73 HUD / canCastThisSpell use totalValue = base+bonuses+context (they do not subtract used).
            var remainingContext = c.ContextModif - (int)used;
            return new CharacterUsableCharacteristicDetailed(id, c.@base, c.Additionnal, c.ObjectsAndMountBonus, c.AlignGiftBonus, remainingContext, used);
        }
    }
}
