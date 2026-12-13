using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Estimates the damage a spell will actually deal by scaling the raw D2O
    /// values with the caster's stats and the target's resistances. Mirrors
    /// FightActor.CalculateDamageBonuses and CalculateDamageResistance so the
    /// planner ranks spells on real output instead of static spell data,
    /// which structurally overvalues cheap low-level spells.
    /// </summary>
    public static class AdventurerDamageEstimator
    {
        public static int Estimate(
            SpellSemantic semantic,
            FightActor caster,
            FightActor target,
            int additionalDamageBonusPercent = 0)
        {
            if (semantic == null)
                return 0;

            if (caster?.Stats == null || semantic.Damages.Count == 0)
                return semantic.TotalAverageDamage;

            var total = 0d;
            foreach (var effect in semantic.Damages)
            {
                if (effect == null || effect.AverageValue <= 0)
                    continue;

                // Conditional damages (per AP used, %HP lost, ...) cannot be
                // statically scaled; keep their raw average like before.
                if (effect.IsPercent)
                {
                    if (caster == null)
                    {
                        total += effect.AverageValue;
                        continue;
                    }

                    var percentElement = effect.IsBestElement
                        ? BestElementFor(caster.Stats)
                        : effect.Element;
                    var percentDamage = Math.Floor(caster.LifePoints * effect.AverageValue / 100d);
                    if (target?.Team?.Fight != null && target.Stats != null)
                        percentDamage = ApplyTargetResistances(percentDamage, percentElement, target);

                    total += Math.Max(0d, percentDamage);
                    continue;
                }

                if (effect.IsPerHPLost || effect.IsPerAP || effect.IsRemainingMP)
                {
                    total += effect.AverageValue;
                    continue;
                }

                var element = effect.IsBestElement
                    ? BestElementFor(caster.Stats)
                    : effect.Element;
                var scaled = ScaleWithCasterStats(
                    effect.AverageValue,
                    element,
                    caster.Stats,
                    additionalDamageBonusPercent);
                if (target?.Team?.Fight != null && target.Stats != null)
                    scaled = ApplyTargetResistances(scaled, element, target);

                total += Math.Max(0d, scaled);
            }

            // Sub-spells keep their raw estimate: their effects resolve at
            // cast time with their own semantics.
            foreach (var subSpell in semantic.SubSpells)
                total += subSpell?.Spell?.TotalAverageDamage ?? 0;

            return (int)Math.Round(total);
        }

        private static ElementType BestElementFor(StatsFields stats)
        {
            var bestElement = ElementType.Earth;
            var bestValue = stats.GetTotal(PlayerFields.Strength);
            var fire = stats.GetTotal(PlayerFields.Intelligence);
            if (fire > bestValue)
            {
                bestValue = fire;
                bestElement = ElementType.Fire;
            }

            var water = stats.GetTotal(PlayerFields.Chance);
            if (water > bestValue)
            {
                bestValue = water;
                bestElement = ElementType.Water;
            }

            var air = stats.GetTotal(PlayerFields.Agility);
            if (air > bestValue)
                bestElement = ElementType.Air;

            return bestElement;
        }

        public static double ScaleWithCasterStats(
            int baseDamage,
            ElementType element,
            StatsFields stats,
            int additionalDamageBonusPercent = 0)
        {
            // GetTotal tolerates missing fields (the indexer returns null).
            var stat = 0;
            var physMgkBonus = 0;
            var elementBonus = 0;
            switch (element)
            {
                case ElementType.Neutral:
                    stat = stats.GetTotal(PlayerFields.Strength);
                    physMgkBonus = stats.GetTotal(PlayerFields.PhysicalDamage);
                    elementBonus = stats.GetTotal(PlayerFields.NeutralDamageBonus);
                    break;
                case ElementType.Earth:
                    stat = stats.GetTotal(PlayerFields.Strength);
                    physMgkBonus = stats.GetTotal(PlayerFields.PhysicalDamage);
                    elementBonus = stats.GetTotal(PlayerFields.EarthDamageBonus);
                    break;
                case ElementType.Air:
                    stat = stats.GetTotal(PlayerFields.Agility);
                    physMgkBonus = stats.GetTotal(PlayerFields.MagicDamage);
                    elementBonus = stats.GetTotal(PlayerFields.AirDamageBonus);
                    break;
                case ElementType.Water:
                    stat = stats.GetTotal(PlayerFields.Chance);
                    physMgkBonus = stats.GetTotal(PlayerFields.MagicDamage);
                    elementBonus = stats.GetTotal(PlayerFields.WaterDamageBonus);
                    break;
                case ElementType.Fire:
                    stat = stats.GetTotal(PlayerFields.Intelligence);
                    physMgkBonus = stats.GetTotal(PlayerFields.MagicDamage);
                    elementBonus = stats.GetTotal(PlayerFields.FireDamageBonus);
                    break;
            }

            // Same shape as FightActor.CalculateDamageBonuses for a
            // non-critical spell hit; weapon/melee/ranged percent bonuses are
            // skipped on purpose because the final cast cell is not known at
            // planning time.
            var bonusPercent = Math.Max(0, stats.GetTotal(PlayerFields.DamageBonusPercent))
                + Math.Max(0, stats.GetTotal(PlayerFields.SpellDamageBonus))
                + Math.Max(0, additionalDamageBonusPercent);
            var flatBonus = stats.GetTotal(PlayerFields.DamageBonus) + physMgkBonus + elementBonus;
            var multiplicator = stats.GetTotal(PlayerFields.DamageMultiplicator);
            var spellDonePercent = stats.GetTotal(PlayerFields.SpellDamageDonePercent);

            var scaled = (baseDamage * (100 + stat + bonusPercent) / 100d + flatBonus)
                * ((100 + multiplicator) / 100d);
            if (spellDonePercent != 0)
                scaled *= 1 + spellDonePercent / 100d;

            return scaled;
        }

        private static double ApplyTargetResistances(double damage, ElementType element, FightActor target)
        {
            var school = ToSchool(element);
            var percentResistance = Math.Min(
                target.CalculateTotalResistances(school, true, false),
                StatsFields.ResistanceLimit);
            var fixResistance = Math.Min(
                target.CalculateTotalResistances(school, false, false),
                StatsFields.ResistanceLimit);

            return (1 - percentResistance / 100d) * Math.Max(0d, damage - fixResistance);
        }

        private static EffectSchoolEnum ToSchool(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return EffectSchoolEnum.Fire;
                case ElementType.Water:
                    return EffectSchoolEnum.Water;
                case ElementType.Earth:
                    return EffectSchoolEnum.Earth;
                case ElementType.Air:
                    return EffectSchoolEnum.Air;
                default:
                    return EffectSchoolEnum.Neutral;
            }
        }
    }
}
