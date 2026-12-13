using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Spells
{
    /// <summary>
    /// Converts spell effects into damage-equivalent values so the AI can compare
    /// Buff/Curse effects against raw damage on a common scale.
    /// All methods return a positive value = "how much equivalent damage this effect produces
    /// in favour of the casting side" (before isFriend sign-flip, which is done in CumulEffects).
    /// </summary>
    public static class EffectValueEstimator
    {
        // -----------------------------------------------------------------------
        // Constants
        // -----------------------------------------------------------------------

        /// <summary>
        /// Equivalent damage value of 1 MP (industry heuristic: ~12 neutral damage).
        /// </summary>
        private const double MpDamageEquivalent = 12.0;

        /// <summary>
        /// Max duration factor capped at 5 turns (beyond that the fight is likely over).
        /// </summary>
        private const int MaxDurationFactor = 5;

        // -----------------------------------------------------------------------
        // Public API
        // -----------------------------------------------------------------------

        /// <summary>
        /// Estimates the equivalent-damage value of a Buff effect cast by <paramref name="caster"/>
        /// on <paramref name="target"/>.
        /// </summary>
        public static double EstimateBuffValue(EffectDice effect, Spell spell,
            AIFighter caster, FightActor target, bool isFriendTarget)
        {
            var durationFactor = DurationFactor(effect);
            var effectId = effect.EffectId;

            // ---- AP / MP gain (AddAP, RegainAP, AddMP) ----
            if (effectId == EffectsEnum.Effect_AddAP_111 ||
                effectId == EffectsEnum.Effect_RegainAP)
            {
                var gainedAP = AvgValue(effect);
                return gainedAP * (AvgDamagePerAP(caster) ?? caster.Level * 0.5) * durationFactor;
            }

            if (effectId == EffectsEnum.Effect_AddMP ||
                effectId == EffectsEnum.Effect_AddMP_128)
            {
                var gainedMP = AvgValue(effect);
                return gainedMP * MpDamageEquivalent * durationFactor;
            }

            // ---- Shield (AddShield, AddShieldLevelPercent) ----
            if (effectId == EffectsEnum.Effect_AddShield)
            {
                return AvgValue(effect) * durationFactor;
            }

            if (effectId == EffectsEnum.Effect_AddShieldLevelPercent)
            {
                // DiceNum% of target level
                return (AvgValue(effect) / 100.0) * target.Level * durationFactor;
            }

            // ---- Elemental / damage stat buffs ----
            if (IsStatBuff(effectId, out var playerField))
            {
                var statGain = AvgValue(effect);
                var baseDmg = EstimateBaseDamage(caster);
                var currentStat = caster.Stats.GetTotal(playerField);
                // Additive % contribution: Δdmg ≈ baseDmg × statGain / (100 + currentStat)
                return baseDmg * (statGain / Math.Max(1.0, 100.0 + currentStat)) * durationFactor;
            }

            // ---- DamageBonus flat ----
            if (effectId == EffectsEnum.Effect_AddDamageBonus ||
                effectId == EffectsEnum.Effect_AddDamageBonus_121)
            {
                var avgCastsPerTurn = EstimateAvgCastsPerTurn(caster);
                return AvgValue(effect) * avgCastsPerTurn * durationFactor;
            }

            // ---- DamageBonusPercent ----
            if (effectId == EffectsEnum.Effect_AddDamageBonusPercent ||
                effectId == EffectsEnum.Effect_IncreaseDamage_138)
            {
                var baseDmg = EstimateBaseDamage(caster);
                return baseDmg * (AvgValue(effect) / 100.0) * durationFactor;
            }

            // ---- Elemental-specific flat damage bonus (Fire, Air, Water, Earth, Neutral) ----
            if (effectId == EffectsEnum.Effect_AddFireDamageBonus ||
                effectId == EffectsEnum.Effect_AddAirDamageBonus ||
                effectId == EffectsEnum.Effect_AddWaterDamageBonus ||
                effectId == EffectsEnum.Effect_AddEarthDamageBonus ||
                effectId == EffectsEnum.Effect_AddNeutralDamageBonus)
            {
                var avgCastsPerTurn = EstimateAvgCastsPerTurn(caster);
                return AvgValue(effect) * avgCastsPerTurn * durationFactor;
            }

            // ---- Physical / Magic damage flat bonus ----
            if (effectId == EffectsEnum.Effect_AddPhysicalDamage_137 ||
                effectId == EffectsEnum.Effect_AddPhysicalDamage_142)
            {
                var avgCastsPerTurn = EstimateAvgCastsPerTurn(caster);
                return AvgValue(effect) * avgCastsPerTurn * durationFactor;
            }

            // ---- HealBonus ----
            if (effectId == EffectsEnum.Effect_AddHealBonus)
            {
                // Value in terms of "healed HP per turn" contribution
                var avgHealPerTurn = EstimateAvgHealPerTurn(caster);
                return avgHealPerTurn * (AvgValue(effect) / 100.0) * durationFactor;
            }

            // ---- Resistances (AddXxxResistPercent, AddXxxElementReduction) ----
            if (IsResistanceBuff(effectId))
            {
                var avgIncomingDmg = EstimateAvgIncomingDamage(caster, target);
                return avgIncomingDmg * (AvgValue(effect) / 100.0) * durationFactor;
            }

            // ---- Global damage reduction ----
            if (effectId == EffectsEnum.Effect_AddGlobalDamageReduction ||
                effectId == EffectsEnum.Effect_AddGlobalDamageReduction_105)
            {
                var avgIncomingDmg = EstimateAvgIncomingDamage(caster, target);
                // Flat reduction: assume it applies for durationFactor turns
                return AvgValue(effect) * durationFactor;
            }

            // ---- Armor damage reduction ----
            if (effectId == EffectsEnum.Effect_AddArmorDamageReduction)
            {
                return AvgValue(effect) * durationFactor;
            }

            // Fallback: minimal heuristic proportional to caster level
            return caster.Level * 0.5 * durationFactor;
        }

        /// <summary>
        /// Estimates the equivalent-damage value of a Curse effect cast by <paramref name="caster"/>
        /// on <paramref name="target"/>.
        /// </summary>
        public static double EstimateCurseValue(EffectDice effect, Spell spell,
            AIFighter caster, FightActor target, bool isFriendTarget)
        {
            var durationFactor = DurationFactor(effect);
            var effectId = effect.EffectId;

            // ---- AP steal / sub ----
            if (effectId == EffectsEnum.Effect_StealAP_84 ||
                effectId == EffectsEnum.Effect_StealAP_440)
            {
                // Stolen AP hurts enemy AND benefits self
                var drainedAP = AvgValue(effect);
                var enemyDmgPerAP = AvgDamagePerAP(target as AIFighter) ?? caster.Level * 0.5;
                return drainedAP * (enemyDmgPerAP + (AvgDamagePerAP(caster) ?? caster.Level * 0.5)) * durationFactor;
            }

            if (effectId == EffectsEnum.Effect_SubAP ||
                effectId == EffectsEnum.Effect_SubAP_Roll ||
                effectId == EffectsEnum.Effect_LostAP ||
                effectId == EffectsEnum.Effect_LosingAP)
            {
                var drainedAP = AvgValue(effect);
                var enemyDmgPerAP = AvgDamagePerAP(target as AIFighter) ?? caster.Level * 0.5;
                return drainedAP * enemyDmgPerAP * durationFactor;
            }

            // ---- MP steal / sub ----
            if (effectId == EffectsEnum.Effect_StealMP_77 ||
                effectId == EffectsEnum.Effect_StealMP_441)
            {
                var drainedMP = AvgValue(effect);
                return drainedMP * MpDamageEquivalent * 2.0 * durationFactor; // steal = remove + gain
            }

            if (effectId == EffectsEnum.Effect_SubMP ||
                effectId == EffectsEnum.Effect_SubMP_Roll ||
                effectId == EffectsEnum.Effect_LostMP ||
                effectId == EffectsEnum.Effect_LosingMP)
            {
                var drainedMP = AvgValue(effect);
                return drainedMP * MpDamageEquivalent * durationFactor;
            }

            // ---- Skip turn ----
            if (effectId == EffectsEnum.Effect_SkipTurn ||
                effectId == EffectsEnum.Effect_SkipTurn_1031)
            {
                // Already partially handled in SpellSelector — but we replace with a tighter formula:
                // losing a full turn ≈ enemy.AP × avgDmgPerAP
                var enemyDmgPerAP = AvgDamagePerAP(target as AIFighter) ?? caster.Level * 0.5;
                return target.AP * enemyDmgPerAP;
            }

            // ---- Stat debuffs (SubStrength, SubIntelligence, SubChance, SubAgility...) ----
            if (IsStatDebuff(effectId, out var playerField))
            {
                var statLost = AvgValue(effect);
                var targetBaseDmg = EstimateBaseDamageOf(target);
                var currentStat = target.Stats.GetTotal(playerField);
                return targetBaseDmg * (statLost / Math.Max(1.0, 100.0 + currentStat)) * durationFactor;
            }

            // ---- DamageBonusPercent sub ----
            if (effectId == EffectsEnum.Effect_SubDamageBonusPercent)
            {
                var targetBaseDmg = EstimateBaseDamageOf(target);
                return targetBaseDmg * (AvgValue(effect) / 100.0) * durationFactor;
            }

            // ---- Resistance debuffs (SubXxxResistPercent, SubXxxElementReduction) ----
            if (IsResistanceDebuff(effectId))
            {
                var casterDmgPerTurn = EstimateAvgDamagePerTurn(caster);
                return casterDmgPerTurn * (AvgValue(effect) / 100.0) * durationFactor;
            }

            // ---- Erosion ----
            if (effectId == EffectsEnum.Effect_AddErosion)
            {
                // Erosion reduces max HP — value proportional to max HP loss
                return target.MaxLifePoints * (AvgValue(effect) / 100.0) * 0.1; // 10% weight: not immediate
            }

            // Fallback heuristic
            return target.Level * 0.5 * durationFactor;
        }

        // -----------------------------------------------------------------------
        // Helpers — Duration
        // -----------------------------------------------------------------------

        private static double DurationFactor(EffectDice effect)
        {
            if (effect.Duration <= 0)
                return 1.0;
            return Math.Min(effect.Duration, MaxDurationFactor);
        }

        // -----------------------------------------------------------------------
        // Helpers — Effect value extraction
        // -----------------------------------------------------------------------

        private static double AvgValue(EffectDice effect)
        {
            var lo = Math.Min(effect.DiceNum, effect.DiceFace);
            var hi = Math.Max(effect.DiceNum, effect.DiceFace);
            if (hi == 0) return lo; // fixed value
            return (lo + hi) / 2.0;
        }

        // -----------------------------------------------------------------------
        // Helpers — Fighter combat estimates
        // -----------------------------------------------------------------------

        /// <summary>
        /// Average damage output per AP for the given fighter, scanning all their spells.
        /// Returns null when the fighter has no damage spells (callers must handle null).
        /// </summary>
        private static double? AvgDamagePerAP(AIFighter fighter)
        {
            if (fighter == null) return null;

            double best = 0;
            foreach (var spell in fighter.Spells.Values)
            {
                var apCost = spell.CurrentSpellLevel.ApCost;
                if (apCost <= 0) continue;

                var cats = SpellIdentifier.GetSpellCategories(spell);
                if ((cats & SpellCategory.Damages) == 0) continue;

                // Quick estimate from raw DiceNum/DiceFace (no stat bonus — we want a ratio, not absolute)
                double spellAvgDmg = 0;
                foreach (var eff in spell.CurrentSpellLevel.Effects)
                {
                    var ec = SpellIdentifier.GetEffectCategories(eff);
                    if ((ec & SpellCategory.Damages) == 0) continue;
                    spellAvgDmg += AvgValue(eff);
                }

                var dmgPerAP = spellAvgDmg / apCost;
                if (dmgPerAP > best) best = dmgPerAP;
            }

            return best > 0 ? (double?)best : null;
        }

        /// <summary>Overload for non-AI fighters — falls back to level-based estimate.</summary>
        private static double AvgDamagePerAP(FightActor fighter)
        {
            if (fighter is AIFighter ai)
                return AvgDamagePerAP(ai) ?? fighter.Level * 0.5;
            return fighter.Level * 0.5;
        }

        /// <summary>
        /// Rough estimate: sum of average damage of the single best damage spell ×
        /// how many times it can be cast per turn.
        /// </summary>
        private static double EstimateBaseDamage(AIFighter fighter)
        {
            double best = 0;
            foreach (var spell in fighter.Spells.Values)
            {
                var cats = SpellIdentifier.GetSpellCategories(spell);
                if ((cats & SpellCategory.Damages) == 0) continue;

                double spellAvgDmg = 0;
                foreach (var eff in spell.CurrentSpellLevel.Effects)
                {
                    var ec = SpellIdentifier.GetEffectCategories(eff);
                    if ((ec & SpellCategory.Damages) == 0) continue;
                    spellAvgDmg += AvgValue(eff);
                }

                if (spellAvgDmg > best) best = spellAvgDmg;
            }

            return best > 0 ? best : fighter.Level * 5.0;
        }

        private static double EstimateBaseDamageOf(FightActor fighter)
        {
            if (fighter is AIFighter ai) return EstimateBaseDamage(ai);
            return fighter.Level * 5.0;
        }

        private static double EstimateAvgDamagePerTurn(AIFighter fighter)
        {
            var baseDmg = EstimateBaseDamage(fighter);
            var castsPerTurn = EstimateAvgCastsPerTurn(fighter);
            return baseDmg * castsPerTurn;
        }

        private static double EstimateAvgCastsPerTurn(AIFighter fighter)
        {
            // Best-case: spend all AP on the cheapest damage spell
            int minAP = int.MaxValue;
            foreach (var spell in fighter.Spells.Values)
            {
                var cats = SpellIdentifier.GetSpellCategories(spell);
                if ((cats & SpellCategory.Damages) == 0) continue;
                var cost = (int)spell.CurrentSpellLevel.ApCost;
                if (cost > 0 && cost < minAP) minAP = cost;
            }

            if (minAP == int.MaxValue || minAP == 0) return 1.0;
            return Math.Floor(fighter.AP / (double)minAP);
        }

        private static double EstimateAvgHealPerTurn(AIFighter fighter)
        {
            double best = 0;
            foreach (var spell in fighter.Spells.Values)
            {
                var cats = SpellIdentifier.GetSpellCategories(spell);
                if ((cats & SpellCategory.Healing) == 0) continue;

                double spellHeal = 0;
                foreach (var eff in spell.CurrentSpellLevel.Effects)
                {
                    var ec = SpellIdentifier.GetEffectCategories(eff);
                    if ((ec & SpellCategory.Healing) == 0) continue;
                    spellHeal += AvgValue(eff);
                }

                if (spellHeal > best) best = spellHeal;
            }

            return best > 0 ? best : 0.0;
        }

        private static double EstimateAvgIncomingDamage(AIFighter self, FightActor inRelationTo)
        {
            // Rough estimate: average level of enemies × 5 HP per level per turn
            var enemyTeamId = self.Team.Id;
            var enemies = self.Fight.Fighters
                .Where(f => f.IsAlive() && f.Team.Id != enemyTeamId)
                .ToList();

            if (!enemies.Any()) return 0;

            double avgLevel = enemies.Average(e => (double)e.Level);
            return avgLevel * 5.0;
        }

        // -----------------------------------------------------------------------
        // Helpers — Effect classification
        // -----------------------------------------------------------------------

        private static bool IsStatBuff(EffectsEnum effectId, out PlayerFields field)
        {
            switch (effectId)
            {
                case EffectsEnum.Effect_AddStrength:
                    field = PlayerFields.Strength; return true;
                case EffectsEnum.Effect_AddIntelligence:
                    field = PlayerFields.Intelligence; return true;
                case EffectsEnum.Effect_AddChance:
                    field = PlayerFields.Chance; return true;
                case EffectsEnum.Effect_AddAgility:
                    field = PlayerFields.Agility; return true;
                case EffectsEnum.Effect_AddVitality:
                case EffectsEnum.Effect_AddVitalityPercent:
                    field = PlayerFields.Vitality; return true;
                case EffectsEnum.Effect_AddCriticalHit:
                    field = PlayerFields.CriticalHit; return true;
                case EffectsEnum.Effect_AddCriticalDamageBonus:
                    field = PlayerFields.CriticalDamageBonus; return true;
                default:
                    field = (PlayerFields)0; return false;
            }
        }

        private static bool IsStatDebuff(EffectsEnum effectId, out PlayerFields field)
        {
            switch (effectId)
            {
                case EffectsEnum.Effect_SubStrength:
                case EffectsEnum.Effect_StealStrength:
                    field = PlayerFields.Strength; return true;
                case EffectsEnum.Effect_SubIntelligence:
                case EffectsEnum.Effect_StealIntelligence:
                    field = PlayerFields.Intelligence; return true;
                case EffectsEnum.Effect_SubChance:
                case EffectsEnum.Effect_StealChance:
                    field = PlayerFields.Chance; return true;
                case EffectsEnum.Effect_SubAgility:
                case EffectsEnum.Effect_StealAgility:
                    field = PlayerFields.Agility; return true;
                case EffectsEnum.Effect_SubVitality:
                case EffectsEnum.Effect_StealVitality:
                    field = PlayerFields.Vitality; return true;
                case EffectsEnum.Effect_SubCriticalHit:
                    field = PlayerFields.CriticalHit; return true;
                case EffectsEnum.Effect_SubCriticalDamageBonus:
                    field = PlayerFields.CriticalDamageBonus; return true;
                default:
                    field = (PlayerFields)0; return false;
            }
        }

        private static bool IsResistanceBuff(EffectsEnum effectId)
        {
            switch (effectId)
            {
                case EffectsEnum.Effect_AddAirResistPercent:
                case EffectsEnum.Effect_AddFireResistPercent:
                case EffectsEnum.Effect_AddEarthResistPercent:
                case EffectsEnum.Effect_AddWaterResistPercent:
                case EffectsEnum.Effect_AddNeutralResistPercent:
                case EffectsEnum.Effect_AddAirElementReduction:
                case EffectsEnum.Effect_AddFireElementReduction:
                case EffectsEnum.Effect_AddEarthElementReduction:
                case EffectsEnum.Effect_AddWaterElementReduction:
                case EffectsEnum.Effect_AddNeutralElementReduction:
                case EffectsEnum.Effect_AddPhysicalDamageReduction:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsResistanceDebuff(EffectsEnum effectId)
        {
            switch (effectId)
            {
                case EffectsEnum.Effect_SubEarthResistPercent:
                case EffectsEnum.Effect_SubWaterResistPercent:
                case EffectsEnum.Effect_SubAirResistPercent:
                case EffectsEnum.Effect_SubFireResistPercent:
                case EffectsEnum.Effect_SubNeutralResistPercent:
                case EffectsEnum.Effect_SubEarthElementReduction:
                case EffectsEnum.Effect_SubWaterElementReduction:
                case EffectsEnum.Effect_SubAirElementReduction:
                case EffectsEnum.Effect_SubFireElementReduction:
                case EffectsEnum.Effect_SubNeutralElementReduction:
                case EffectsEnum.Effect_SubPvpEarthResistPercent:
                case EffectsEnum.Effect_SubPvpWaterResistPercent:
                case EffectsEnum.Effect_SubPvpAirResistPercent:
                case EffectsEnum.Effect_SubPvpFireResistPercent:
                case EffectsEnum.Effect_SubPvpNeutralResistPercent:
                case EffectsEnum.Effect_SubMagicDamageReduction:
                case EffectsEnum.Effect_SubPhysicalDamageReduction:
                    return true;
                default:
                    return false;
            }
        }
    }
}
