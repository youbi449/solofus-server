namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameFightCharacteristics
    {
        public const short Id = 714;
        public virtual short TypeId
        {
            get { return Id; }
        }

        const int LifePoints = 0;
        const int Level = 5;
        const int ActionPoints = 1;
        const int MovementPoints = 23;
        const int Initiative = 44;
        const int DodgePaLostProbability = 27;
        const int DodgePmLostProbability = 28;
        const int EarthElementResistPercent = 33;
        const int FireElementResistPercent = 34;
        const int WaterElementResistPercent = 35;
        const int AirElementResistPercent = 36;
        const int NeutralElementResistPercent = 37;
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
        const int PermanentDamagePercent = 75;
        const int TackleEvade = 78;
        const int TackleBlock = 79;
        const int PushDamageReduction = 85;
        const int CriticalDamageReduction = 87;
        const int Shield = 96;
        const int CurLife = 97;
        const int DealtDamageMultiplier = 107;
        const int DealtDamageMultiplierDistance = 120;
        const int ReceivedDamageMultiplierDistance = 121;
        const int DealtDamageMultiplierWeapon = 122;
        const int DealtDamageMultiplierSpells = 123;
        const int ReceivedDamageMultiplierMelee = 124;
        const int DealtDamageMultiplierMelee = 125;
        const int ReceivedDamageMultiplierSpells = 141;
        const int ReceivedDamageMultiplierWeapon = 142;

        public CharacterCharacteristics Characteristics { get; set; }
        public double Summoner { get; set; }
        public bool Summoned { get; set; }
        public sbyte InvisibilityState { get; set; }

        public GameFightCharacteristics(CharacterCharacteristics characteristics, double summoner, bool summoned, sbyte invisibilityState)
        {
            Characteristics = characteristics ?? new CharacterCharacteristics();
            Summoner = summoner;
            Summoned = summoned;
            InvisibilityState = invisibilityState;
        }

        public GameFightCharacteristics()
        {
            Characteristics = new CharacterCharacteristics();
        }

        public static GameFightCharacteristics FromMinimal(GameFightMinimalStats stats)
        {
            if (stats == null)
                return new GameFightCharacteristics();

            var list = new List<CharacterCharacteristic>
            {
                Value(LifePoints, (int)stats.MaxLifePoints),
                Value(CurLife, (int)stats.LifePoints - (int)stats.MaxLifePoints),
                Value(Shield, (int)stats.ShieldPoints),
                Value(PermanentDamagePercent, (int)stats.PermanentDamagePercent),
                Usable(ActionPoints, stats.ActionPoints, stats.MaxActionPoints),
                Usable(MovementPoints, stats.MovementPoints, stats.MaxMovementPoints),
                Value(NeutralElementResistPercent, stats.NeutralElementResistPercent),
                Value(EarthElementResistPercent, stats.EarthElementResistPercent),
                Value(WaterElementResistPercent, stats.WaterElementResistPercent),
                Value(AirElementResistPercent, stats.AirElementResistPercent),
                Value(FireElementResistPercent, stats.FireElementResistPercent),
                Value(NeutralElementReduction, stats.NeutralElementReduction),
                Value(EarthElementReduction, stats.EarthElementReduction),
                Value(WaterElementReduction, stats.WaterElementReduction),
                Value(AirElementReduction, stats.AirElementReduction),
                Value(FireElementReduction, stats.FireElementReduction),
                Value(CriticalDamageReduction, stats.CriticalDamageFixedResist),
                Value(PushDamageReduction, stats.PushDamageFixedResist),
                Value(PvpNeutralElementResistPercent, stats.PvpNeutralElementResistPercent),
                Value(PvpEarthElementResistPercent, stats.PvpEarthElementResistPercent),
                Value(PvpWaterElementResistPercent, stats.PvpWaterElementResistPercent),
                Value(PvpAirElementResistPercent, stats.PvpAirElementResistPercent),
                Value(PvpFireElementResistPercent, stats.PvpFireElementResistPercent),
                Value(PvpNeutralElementReduction, stats.PvpNeutralElementReduction),
                Value(PvpEarthElementReduction, stats.PvpEarthElementReduction),
                Value(PvpWaterElementReduction, stats.PvpWaterElementReduction),
                Value(PvpAirElementReduction, stats.PvpAirElementReduction),
                Value(PvpFireElementReduction, stats.PvpFireElementReduction),
                Value(DodgePaLostProbability, stats.DodgePALostProbability),
                Value(DodgePmLostProbability, stats.DodgePMLostProbability),
                Value(TackleBlock, stats.TackleBlock),
                Value(TackleEvade, stats.TackleEvade),
                Value(ReceivedDamageMultiplierMelee, PercentOrHundred(stats.MeleeDamageReceivedPercent)),
                Value(ReceivedDamageMultiplierDistance, PercentOrHundred(stats.RangedDamageReceivedPercent)),
                Value(ReceivedDamageMultiplierWeapon, PercentOrHundred(stats.WeaponDamageReceivedPercent)),
                Value(ReceivedDamageMultiplierSpells, PercentOrHundred(stats.SpellDamageReceivedPercent)),
                Value(DealtDamageMultiplier, 100),
                Value(DealtDamageMultiplierMelee, 100),
                Value(DealtDamageMultiplierDistance, 100),
                Value(DealtDamageMultiplierWeapon, 100),
                Value(DealtDamageMultiplierSpells, 100)
            };

            var prep = stats as GameFightMinimalStatsPreparation;
            if (prep != null)
                list.Add(Value(Initiative, (int)prep.Initiative));

            if (stats.FighterLevel > 0)
                list.Add(Value(Level, stats.FighterLevel));

            if (stats.AdditionalCharacteristics != null)
            {
                for (var i = 0; i < stats.AdditionalCharacteristics.Length; i++)
                {
                    if (stats.AdditionalCharacteristics[i] != null)
                        list.Add(stats.AdditionalCharacteristics[i]);
                }
            }

            return new GameFightCharacteristics(
                new CharacterCharacteristics(list.ToArray()),
                stats.Summoner,
                stats.Summoned,
                stats.InvisibilityState);
        }

        /// <summary>
        /// Inverse de FromMinimal : relit vie, PA, PM, bouclier et résistances depuis la liste de caractéristiques
        /// envoyée au client 2.73 (utilisé par les clients qui décodent ces messages).
        /// </summary>
        public GameFightMinimalStats ToMinimal()
        {
            var stats = new GameFightMinimalStats
            {
                Summoner = Summoner,
                Summoned = Summoned,
                InvisibilityState = InvisibilityState,
            };

            var totals = new Dictionary<int, int>();
            var maxima = new Dictionary<int, int>();
            foreach (var characteristic in Characteristics != null && Characteristics.Characteristics != null
                         ? Characteristics.Characteristics
                         : new CharacterCharacteristic[0])
            {
                if (characteristic == null)
                    continue;

                var usable = characteristic as CharacterUsableCharacteristicDetailed;
                var detailed = characteristic as CharacterCharacteristicDetailed;
                var value = characteristic as CharacterCharacteristicValue;
                if (usable != null)
                {
                    var current = usable.Base + usable.Additional + usable.ObjectsAndMountBonus + usable.AlignGiftBonus + usable.ContextModif;
                    totals[characteristic.CharacteristicId] = current;
                    maxima[characteristic.CharacteristicId] = current + (int)usable.Used;
                }
                else if (detailed != null)
                {
                    totals[characteristic.CharacteristicId] =
                        detailed.Base + detailed.Additional + detailed.ObjectsAndMountBonus + detailed.AlignGiftBonus + detailed.ContextModif;
                }
                else if (value != null)
                    totals[characteristic.CharacteristicId] = value.Total;
            }

            Func<int, int> get = id => { int v; return totals.TryGetValue(id, out v) ? v : 0; };
            Func<int, int> getMax = id => { int v; return maxima.TryGetValue(id, out v) ? v : get(id); };

            stats.MaxLifePoints = (uint)Math.Max(0, get(LifePoints));
            stats.BaseMaxLifePoints = stats.MaxLifePoints;
            stats.LifePoints = (uint)Math.Max(0, get(LifePoints) + get(CurLife));
            stats.ShieldPoints = (uint)Math.Max(0, get(Shield));
            stats.PermanentDamagePercent = (uint)Math.Max(0, get(PermanentDamagePercent));
            stats.ActionPoints = (short)get(ActionPoints);
            stats.MaxActionPoints = (short)getMax(ActionPoints);
            stats.MovementPoints = (short)get(MovementPoints);
            stats.MaxMovementPoints = (short)getMax(MovementPoints);
            stats.NeutralElementResistPercent = (short)get(NeutralElementResistPercent);
            stats.EarthElementResistPercent = (short)get(EarthElementResistPercent);
            stats.WaterElementResistPercent = (short)get(WaterElementResistPercent);
            stats.AirElementResistPercent = (short)get(AirElementResistPercent);
            stats.FireElementResistPercent = (short)get(FireElementResistPercent);
            stats.NeutralElementReduction = (short)get(NeutralElementReduction);
            stats.EarthElementReduction = (short)get(EarthElementReduction);
            stats.WaterElementReduction = (short)get(WaterElementReduction);
            stats.AirElementReduction = (short)get(AirElementReduction);
            stats.FireElementReduction = (short)get(FireElementReduction);
            stats.DodgePALostProbability = (ushort)Math.Max(0, get(DodgePaLostProbability));
            stats.DodgePMLostProbability = (ushort)Math.Max(0, get(DodgePmLostProbability));
            stats.TackleBlock = (short)get(TackleBlock);
            stats.TackleEvade = (short)get(TackleEvade);
            stats.FighterLevel = get(Level);
            return stats;
        }

        public virtual void Serialize(IDataWriter writer)
        {
            Characteristics.Serialize(writer);
            writer.WriteDouble(Summoner);
            writer.WriteBoolean(Summoned);
            writer.WriteSByte(InvisibilityState);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Characteristics = new CharacterCharacteristics();
            Characteristics.Deserialize(reader);
            Summoner = reader.ReadDouble();
            Summoned = reader.ReadBoolean();
            InvisibilityState = reader.ReadSByte();
        }

        static CharacterCharacteristicValue Value(int id, int total)
        {
            return new CharacterCharacteristicValue(id, total);
        }

        static int PercentOrHundred(int value)
        {
            return value == 0 ? 100 : value;
        }

        static CharacterUsableCharacteristicDetailed Usable(int id, short current, short max)
        {
            var used = (uint)Math.Max(0, max - current);
            // 2.73 HUD / canCastThisSpell use totalValue = base+bonuses+context (they do not subtract used).
            return new CharacterUsableCharacteristicDetailed(id, current, 0, 0, 0, 0, used);
        }
    }
}
