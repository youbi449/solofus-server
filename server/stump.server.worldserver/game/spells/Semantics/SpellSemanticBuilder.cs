using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public static class SpellSemanticBuilder
    {
        private const int MaxSubSpellDepth = 3;

        public static SpellSemantic Build(Spell spell, int depth = 0)
        {
            var level = spell.CurrentSpellLevel;
            var semantic = new SpellSemantic
            {
                SpellId = spell.Id,
                SpellLevel = spell.CurrentLevel,
                ApCost = (int)level.ApCost,
                Range = (int)level.Range,
                MinRange = (int)level.MinRange,
                CastInLine = level.CastInLine,
                CastInDiagonal = level.CastInDiagonal,
                NeedsLos = level.CastTestLos,
                RangeCanBeBoosted = level.RangeCanBeBoosted,
                MaxCastPerTurn = (int)level.MaxCastPerTurn,
                MaxCastPerTarget = (int)level.MaxCastPerTarget,
                Cooldown = (int)level.GlobalCooldown,
            };

            foreach (var effect in level.Effects)
            {
                ParseEffect(effect, semantic, depth);
            }

            DeriveCapabilities(semantic);
            DeriveTargets(semantic, level);
            DeriveZones(semantic, level);
            DeriveTacticalRole(semantic);

            return semantic;
        }

        internal static void ParseEffect(EffectDice effect, SpellSemantic semantic, int depth)
        {
            if (effect == null || effect.ForClientOnly)
                return;

            var effectId = (EffectsEnum)effect.EffectId;
            var category = EffectCategoryMapper.IsTechnicalMissingExecuteSpell(effect)
                ? EffectCategory.Technical
                : EffectCategoryMapper.GetCategory(effectId);
            int executedSubSpellId;
            int executedSubSpellLevel;
            var executesSubSpell = EffectCategoryMapper.TryGetExecutedSubSpell(
                effect,
                out executedSubSpellId,
                out executedSubSpellLevel);

            if (executesSubSpell
                && depth < MaxSubSpellDepth
                && (executedSubSpellId != semantic.SpellId
                    || executedSubSpellLevel != semantic.SpellLevel))
            {
                try
                {
                    var subSpell = new Spell(executedSubSpellId, (short)executedSubSpellLevel);
                    var subSemantic = Build(subSpell, depth + 1);
                    semantic.SubSpells.Add(new SubSpellSemantic
                    {
                        SubSpellId = executedSubSpellId,
                        SubSpellLevel = executedSubSpellLevel,
                        Spell = subSemantic,
                    });
                }
                catch
                {
                }
            }

            if (EffectCategoryMapper.IsDamage(category))
            {
                var element = DetectElement(effectId);
                var isSteal = category == EffectCategory.StealHP;
                semantic.Damages.Add(new DamageEffectSemantic
                {
                    Element = element,
                    IsBestElement = effectId == EffectsEnum.Effect_LifePointsLostBestElement,
                    Min = effect.DiceNum,
                    Max = effect.DiceFace,
                    IsSteal = isSteal,
                    IsPercent = category == EffectCategory.DamagePercent,
                    IsPerHPLost = category == EffectCategory.DamagePerHPLost,
                    IsPerAP = category == EffectCategory.DamagePerAP,
                    IsRemainingMP = category == EffectCategory.DamageRemainingMP,
                    Duration = effect.Duration,
                    Delay = effect.Delay,
                });
                return;
            }

            if (EffectCategoryMapper.IsHeal(category))
            {
                if (category == EffectCategory.HealOrMultiply)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic { Type = SpecialType.HealOrMultiply, Duration = effect.Duration });
                    return;
                }
                semantic.Heals.Add(new HealEffectSemantic
                {
                    Min = effect.DiceNum,
                    Max = effect.DiceFace,
                    IsPercent = category == EffectCategory.HealPercent,
                    IsPerHPLost = effectId == EffectsEnum.Effect_GiveHPPercent,
                });
                return;
            }

            if (EffectCategoryMapper.IsBuff(category))
            {
                var buffType = MapToBuffType(category);
                semantic.Buffs.Add(new BuffEffectSemantic
                {
                    Type = buffType,
                    Value = effect.Value > 0 ? effect.Value : Math.Max(effect.DiceNum, effect.DiceFace),
                    Duration = effect.Duration,
                    IsPercent = category == EffectCategory.BuffDamagePercent || category == EffectCategory.BuffVitalityPercent,
                });
                return;
            }

            if (EffectCategoryMapper.IsDebuff(category))
            {
                var debuffType = MapToDebuffType(category);
                semantic.Debuffs.Add(new DebuffEffectSemantic
                {
                    Type = debuffType,
                    Value = Math.Max(effect.DiceNum, effect.DiceFace),
                    Duration = effect.Duration,
                    IsPercent = category == EffectCategory.DebuffDamagePercent,
                });
                return;
            }

            if (EffectCategoryMapper.IsMovement(category))
            {
                var movementType = MapToMovementType(category);
                semantic.Movements.Add(new MovementEffectSemantic
                {
                    Type = movementType,
                    Distance = Math.Max(effect.DiceNum, effect.DiceFace),
                });
                return;
            }

            if (EffectCategoryMapper.IsControl(category))
            {
                var controlType = MapToControlType(category);
                semantic.Controls.Add(new ControlEffectSemantic
                {
                    Type = controlType,
                    Value = Math.Max(effect.DiceNum, effect.DiceFace),
                    Duration = effect.Duration,
                });
                return;
            }

            if (EffectCategoryMapper.IsSummon(category))
            {
                var summonType = MapToSummonType(category);
                semantic.Summons.Add(new SummonEffectSemantic
                {
                    Type = summonType,
                    SummonId = effect.DiceNum,
                    Duration = effect.Duration,
                });
                return;
            }

            if (EffectCategoryMapper.IsSpecial(category))
            {
                if (category == EffectCategory.CastAnotherSpell && depth < MaxSubSpellDepth)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic
                    {
                        Type = SpecialType.CastAnotherSpell,
                        TriggerSpellId = executedSubSpellId,
                        Duration = effect.Duration,
                    });
                    return;
                }

                if (category == EffectCategory.Glyph)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic { Type = SpecialType.Glyph, Duration = effect.Duration });
                    return;
                }
                if (category == EffectCategory.Trap)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic
                    {
                        Type = SpecialType.Trap,
                        Duration = effect.Duration,
                        TriggerSpellId = effect.DiceNum,
                        TriggerSpellLevel = effect.DiceFace > 0 ? effect.DiceFace : 1,
                    });
                    return;
                }
                if (category == EffectCategory.TriggerBuff)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic
                    {
                        Type = SpecialType.TriggerBuff,
                        Duration = effect.Duration,
                        TriggerSpellId = executesSubSpell ? executedSubSpellId : effect.DiceNum,
                        TriggerSpellLevel = executesSubSpell ? executedSubSpellLevel : (effect.DiceFace > 0 ? effect.DiceFace : 1),
                    });
                    return;
                }
                if (category == EffectCategory.Revive)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic { Type = SpecialType.Revive });
                    return;
                }
                if (category == EffectCategory.DamageIntercept)
                {
                    semantic.Specials.Add(new SpecialEffectSemantic { Type = SpecialType.DamageIntercept });
                    return;
                }
                if (category == EffectCategory.AddState)
                {
                    semantic.Capabilities |= SpellCapability.AppliesState;
                    var stateId = effect.DiceNum > 0 ? effect.DiceNum : effect.Value;
                    if (EffectCategoryMapper.IsTelefragStateId(stateId))
                        semantic.Capabilities |= SpellCapability.AppliesTelefrag;
                    return;
                }
                if (category == EffectCategory.RemoveState)
                {
                    var stateId = effect.DiceNum > 0 ? effect.DiceNum : effect.Value;
                    if (EffectCategoryMapper.IsTelefragStateId(stateId))
                        semantic.Capabilities |= SpellCapability.ConsumesTelefrag;
                    return;
                }
                return;
            }

            if (category == EffectCategory.AddHealth)
            {
                semantic.Heals.Add(new HealEffectSemantic
                {
                    Min = effect.DiceNum,
                    Max = effect.DiceFace,
                    IsPercent = false,
                });
                return;
            }
        }

        private static ElementType DetectElement(EffectsEnum effect)
        {
            var name = effect.ToString();
            if (name.Contains("Water") || name.Contains("Eau")) return ElementType.Water;
            if (name.Contains("Earth") || name.Contains("Terre")) return ElementType.Earth;
            if (name.Contains("Air")) return ElementType.Air;
            if (name.Contains("Fire") || name.Contains("Feu")) return ElementType.Fire;
            return ElementType.Neutral;
        }

        private static BuffType MapToBuffType(EffectCategory cat)
        {
            if (cat == EffectCategory.BuffAP) return BuffType.ActionPoints;
            if (cat == EffectCategory.BuffMP) return BuffType.MovementPoints;
            if (cat == EffectCategory.BuffRange) return BuffType.Range;
            if (cat == EffectCategory.BuffDamage || cat == EffectCategory.BuffDamagePercent) return BuffType.Damage;
            if (cat == EffectCategory.BuffCritical) return BuffType.CriticalHit;
            if (cat == EffectCategory.BuffCriticalDamage) return BuffType.CriticalDamage;
            if (cat == EffectCategory.BuffShield) return BuffType.Shield;
            if (cat == EffectCategory.BuffResistance) return BuffType.Resistance;
            if (cat == EffectCategory.BuffVitality || cat == EffectCategory.BuffVitalityPercent) return BuffType.Vitality;
            if (cat == EffectCategory.BuffStrength) return BuffType.Strength;
            if (cat == EffectCategory.BuffAgility) return BuffType.Agility;
            if (cat == EffectCategory.BuffIntelligence) return BuffType.Intelligence;
            if (cat == EffectCategory.BuffChance) return BuffType.Chance;
            if (cat == EffectCategory.BuffWisdom) return BuffType.Wisdom;
            if (cat == EffectCategory.BuffHealBonus) return BuffType.HealBonus;
            if (cat == EffectCategory.BuffProspecting) return BuffType.Prospecting;
            if (cat == EffectCategory.BuffInitiative) return BuffType.Initiative;
            if (cat == EffectCategory.BuffLock) return BuffType.Lock;
            if (cat == EffectCategory.BuffDodge) return BuffType.Dodge;
            if (cat == EffectCategory.BuffPushDamage) return BuffType.PushDamage;
            if (cat == EffectCategory.BuffReflectDamage) return BuffType.ReflectDamage;
            if (cat == EffectCategory.BuffSummonLimit) return BuffType.SummonLimit;
            if (cat == EffectCategory.BuffPhysicalDamage) return BuffType.PhysicalDamage;
            if (cat == EffectCategory.BuffMagicalDamage) return BuffType.MagicalDamage;
            if (cat == EffectCategory.BuffGlobalDamageReduction) return BuffType.GlobalDamageReduction;
            if (cat == EffectCategory.BuffSpellReflection) return BuffType.SpellReflection;
            if (cat == EffectCategory.BuffInvisibility) return BuffType.Invisibility;
            return BuffType.Damage;
        }

        private static DebuffType MapToDebuffType(EffectCategory cat)
        {
            if (cat == EffectCategory.DebuffAP) return DebuffType.ActionPoints;
            if (cat == EffectCategory.DebuffMP) return DebuffType.MovementPoints;
            if (cat == EffectCategory.DebuffRange) return DebuffType.Range;
            if (cat == EffectCategory.DebuffDamage || cat == EffectCategory.DebuffDamagePercent) return DebuffType.Damage;
            if (cat == EffectCategory.DebuffCritical) return DebuffType.CriticalHit;
            if (cat == EffectCategory.DebuffResistance) return DebuffType.Resistance;
            if (cat == EffectCategory.DebuffVitality) return DebuffType.Vitality;
            if (cat == EffectCategory.DebuffStrength) return DebuffType.Strength;
            if (cat == EffectCategory.DebuffAgility) return DebuffType.Agility;
            if (cat == EffectCategory.DebuffIntelligence) return DebuffType.Intelligence;
            if (cat == EffectCategory.DebuffChance) return DebuffType.Chance;
            if (cat == EffectCategory.DebuffWisdom) return DebuffType.Wisdom;
            if (cat == EffectCategory.DebuffHealBonus) return DebuffType.HealBonus;
            if (cat == EffectCategory.DebuffProspecting) return DebuffType.Prospecting;
            if (cat == EffectCategory.DebuffInitiative) return DebuffType.Initiative;
            if (cat == EffectCategory.DebuffLock) return DebuffType.Lock;
            if (cat == EffectCategory.DebuffDodge) return DebuffType.Dodge;
            if (cat == EffectCategory.DebuffPushDamage) return DebuffType.PushDamage;
            return DebuffType.Damage;
        }

        private static MovementType MapToMovementType(EffectCategory cat)
        {
            if (cat == EffectCategory.Teleport) return MovementType.Teleport;
            if (cat == EffectCategory.Push) return MovementType.Push;
            if (cat == EffectCategory.Pull) return MovementType.Pull;
            if (cat == EffectCategory.Attract) return MovementType.Attract;
            if (cat == EffectCategory.Repel) return MovementType.Repel;
            if (cat == EffectCategory.SwitchPosition) return MovementType.SwitchPosition;
            if (cat == EffectCategory.Carry) return MovementType.Carry;
            if (cat == EffectCategory.Throw) return MovementType.Throw;
            if (cat == EffectCategory.Advance) return MovementType.Advance;
            if (cat == EffectCategory.Retreat) return MovementType.Retreat;
            return MovementType.Teleport;
        }

        private static ControlType MapToControlType(EffectCategory cat)
        {
            if (cat == EffectCategory.StealAP) return ControlType.StealAP;
            if (cat == EffectCategory.StealMP) return ControlType.StealMP;
            if (cat == EffectCategory.StealRange) return ControlType.StealRange;
            if (cat == EffectCategory.StealStats) return ControlType.StealStats;
            if (cat == EffectCategory.SkipTurn) return ControlType.SkipTurn;
            if (cat == EffectCategory.Kill) return ControlType.Kill;
            if (cat == EffectCategory.Dispel) return ControlType.Dispel;
            if (cat == EffectCategory.RevealInvisible) return ControlType.RevealInvisible;
            if (cat == EffectCategory.Erosion) return ControlType.Erosion;
            return ControlType.SkipTurn;
        }

        private static SummonType MapToSummonType(EffectCategory cat)
        {
            if (cat == EffectCategory.SummonCreature) return SummonType.Creature;
            if (cat == EffectCategory.SummonDouble) return SummonType.Double;
            if (cat == EffectCategory.SummonStatic) return SummonType.Static;
            return SummonType.Creature;
        }

        private static void DeriveCapabilities(SpellSemantic semantic)
        {
            if (semantic.Damages.Any())
            {
                semantic.Capabilities |= SpellCapability.DealsDamage;
                foreach (var d in semantic.Damages)
                {
                    switch (d.Element)
                    {
                        case ElementType.Fire: semantic.Capabilities |= SpellCapability.DealsDamageFire; break;
                        case ElementType.Water: semantic.Capabilities |= SpellCapability.DealsDamageWater; break;
                        case ElementType.Earth: semantic.Capabilities |= SpellCapability.DealsDamageEarth; break;
                        case ElementType.Air: semantic.Capabilities |= SpellCapability.DealsDamageAir; break;
                        case ElementType.Neutral: semantic.Capabilities |= SpellCapability.DealsDamageNeutral; break;
                    }
                    if (d.IsSteal) semantic.Capabilities |= SpellCapability.StealsHp;
                }
            }

            if (semantic.Heals.Any()) semantic.Capabilities |= SpellCapability.HealsHp;
            if (semantic.Heals.Any(h => h.IsPercent)) semantic.Capabilities |= SpellCapability.RestoresHpPercent;

            if (semantic.Buffs.Any(b => b.Type == BuffType.ActionPoints)) semantic.Capabilities |= SpellCapability.BuffsAp;
            if (semantic.Buffs.Any(b => b.Type == BuffType.MovementPoints)) semantic.Capabilities |= SpellCapability.BuffsMp;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Range)) semantic.Capabilities |= SpellCapability.BuffsRange;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Damage || b.Type == BuffType.DamagePercent)) semantic.Capabilities |= SpellCapability.BuffsDamage;
            if (semantic.Buffs.Any(b => b.Type == BuffType.CriticalHit)) semantic.Capabilities |= SpellCapability.BuffsCritical;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Shield)) semantic.Capabilities |= SpellCapability.BuffsShield;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Resistance)) semantic.Capabilities |= SpellCapability.BuffsResistance;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Vitality)) semantic.Capabilities |= SpellCapability.BuffsVitality;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Strength)) semantic.Capabilities |= SpellCapability.BuffsStrength;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Agility)) semantic.Capabilities |= SpellCapability.BuffsAgility;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Intelligence)) semantic.Capabilities |= SpellCapability.BuffsIntelligence;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Chance)) semantic.Capabilities |= SpellCapability.BuffsChance;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Wisdom)) semantic.Capabilities |= SpellCapability.BuffsWisdom;
            if (semantic.Buffs.Any(b => b.Type == BuffType.SpellReflection)) semantic.Capabilities |= SpellCapability.ReflectsSpell;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Invisibility)) semantic.Capabilities |= SpellCapability.Invisibility;

            if (semantic.Debuffs.Any(d => d.Type == DebuffType.ActionPoints)) semantic.Capabilities |= SpellCapability.DebuffsAp;
            if (semantic.Debuffs.Any(d => d.Type == DebuffType.MovementPoints)) semantic.Capabilities |= SpellCapability.DebuffsMp;
            if (semantic.Debuffs.Any(d => d.Type == DebuffType.Range)) semantic.Capabilities |= SpellCapability.DebuffsRange;
            if (semantic.Debuffs.Any(d => d.Type == DebuffType.Damage)) semantic.Capabilities |= SpellCapability.DebuffsDamage;
            if (semantic.Debuffs.Any(d => d.Type == DebuffType.Resistance)) semantic.Capabilities |= SpellCapability.DebuffsResistance;

            if (semantic.Controls.Any(c => c.Type == ControlType.StealAP)) semantic.Capabilities |= SpellCapability.StealsAp;
            if (semantic.Controls.Any(c => c.Type == ControlType.StealMP)) semantic.Capabilities |= SpellCapability.StealsMp;
            if (semantic.Controls.Any(c => c.Type == ControlType.SkipTurn)) semantic.Capabilities |= SpellCapability.SkipsTurn;
            if (semantic.Controls.Any(c => c.Type == ControlType.Kill)) semantic.Capabilities |= SpellCapability.Kills;
            if (semantic.Controls.Any(c => c.Type == ControlType.Dispel)) semantic.Capabilities |= SpellCapability.Dispels;
            if (semantic.Controls.Any(c => c.Type == ControlType.RevealInvisible)) semantic.Capabilities |= SpellCapability.RevealsInvisible;
            if (semantic.Controls.Any(c => c.Type == ControlType.Erosion)) semantic.Capabilities |= SpellCapability.Erosion;

            if (semantic.Movements.Any(m => m.Type == MovementType.Teleport)) semantic.Capabilities |= SpellCapability.Teleports;
            if (semantic.Movements.Any(m => m.Type == MovementType.Push)) semantic.Capabilities |= SpellCapability.Pushes;
            if (semantic.Movements.Any(m => m.Type == MovementType.Pull)) semantic.Capabilities |= SpellCapability.Pulls;
            if (semantic.Movements.Any(m => m.Type == MovementType.Attract)) semantic.Capabilities |= SpellCapability.Attracts;
            if (semantic.Movements.Any(m => m.Type == MovementType.Repel || m.Type == MovementType.Retreat)) semantic.Capabilities |= SpellCapability.Repels;
            if (semantic.Movements.Any(m => m.Type == MovementType.SwitchPosition)) semantic.Capabilities |= SpellCapability.SwitchesPosition;
            if (semantic.Movements.Any(m => m.Type == MovementType.Carry)) semantic.Capabilities |= SpellCapability.Carries;
            if (semantic.Movements.Any(m => m.Type == MovementType.Throw)) semantic.Capabilities |= SpellCapability.Throws;

            if (semantic.Summons.Any(s => s.Type == SummonType.Creature)) semantic.Capabilities |= SpellCapability.SummonsCreature;
            if (semantic.Summons.Any(s => s.Type == SummonType.Double)) semantic.Capabilities |= SpellCapability.CreatesDouble;

            if (semantic.Specials.Any(s => s.Type == SpecialType.Glyph)) semantic.Capabilities |= SpellCapability.PlacesGlyph;
            if (semantic.Specials.Any(s => s.Type == SpecialType.Trap)) semantic.Capabilities |= SpellCapability.PlacesTrap;
            if (semantic.Specials.Any(s => s.Type == SpecialType.TriggerBuff)) semantic.Capabilities |= SpellCapability.TriggerBuff;
            if (semantic.Specials.Any(s => s.Type == SpecialType.CastAnotherSpell)) semantic.Capabilities |= SpellCapability.CastAnotherSpell;
            if (semantic.Specials.Any(s => s.Type == SpecialType.Revive)) semantic.Capabilities |= SpellCapability.Revive;
            if (semantic.Buffs.Any(b => b.Type == BuffType.SpellReflection)) semantic.Capabilities |= SpellCapability.ReflectsSpell;
            if (semantic.Buffs.Any(b => b.Type == BuffType.Invisibility)) semantic.Capabilities |= SpellCapability.Invisibility;

            if (semantic.SubSpells.Any())
            {
                foreach (var sub in semantic.SubSpells)
                {
                    if (sub.Spell != null)
                        semantic.Capabilities |= sub.Spell.Capabilities;
                }
            }
        }

        internal static void DeriveTargets(SpellSemantic semantic, Database.Spells.SpellLevelTemplate level)
        {
            foreach (var effect in level.Effects)
            {
                if (string.IsNullOrEmpty(effect.TargetMask))
                    continue;

                foreach (var token in effect.TargetMask)
                {
                    if (token == 'C' || token == 'c')
                        semantic.TargetTypes |= SpellTargetType.SELF;

                    // 'g' excludes the caster: ALLY_ALL would wrongly set SELF.
                    if (token == 'g')
                        semantic.TargetTypes |= SpellTargetType.ALLY_ALL_EXCEPT_SELF;
                    else if (IsAllyTargetToken(token))
                        semantic.TargetTypes |= SpellTargetType.ALLY_ALL;

                    if (IsEnemyTargetToken(token))
                        semantic.TargetTypes |= SpellTargetType.ENEMY_ALL;
                }
            }
        }

        private static bool IsAllyTargetToken(char token)
        {
            switch (token)
            {
                case 'a': case 'g': case 's': case 'j': case 'i':
                case 'd': case 'm': case 'h': case 'l':
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsEnemyTargetToken(char token)
        {
            switch (token)
            {
                case 'A': case 'S': case 'J': case 'I': case 'D':
                case 'M': case 'H': case 'L':
                    return true;
                default:
                    return false;
            }
        }

        private static void DeriveZones(SpellSemantic semantic, Database.Spells.SpellLevelTemplate level)
        {
            foreach (var effect in level.Effects)
            {
                if (effect.ZoneSize > 0)
                {
                    semantic.Capabilities |= SpellCapability.AreaOfEffect;
                    semantic.ZoneSize = Math.Max(semantic.ZoneSize, (int)effect.ZoneSize);
                    semantic.ZoneShape = effect.ZoneShape;
                    semantic.HasNonPointZone |= effect.ZoneShape != SpellShapeEnum.P;
                    switch (effect.ZoneShape)
                    {
                        case SpellShapeEnum.X:
                            semantic.Capabilities |= SpellCapability.CrossAoE;
                            break;
                        case SpellShapeEnum.L:
                            semantic.Capabilities |= SpellCapability.LinearAoE;
                            break;
                        case SpellShapeEnum.I:
                            semantic.Capabilities |= SpellCapability.DiagonalAoE;
                            break;
                    }
                }
            }
        }

        private static void DeriveTacticalRole(SpellSemantic semantic)
        {
            if (semantic.HasCapability(SpellCapability.AppliesTelefrag) ||
                semantic.HasCapability(SpellCapability.SummonsCreature) ||
                semantic.HasCapability(SpellCapability.PlacesGlyph) ||
                semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                if (semantic.HasCapability(SpellCapability.DealsDamage) &&
                    !semantic.HasCapability(SpellCapability.BuffsAp) &&
                    !semantic.HasCapability(SpellCapability.BuffsMp))
                {
                    semantic.Role = TacticalRole.Finisher;
                }
                else
                {
                    semantic.Role = TacticalRole.Setup;
                }
                return;
            }

            if (semantic.HasCapability(SpellCapability.HealsHp) ||
                semantic.HasCapability(SpellCapability.BuffsShield) ||
                semantic.HasCapability(SpellCapability.BuffsResistance) ||
                semantic.HasCapability(SpellCapability.BuffsVitality))
            {
                semantic.Role = TacticalRole.Defense;
                return;
            }

            if (semantic.HasCapability(SpellCapability.SkipsTurn) ||
                semantic.HasCapability(SpellCapability.StealsAp) ||
                semantic.HasCapability(SpellCapability.StealsMp) ||
                semantic.HasCapability(SpellCapability.Dispels))
            {
                semantic.Role = TacticalRole.Control;
                return;
            }

            if (semantic.HasCapability(SpellCapability.Teleports) ||
                semantic.HasCapability(SpellCapability.Pushes) ||
                semantic.HasCapability(SpellCapability.Pulls))
            {
                semantic.Role = TacticalRole.Mobility;
                return;
            }

            if (semantic.HasCapability(SpellCapability.DealsDamage))
            {
                if (semantic.HasCapability(SpellCapability.StealsHp) ||
                    semantic.Damages.Any(d => d.IsPerHPLost || d.IsPerAP || d.IsRemainingMP))
                {
                    semantic.Role = TacticalRole.Finisher;
                }
                else
                {
                    semantic.Role = TacticalRole.Damage;
                }
                return;
            }

            if (semantic.HasCapability(SpellCapability.BuffsAp) ||
                semantic.HasCapability(SpellCapability.BuffsMp) ||
                semantic.HasCapability(SpellCapability.BuffsDamage) ||
                semantic.HasCapability(SpellCapability.BuffsRange) ||
                semantic.HasCapability(SpellCapability.BuffsCritical))
            {
                semantic.Role = TacticalRole.Setup;
                return;
            }

            semantic.Role = TacticalRole.Unknown;
        }
    }
}
