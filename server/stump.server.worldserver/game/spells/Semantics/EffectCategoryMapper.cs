using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Spells.Semantics
{
    public static class EffectCategoryMapper
    {
        private static readonly HashSet<int> s_telefragStateIds = new HashSet<int>
        {
            (int)SpellStatesEnum.TELEFRAG_244,
            (int)SpellStatesEnum.TELEFRAG_251
        };
        private static readonly HashSet<EffectsEnum> s_executeSpellEffects = new HashSet<EffectsEnum>
        {
            EffectsEnum.Effect_TriggerBuff,
            EffectsEnum.Effect_TriggerBuff_793,
            EffectsEnum.Effect_CastSpell_1160,
            EffectsEnum.Effect_CastSpell_1017,
            EffectsEnum.Effect_CastSpell_2160,
            EffectsEnum.Effect_CastSpell_1175,
            EffectsEnum.Effect_2792,
            EffectsEnum.Effect_2794,
            EffectsEnum.Effect_1019,
            EffectsEnum.Effect_1018,
            EffectsEnum.Effect_TargetExecuteSpell,
            EffectsEnum.Effect_ExecuteSpell_2960
        };
        private static readonly Dictionary<EffectsEnum, EffectCategory> s_map = BuildMap();

        public static EffectCategory GetCategory(EffectsEnum effect)
        {
            if (effect == EffectsEnum.Effect_ReturnToLastPos)
                return EffectCategory.Rollback;

            // Best/worst-element life loss is a real damage payload handled by
            // BestElementDamage at cast time. Its enum name carries no
            // "Damage"/"Dommages" token, so the generic matcher below left it
            // uncategorized and the adventurer contract rejected the cast as
            // effect/outcome_not_understood (Zobal Carnavalo 18651).
            if (effect == EffectsEnum.Effect_LifePointsLostBestElement
                || effect == EffectsEnum.Effect_LifePointsLostWorstElement)
            {
                return EffectCategory.Damage;
            }

            EffectCategory cat;
            return s_map.TryGetValue(effect, out cat) ? cat : EffectCategory.None;
        }

        public static bool IsTelefragStateId(int stateId) => s_telefragStateIds.Contains(stateId);

        /// <summary>
        /// The live 2.73 Forgelance Epilogue row keeps an execute-spell
        /// marker for spell 30610, but that spell is absent from the server
        /// spell table. The row's real server sub-spells are 24627, 23849 and
        /// 25460; treating 30610 as executable would create a false semantic
        /// edge and make the runtime try a missing spell.
        /// </summary>
        public static bool IsTechnicalMissingExecuteSpell(EffectDice effect)
        {
            return effect != null
                && effect.EffectId == EffectsEnum.Effect_ExecuteSpell_2960
                && effect.SpellId == 23801
                && effect.DiceNum == 30610;
        }

        public static bool TryGetExecutedSubSpell(EffectDice effect, out int subSpellId, out int subSpellLevel)
        {
            subSpellId = 0;
            subSpellLevel = 1;
            if (effect == null)
                return false;

            if (IsTechnicalMissingExecuteSpell(effect))
                return false;

            var effectId = (EffectsEnum)effect.EffectId;
            if (!s_executeSpellEffects.Contains(effectId))
                return false;

            subSpellId = effect.DiceNum;
            subSpellLevel = effect.DiceFace > 0 ? effect.DiceFace : 1;

            return subSpellId > 0;
        }

        private static Dictionary<EffectsEnum, EffectCategory> BuildMap()
        {
            var map = new Dictionary<EffectsEnum, EffectCategory>();

            foreach (EffectsEnum effect in Enum.GetValues(typeof(EffectsEnum)))
            {
                var cat = Classify(effect);
                if (cat != EffectCategory.None)
                    map[effect] = cat;
            }

            return map;
        }

        private static EffectCategory Classify(EffectsEnum effect)
        {
            var name = effect.ToString();
            var id = (int)effect;

            if (effect == EffectsEnum.Effect_DispelState)
                return EffectCategory.RemoveState;

            // 2.73 spell-effect families whose enum names are opaque or whose
            // semantics are about modifying another spell rather than the
            // current cast payload.
            if (effect == EffectsEnum.Effect_ChangeAppearance
                || effect == EffectsEnum.Effect_ChangeAppearance_335
                || effect == EffectsEnum.Effect_ChangeColor
                || effect == EffectsEnum.Effect_IncreaseSize)
                return EffectCategory.Appearance;

            // Effect 3792 is present in live 2.73 spell rows but its Effects.d2o
            // definition is inactive, hidden from tooltips and marked
            // useInFight=false. Its Value sometimes collides with a real spell
            // id, but it is not an execute-spell payload.
            if (effect == EffectsEnum.Effect_ExecuteSpell_3792)
                return EffectCategory.Technical;

            if (effect == EffectsEnum.Effect_AddEarthResistPercent
                || effect == EffectsEnum.Effect_AddWaterResistPercent
                || effect == EffectsEnum.Effect_AddAirResistPercent
                || effect == EffectsEnum.Effect_AddFireResistPercent
                || effect == EffectsEnum.Effect_MeeleResistence)
                return EffectCategory.BuffResistance;

            if (effect == EffectsEnum.Effect_SpellRangeIncrease
                || effect == EffectsEnum.Effect_SpellCriticalPercent
                || effect == EffectsEnum.Effect_SpellObstaclesDisable
                || effect == EffectsEnum.Effect_SpellMaxCastBoost
                || effect == EffectsEnum.Effect_SpellMaxTargetCastBoost
                || effect == EffectsEnum.Effect_IncreaseSpellMinRange
                || effect == EffectsEnum.Effect_DecreaseSpellMinRange
                || effect == EffectsEnum.Effect_IncreaseSpellApCost
                || effect == EffectsEnum.Effect_CastOnFreeCell
                || effect == EffectsEnum.Effect_CastOnVisibleTarget
                || effect == EffectsEnum.Effect_SetSpellMaxRange
                || effect == EffectsEnum.Effect_SetSpellMinRange
                || effect == EffectsEnum.Effect_1036)
                return EffectCategory.SpellModifier;

            if (effect == EffectsEnum.Effect_DisableState)
                return EffectCategory.DisableState;
            if (effect == EffectsEnum.Effect_RandDownModifier)
                return EffectCategory.RandomModifier;
            if (effect == EffectsEnum.Effect_TakeControl)
                return EffectCategory.TakeControl;
            if (effect == EffectsEnum.Effect_666)
                return EffectCategory.ClassResource;
            // 405/2796 are the "kill the previous summon, place the new one"
            // payload used by the Sadida dolls (13561/13564/13567/13573/13578)
            // and other replace-style summons. Their enum name contains Kill, so
            // the name heuristics below classified them as plain Kill controls:
            // the contract layer then rejected every doll with
            // effect.wrong_target and the class never played its summons.
            if (effect == EffectsEnum.Effect_KillAndSummon
                || effect == EffectsEnum.Effect_KillAndSummon_2796)
                return EffectCategory.SummonCreature;
            if (effect == EffectsEnum.Effect_Illusions)
                return EffectCategory.SummonImage;
            if (effect == EffectsEnum.Effect_1101 || effect == EffectsEnum.Effect_2017)
                return EffectCategory.Teleport;
            if (effect == EffectsEnum.Effect_BoostVitalityPercent)
                return EffectCategory.BuffVitalityPercent;
            if (effect == EffectsEnum.Effect_SubTackleEvadePercent)
                return EffectCategory.DebuffDodge;

            // The D2O enum has no descriptive name for the live portal
            // handler. The server handler is EffectHandler(1181), so this raw
            // effect is a portal setup outcome, not an empty-target spell.
            if (id == 1181)
                return EffectCategory.Portal;
            if (id == 1165)
                return EffectCategory.Glyph;
            if (id == 1182 || id == 1183)
                return EffectCategory.Portal;

            if (effect == EffectsEnum.Effect_TriggerBuff || effect == EffectsEnum.Effect_TriggerBuff_793)
                return EffectCategory.TriggerBuff;

            // Keep every effect registered on CastSpellEffect visible to the
            // semantic layer. Several 2.73 execute-spell effects have opaque
            // enum names (1018/1019/2792/2794/2960), so name matching is
            // not sufficient for recursive sub-spell discovery.
            if (s_executeSpellEffects.Contains(effect))
                return EffectCategory.CastAnotherSpell;

            if (effect == EffectsEnum.Effect_ReturnToLastPos)
                return EffectCategory.Rollback;

            // Shield/armor effects must win over the generic "Damage" name
            // match below: Effect_AddArmorDamageReduction contains "Damage"
            // but is a protection buff, never a damage payload (this made
            // Rempart look like a 7-damage spell to the adventurer planner).
            if (name.Contains("AddArmor") || name.Contains("AddShield") || name.Contains("Bouclier") || name.Contains("Armure"))
                return EffectCategory.BuffShield;
            if (name.Contains("AddGlobalDamageReduction") || name.Contains("Reduc"))
                return EffectCategory.BuffGlobalDamageReduction;

            // 1163 multiplies the damage the target receives (Représailles,
            // Massacre, Brassage). It is a vulnerability debuff, never a
            // damage payload with the raw percentage as its amount.
            if (effect == EffectsEnum.Effect_DamageMultiplier)
                return EffectCategory.DebuffDamagePercent;

            if (name.Contains("IncreaseFinalDamage") || name.Contains("IncreaseFinalDamages"))
                return EffectCategory.BuffDamagePercent;

            // These effects change the caster's damage multiplier.  They are
            // buffs, not a direct elemental damage payload (Zobal masks and
            // similar self-boosts were otherwise rejected as off-element
            // attacks by the common planner).
            if (effect == EffectsEnum.Effect_MeeleDamageDonePercent
                || effect == EffectsEnum.Effect_RangedDamageDonePercent
                || effect == EffectsEnum.Effect_WeaponDamageDonePercent
                || effect == EffectsEnum.Effect_SpellDamageBonusPercent)
            {
                return EffectCategory.BuffDamagePercent;
            }

            if (name.Contains("IncreaseDamage") || name.Contains("AddDamage") || name.Contains("AddDommages"))
                return name.Contains("Percent") ? EffectCategory.BuffDamagePercent : EffectCategory.BuffDamage;
            // Push/critical damage and heal bonuses are stat bonuses on the
            // caster's side. Their names contain "Damage"/"Heal", so the
            // generic payload matchers further down read them as an attack or a
            // heal: Ecaflip Roulette (12840, 23 team buffs) came out as
            // DealsDamage+HealsHp and the planner then treated the self buff as
            // a self-centred attack whose range-0 cells can never be cast.
            if (name.Contains("AddPushDamage") && name.Contains("Bonus"))
                return EffectCategory.BuffPushDamage;
            if (name.Contains("AddCriticalDamage") && name.Contains("Bonus"))
                return EffectCategory.BuffCriticalDamage;
            if (name.Contains("AddHealBonus") || name.Contains("AddSoin"))
                return EffectCategory.BuffHealBonus;


            // These effects reduce the target's outgoing damage through the
            // StatsDebuff handler. Their enum names contain both "Damage" and
            // "Percent", so they must be classified before the generic damage
            // payload matcher below; otherwise a 500% outgoing-damage debuff
            // is misread as 500% current-life direct damage.
            if (effect == EffectsEnum.Effect_SubDamageBonusPercent
                || effect == EffectsEnum.Effect_SubMeeleDamageDonePercent
                || effect == EffectsEnum.Effect_SubRangedDamageDonePercent
                || effect == EffectsEnum.Effect_SubWeaponDamageDonePercent
                || effect == EffectsEnum.Effect_SubSpellDamageBonusPercent)
            {
                return EffectCategory.DebuffDamagePercent;
            }

            // These are trigger buffs applied by an attack (for example
            // Osamodas Dragonique).  The enum casing in the data is
            // GiveHpPercentWhenAttack, while older code only matched the
            // GiveHPPercent spelling and classified the known handler as an
            // unknown offensive effect.
            if (name.IndexOf("GiveHpPercentWhenAttack", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("GiveHpWhenAttack", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return EffectCategory.TriggerBuff;
            }

            if (name.Contains("Damage") || name.Contains("Dommages"))
            {
                if (name.Contains("Percent"))
                    return EffectCategory.DamagePercent;
                if (name.Contains("PerHPLost") || name.Contains("PertePV"))
                    return EffectCategory.DamagePerHPLost;
                if (name.Contains("PerAP"))
                    return EffectCategory.DamagePerAP;
                if (name.Contains("RemainingMP") || name.Contains("RestantPM"))
                    return EffectCategory.DamageRemainingMP;
                if (name.Contains("Fix") || name.Contains("Fixe"))
                    return EffectCategory.DamageFixed;
                if (name.Contains("Punishment"))
                    return EffectCategory.DamagePunishment;
                return EffectCategory.Damage;
            }

            if (name.Contains("StealHP") || name.Contains("VolHP") || name.Contains("VolVie"))
                return EffectCategory.StealHP;

            if (name.StartsWith("Effect_HealHP") || name.StartsWith("Effect_Heal_") || name.Contains("Heal") || name.Contains("Soin"))
            {
                if (name.Contains("Percent") || name.Contains("Percent"))
                    return EffectCategory.HealPercent;
                if (name.Contains("PerDamage"))
                    return EffectCategory.HealPerDamage;
                return EffectCategory.Heal;
            }

            if (name == "Effect_HealOrMultiply" || name == "Effect_79")
                return EffectCategory.HealOrMultiply;

            if (name.Contains("RestoreHPPercent") || name.Contains("Rend"))
                return EffectCategory.HealPercent;

            if (name.Contains("StealAP") || name.Contains("VolPA"))
                return EffectCategory.StealAP;
            if (name.Contains("StealMP") || name.Contains("VolPM") || name == "Effect_77")
                return EffectCategory.StealMP;
            if (name.Contains("StealRange") || name.Contains("VolPO"))
                return EffectCategory.StealRange;
            if (name.Contains("StealStrength")
                || name.Contains("StealAgility")
                || name.Contains("StealIntelligence")
                || name.Contains("StealChance")
                || name.Contains("StealWisdom")
                || name.Contains("StealVitality"))
                return EffectCategory.StealStats;

            if (name.Contains("RemoveSpellEffects"))
                return EffectCategory.Dispel;
            if (name.Contains("CooldownSet"))
                return EffectCategory.DebuffDamage;
            if (name.Contains("SpellBoost") || name.Contains("AddComboBonus"))
                return EffectCategory.BuffDamage;

            if (name.Contains("LostAP") || name.Contains("SubAP") || name.Contains("PertePA") || name.Contains("LosingAP"))
                return EffectCategory.DebuffAP;
            if (name.Contains("LostMP") || name.Contains("SubMP") || name.Contains("PertePM") || name.Contains("LosingMP"))
                return EffectCategory.DebuffMP;
            if (name.Contains("SubRange"))
                return EffectCategory.DebuffRange;
            if (name.Contains("SubCriticalHit"))
                return EffectCategory.DebuffCritical;
            if (name.Contains("SubDodge"))
                return EffectCategory.DebuffDodge;
            if (name.Contains("SubLock"))
                return EffectCategory.DebuffLock;
            if (name.Contains("SubDodgeMPProbability"))
                return EffectCategory.DebuffDodge;
            if (name.Contains("SubDamage") || name.Contains("Reduit"))
                return EffectCategory.DebuffDamage;
            if (name.Contains("Sub") && (name.Contains("Resist") || name.Contains("Res")))
                return EffectCategory.DebuffResistance;

            if (name.Contains("AddAP") || name.Contains("RegainAP") || name.Contains("DonPA"))
                return EffectCategory.BuffAP;
            if (name.Contains("AddMP") || name.Contains("DonPM"))
                return EffectCategory.BuffMP;
            if (name.Contains("AddRange"))
                return EffectCategory.BuffRange;
            if (name.Contains("AddCriticalHit") || name.Contains("AddCC"))
                return EffectCategory.BuffCritical;
            if (name.Contains("ReflectSpell") || name.Contains("RenvoieSort"))
                return EffectCategory.BuffSpellReflection;
            if (name.Contains("DamageReflection") || name.Contains("RenvoieDommage"))
                return EffectCategory.BuffReflectDamage;
            if (name.Contains("Invisibility") || name.Contains("Invisibilité") || name.Contains("Invisible"))
                return EffectCategory.BuffInvisibility;

            if (name.Contains("AddVitality"))
                return name.Contains("Percent") ? EffectCategory.BuffVitalityPercent : EffectCategory.BuffVitality;
            if (name.Contains("AddStrength") || name.Contains("AddForce"))
                return EffectCategory.BuffStrength;
            if (name.Contains("AddAgility") || name.Contains("AddAgi"))
                return EffectCategory.BuffAgility;
            if (name.Contains("AddIntelligence") || name.Contains("AddIntel") || name.Contains("AddInte"))
                return EffectCategory.BuffIntelligence;
            if (name.Contains("AddChance") || name.Contains("AddCha"))
                return EffectCategory.BuffChance;
            if (name.Contains("AddWisdom") || name.Contains("AddSagesse"))
                return EffectCategory.BuffWisdom;
            if (name.Contains("AddHealBonus") || name.Contains("AddSoin"))
                return EffectCategory.BuffHealBonus;
            if (name.Contains("AddProspecting") || name.Contains("AddProspe") || name.Contains("AddPP"))
                return EffectCategory.BuffProspecting;
            if (name.Contains("AddInitiative") || name.Contains("AddInit") || name.Contains("AddInitiative"))
                return EffectCategory.BuffInitiative;
            if (name.Contains("AddLock") || name.Contains("AddTacle"))
                return EffectCategory.BuffLock;
            if (name.Contains("AddDodge") || name.Contains("AddEsquive"))
                return EffectCategory.BuffDodge;
            if (name.Contains("AddPushDamage") || name.Contains("AddDommagesPoussee"))
                return EffectCategory.BuffPushDamage;
            if (name.Contains("AddSummonLimit") || name.Contains("AddInvocation"))
                return EffectCategory.BuffSummonLimit;
            if (name.Contains("AddPhysicalDamage") || name.Contains("AddDommagesPhysiques"))
                return EffectCategory.BuffPhysicalDamage;
            if (name.Contains("AddMagicalDamage") || name.Contains("AddDommagesMagiques"))
                return EffectCategory.BuffMagicalDamage;

            if (name.Contains("SubVitality"))
                return EffectCategory.DebuffVitality;
            if (name.Contains("SubStrength") || name.Contains("SubForce"))
                return EffectCategory.DebuffStrength;
            if (name.Contains("SubAgility") || name.Contains("SubAgi"))
                return EffectCategory.DebuffAgility;
            if (name.Contains("SubIntelligence") || name.Contains("SubIntel"))
                return EffectCategory.DebuffIntelligence;
            if (name.Contains("SubChance") || name.Contains("SubCha"))
                return EffectCategory.DebuffChance;
            if (name.Contains("SubWisdom") || name.Contains("SubSagesse"))
                return EffectCategory.DebuffWisdom;

            if (name.Contains("Teleport"))
                return EffectCategory.Teleport;
            if (name.Contains("PushBack"))
                return EffectCategory.Push;
            if (name.Contains("PullForward"))
                return EffectCategory.Pull;
            if (name.Contains("SwitchPosition") || name.Contains("Echange"))
                return EffectCategory.SwitchPosition;
            if (name.Contains("Carry") || name.Contains("Porte"))
                return EffectCategory.Carry;
            if (name.Contains("Throw") || name.Contains("Lance"))
                return EffectCategory.Throw;
            if (name.Contains("Advance") || name.Contains("Avance"))
                return EffectCategory.Advance;
            if (name.Contains("Retreat") || name.Contains("Recule"))
                return EffectCategory.Retreat;
            if (name.Contains("Attract") || name.Contains("Attire"))
                return EffectCategory.Attract;
            if (name.Contains("Repel") || name.Contains("Repousse"))
                return EffectCategory.Repel;

            if (name.Contains("SkipTurn") || name.Contains("PasseTour"))
                return EffectCategory.SkipTurn;
            if (name.Contains("Kill") || name.Contains("Tue"))
                return EffectCategory.Kill;
            if (name.Contains("Dispel") || name.Contains("Dissipation"))
                return EffectCategory.Dispel;
            if (name.Contains("Reveal") || name.Contains("Revele"))
                return EffectCategory.RevealInvisible;
            if (name.Contains("Erosion"))
                return EffectCategory.Erosion;

            if (name.Contains("Summon") && !name.Contains("SummonLimit"))
            {
                if (name.Contains("Double"))
                    return EffectCategory.SummonDouble;
                if (name.Contains("Bomb"))
                    return EffectCategory.SummonBomb;
                if (name.Contains("Turret"))
                    return EffectCategory.SummonTurret;
                if (name.Contains("Clone"))
                    return EffectCategory.SummonClone;
                if (name.Contains("Image"))
                    return EffectCategory.SummonImage;
                if (name.Contains("LivingChest") || name.Contains("Coffre"))
                    return EffectCategory.SummonLivingChest;
                if (name.Contains("Static") || name.Contains("Statique"))
                    return EffectCategory.SummonStatic;
                return EffectCategory.SummonCreature;
            }
            if (name == "Effect_Double")
                return EffectCategory.SummonDouble;
            if (name.Contains("TriggerBomb"))
                return EffectCategory.TriggerBuff;
            if (name.Contains("Rewind"))
                return EffectCategory.Rollback;

            // AddTrapBonus(Percent) is a trap-damage buff, not a trap
            // placement: without this guard the generic "Trap" substring
            // below hijacks direct-damage spells like Sram Truanderie
            // into the trap cell path where their stream silently empties.
            if (name.Contains("AddTrapBonus"))
                return EffectCategory.BuffDamage;

            if (name.Contains("Glyph"))
                return EffectCategory.Glyph;
            if (name.Contains("Trap") || name.Contains("Piege"))
                return EffectCategory.Trap;
            if (name.Contains("Rune"))
                return EffectCategory.Rune;
            if (name.Contains("Portal") || name.Contains("Portail"))
                return EffectCategory.Portal;

            if (name.Contains("TriggerBuff") || name.Contains("DéclencheBuff"))
                return EffectCategory.TriggerBuff;
            if (name.Contains("CastSpell") || name.Contains("LanceSort"))
                return EffectCategory.CastAnotherSpell;
            if (name.Contains("Revive") || name.Contains("Resurrection"))
                return EffectCategory.Revive;
            if (name.Contains("DamageIntercept") || name.Contains("Intercept"))
                return EffectCategory.DamageIntercept;

            if (name.Contains("AddState") || name.Contains("AddEtat"))
                return EffectCategory.AddState;
            if (name.Contains("RemoveState") || name.Contains("EnleveEtat") || name.Contains("RemoveEtat"))
                return EffectCategory.RemoveState;

            if (name.Contains("AddHealth") && !name.Contains("Percent"))
                return EffectCategory.AddHealth;
            if (name.Contains("AddHealth") || name.Contains("AddVie"))
                return EffectCategory.AddHealthPercent;

            if (name.Contains("AddEnergy") || name.Contains("AddEnergie"))
                return EffectCategory.AddEnergy;

            if (name.Contains("GiveHPPercent") || name.Contains("DonVie"))
                return EffectCategory.HealPercent;

            if (name.Contains("GiveShield") || name.Contains("DonBouclier"))
                return EffectCategory.BuffShield;

            if (name.Contains("AddResist") || name.Contains("AddRes"))
                return EffectCategory.BuffResistance;

            return EffectCategory.None;
        }

        private static readonly HashSet<EffectCategory> s_damage = new HashSet<EffectCategory> { EffectCategory.Damage, EffectCategory.DamagePercent, EffectCategory.DamagePerHPLost, EffectCategory.DamagePerAP, EffectCategory.DamageRemainingMP, EffectCategory.DamageFixed, EffectCategory.DamagePunishment, EffectCategory.StealHP };
        private static readonly HashSet<EffectCategory> s_heal = new HashSet<EffectCategory> { EffectCategory.Heal, EffectCategory.HealPercent, EffectCategory.HealPerDamage, EffectCategory.HealOrMultiply };
        private static readonly HashSet<EffectCategory> s_buff = new HashSet<EffectCategory> { EffectCategory.BuffAP, EffectCategory.BuffMP, EffectCategory.BuffRange, EffectCategory.BuffDamage, EffectCategory.BuffDamagePercent, EffectCategory.BuffCritical, EffectCategory.BuffCriticalDamage, EffectCategory.BuffShield, EffectCategory.BuffResistance, EffectCategory.BuffVitality, EffectCategory.BuffVitalityPercent, EffectCategory.BuffStrength, EffectCategory.BuffAgility, EffectCategory.BuffIntelligence, EffectCategory.BuffChance, EffectCategory.BuffWisdom, EffectCategory.BuffHealBonus, EffectCategory.BuffProspecting, EffectCategory.BuffInitiative, EffectCategory.BuffLock, EffectCategory.BuffDodge, EffectCategory.BuffPushDamage, EffectCategory.BuffReflectDamage, EffectCategory.BuffSummonLimit, EffectCategory.BuffPhysicalDamage, EffectCategory.BuffMagicalDamage, EffectCategory.BuffGlobalDamageReduction, EffectCategory.BuffSpellReflection, EffectCategory.BuffInvisibility };
        private static readonly HashSet<EffectCategory> s_debuff = new HashSet<EffectCategory> { EffectCategory.DebuffAP, EffectCategory.DebuffMP, EffectCategory.DebuffRange, EffectCategory.DebuffDamage, EffectCategory.DebuffDamagePercent, EffectCategory.DebuffCritical, EffectCategory.DebuffResistance, EffectCategory.DebuffVitality, EffectCategory.DebuffStrength, EffectCategory.DebuffAgility, EffectCategory.DebuffIntelligence, EffectCategory.DebuffChance, EffectCategory.DebuffWisdom, EffectCategory.DebuffHealBonus, EffectCategory.DebuffProspecting, EffectCategory.DebuffInitiative, EffectCategory.DebuffLock, EffectCategory.DebuffDodge, EffectCategory.DebuffPushDamage };
        private static readonly HashSet<EffectCategory> s_movement = new HashSet<EffectCategory> { EffectCategory.Teleport, EffectCategory.Push, EffectCategory.Pull, EffectCategory.Attract, EffectCategory.Repel, EffectCategory.SwitchPosition, EffectCategory.Carry, EffectCategory.Throw, EffectCategory.Advance, EffectCategory.Retreat };
        private static readonly HashSet<EffectCategory> s_control = new HashSet<EffectCategory> { EffectCategory.SkipTurn, EffectCategory.Kill, EffectCategory.Dispel, EffectCategory.RevealInvisible, EffectCategory.Erosion, EffectCategory.StealAP, EffectCategory.StealMP, EffectCategory.StealRange, EffectCategory.StealStats, EffectCategory.DisableState, EffectCategory.TakeControl };
        private static readonly HashSet<EffectCategory> s_summon = new HashSet<EffectCategory> { EffectCategory.SummonCreature, EffectCategory.SummonDouble, EffectCategory.SummonStatic, EffectCategory.SummonBomb, EffectCategory.SummonTurret, EffectCategory.SummonClone, EffectCategory.SummonImage, EffectCategory.SummonLivingChest };
        private static readonly HashSet<EffectCategory> s_special = new HashSet<EffectCategory> { EffectCategory.Glyph, EffectCategory.Trap, EffectCategory.Rune, EffectCategory.Portal, EffectCategory.TriggerBuff, EffectCategory.CastAnotherSpell, EffectCategory.Revive, EffectCategory.DamageIntercept, EffectCategory.AddState, EffectCategory.RemoveState, EffectCategory.SpellModifier, EffectCategory.RandomModifier, EffectCategory.ClassResource };

        public static bool IsDamage(EffectCategory cat) => s_damage.Contains(cat);
        public static bool IsHeal(EffectCategory cat) => s_heal.Contains(cat);
        public static bool IsBuff(EffectCategory cat) => s_buff.Contains(cat);
        public static bool IsDebuff(EffectCategory cat) => s_debuff.Contains(cat);
        public static bool IsMovement(EffectCategory cat) => s_movement.Contains(cat);
        public static bool IsControl(EffectCategory cat) => s_control.Contains(cat);
        public static bool IsSummon(EffectCategory cat) => s_summon.Contains(cat);
        public static bool IsSpecial(EffectCategory cat) => s_special.Contains(cat);
    }
}
