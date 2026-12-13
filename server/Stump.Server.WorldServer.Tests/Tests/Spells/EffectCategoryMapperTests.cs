using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Spells
{
    public sealed class EffectCategoryMapperTests
    {
        [Fact]
        public void AddArmorDamageReduction_IsAShieldBuffNeverADamagePayload()
        {
            var category = EffectCategoryMapper.GetCategory(EffectsEnum.Effect_AddArmorDamageReduction);

            Assert.Equal(EffectCategory.BuffShield, category);
            Assert.False(EffectCategoryMapper.IsDamage(category));
        }

        // The Sadida dolls (13561/13564/13567/13573/13578) summon through effect
        // 405: killing the previous doll is part of the summon payload, not a
        // Kill control. Classified as Kill, every doll failed the contract with
        // effect.wrong_target and the class never played its summons.
        // Their names contain Damage/Heal but they are stat bonuses on the
        // caster's side. Read as payloads they made Ecaflip Roulette look like
        // a self-centred attack, so the range-0 coin spell was never castable.
        [Theory]
        [InlineData(EffectsEnum.Effect_AddPushDamageBonus, EffectCategory.BuffPushDamage)]
        [InlineData(EffectsEnum.Effect_AddCriticalDamageBonus, EffectCategory.BuffCriticalDamage)]
        [InlineData(EffectsEnum.Effect_AddHealBonus, EffectCategory.BuffHealBonus)]
        public void DamageAndHealBonusEffects_AreBuffsNotPayloads(EffectsEnum effect, EffectCategory expected)
        {
            var category = EffectCategoryMapper.GetCategory(effect);

            Assert.Equal(expected, category);
            Assert.True(EffectCategoryMapper.IsBuff(category));
            Assert.False(EffectCategoryMapper.IsDamage(category));
            Assert.False(EffectCategoryMapper.IsHeal(category));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_KillAndSummon)]
        [InlineData(EffectsEnum.Effect_KillAndSummon_2796)]
        public void KillAndSummonEffects_AreSummonsNotKillControls(EffectsEnum effect)
        {
            var category = EffectCategoryMapper.GetCategory(effect);

            Assert.Equal(EffectCategory.SummonCreature, category);
            Assert.True(EffectCategoryMapper.IsSummon(category));
            Assert.False(EffectCategoryMapper.IsControl(category));
        }

        [Fact]
        public void DirectDamageEffects_KeepTheirDamageCategory()
        {
            Assert.True(EffectCategoryMapper.IsDamage(
                EffectCategoryMapper.GetCategory(EffectsEnum.Effect_DamageFire)));
            Assert.True(EffectCategoryMapper.IsDamage(
                EffectCategoryMapper.GetCategory(EffectsEnum.Effect_DamageWater)));
        }

        [Fact]
        public void DamageDonePercent_IsASelfBuffNotAnElementalAttack()
        {
            var category = EffectCategoryMapper.GetCategory(EffectsEnum.Effect_MeeleDamageDonePercent);

            Assert.Equal(EffectCategory.BuffDamagePercent, category);
            Assert.False(EffectCategoryMapper.IsDamage(category));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_SubDamageBonusPercent)]
        [InlineData(EffectsEnum.Effect_SubMeeleDamageDonePercent)]
        [InlineData(EffectsEnum.Effect_SubRangedDamageDonePercent)]
        [InlineData(EffectsEnum.Effect_SubWeaponDamageDonePercent)]
        [InlineData(EffectsEnum.Effect_SubSpellDamageBonusPercent)]
        public void DamageReductionPercent_IsADebuffNotADirectDamagePayload(EffectsEnum effect)
        {
            var category = EffectCategoryMapper.GetCategory(effect);

            Assert.Equal(EffectCategory.DebuffDamagePercent, category);
            Assert.False(EffectCategoryMapper.IsDamage(category));
        }

        [Fact]
        public void CurrentLifePercentDamage_RemainsADirectDamagePayload()
        {
            var category = EffectCategoryMapper.GetCategory(EffectsEnum.Effect_DamagePercentNeutral);

            Assert.Equal(EffectCategory.DamagePercent, category);
            Assert.True(EffectCategoryMapper.IsDamage(category));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_StealStrength)]
        [InlineData(EffectsEnum.Effect_StealAgility)]
        [InlineData(EffectsEnum.Effect_StealIntelligence)]
        [InlineData(EffectsEnum.Effect_StealChance)]
        [InlineData(EffectsEnum.Effect_StealWisdom)]
        [InlineData(EffectsEnum.Effect_StealVitality)]
        public void StatSteals_AreKnownControlEffects(EffectsEnum effect)
        {
            var category = EffectCategoryMapper.GetCategory(effect);

            Assert.Equal(EffectCategory.StealStats, category);
            Assert.True(EffectCategoryMapper.IsControl(category));
        }

        [Fact]
        public void RangeSteal_IsKnownControlEffect()
        {
            var category = EffectCategoryMapper.GetCategory(EffectsEnum.Effect_StealRange);

            Assert.Equal(EffectCategory.StealRange, category);
            Assert.True(EffectCategoryMapper.IsControl(category));
        }

        [Fact]
        public void BestElementLifeLoss_IsADamagePayload()
        {
            Assert.True(EffectCategoryMapper.IsDamage(
                EffectCategoryMapper.GetCategory(EffectsEnum.Effect_LifePointsLostBestElement)));
            Assert.True(EffectCategoryMapper.IsDamage(
                EffectCategoryMapper.GetCategory(EffectsEnum.Effect_LifePointsLostWorstElement)));
        }

        [Fact]
        public void DispelState_PreservesTheRemovedStateInsteadOfBecomingAGenericDispel()
        {
            Assert.Equal(
                EffectCategory.RemoveState,
                EffectCategoryMapper.GetCategory(EffectsEnum.Effect_DispelState));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_CastSpell_1160)]
        [InlineData(EffectsEnum.Effect_CastSpell_1017)]
        [InlineData(EffectsEnum.Effect_CastSpell_2160)]
        [InlineData(EffectsEnum.Effect_CastSpell_1175)]
        [InlineData(EffectsEnum.Effect_2792)]
        [InlineData(EffectsEnum.Effect_2794)]
        [InlineData(EffectsEnum.Effect_1019)]
        [InlineData(EffectsEnum.Effect_1018)]
        [InlineData(EffectsEnum.Effect_TargetExecuteSpell)]
        [InlineData(EffectsEnum.Effect_ExecuteSpell_2960)]
        public void CastSpellHandlerEffects_AreVisibleAsCastAnotherSpell(EffectsEnum effect)
        {
            Assert.Equal(EffectCategory.CastAnotherSpell, EffectCategoryMapper.GetCategory(effect));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_TriggerBuff)]
        [InlineData(EffectsEnum.Effect_TriggerBuff_793)]
        public void TriggerBuffHandlerEffects_KeepTheirTriggerCategory(EffectsEnum effect)
        {
            Assert.Equal(EffectCategory.TriggerBuff, EffectCategoryMapper.GetCategory(effect));
        }

        [Fact]
        public void ExecuteSpellDecoder_UsesDiceNumAndDiceFaceForStandardHandlerEffects()
        {
            var effect = new EffectDice(EffectsEnum.Effect_TriggerBuff, 0, 18989, 3);

            int spellId;
            int spellLevel;
            Assert.True(EffectCategoryMapper.TryGetExecutedSubSpell(effect, out spellId, out spellLevel));
            Assert.Equal(18989, spellId);
            Assert.Equal(3, spellLevel);
        }

        [Fact]
        public void Effect3792_IsNotDecodedAsAnExecutedSubSpell()
        {
            var effect = new EffectDice(EffectsEnum.Effect_ExecuteSpell_3792, 19766, 111, 9);

            int spellId;
            int spellLevel;
            Assert.False(EffectCategoryMapper.TryGetExecutedSubSpell(effect, out spellId, out spellLevel));
            Assert.Equal(EffectCategory.Technical, EffectCategoryMapper.GetCategory(EffectsEnum.Effect_ExecuteSpell_3792));
        }

        [Fact]
        public void ForgelanceEpilogueMissingExecuteMarker_IsTechnicalAndNotASubSpell()
        {
            var effect = new EffectDice(EffectsEnum.Effect_ExecuteSpell_2960, 0, 30610, 1)
            {
                SpellId = 23801
            };

            int spellId;
            int spellLevel;
            Assert.True(EffectCategoryMapper.IsTechnicalMissingExecuteSpell(effect));
            Assert.False(EffectCategoryMapper.TryGetExecutedSubSpell(effect, out spellId, out spellLevel));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_SpellRangeIncrease)]
        [InlineData(EffectsEnum.Effect_SpellCriticalPercent)]
        [InlineData(EffectsEnum.Effect_SpellObstaclesDisable)]
        [InlineData(EffectsEnum.Effect_SpellMaxCastBoost)]
        [InlineData(EffectsEnum.Effect_SpellMaxTargetCastBoost)]
        [InlineData(EffectsEnum.Effect_IncreaseSpellMinRange)]
        [InlineData(EffectsEnum.Effect_DecreaseSpellMinRange)]
        [InlineData(EffectsEnum.Effect_IncreaseSpellApCost)]
        [InlineData(EffectsEnum.Effect_CastOnFreeCell)]
        [InlineData(EffectsEnum.Effect_CastOnVisibleTarget)]
        [InlineData(EffectsEnum.Effect_SetSpellMaxRange)]
        [InlineData(EffectsEnum.Effect_SetSpellMinRange)]
        [InlineData(EffectsEnum.Effect_1036)]
        public void SpellModificationEffects_AreUnderstood(EffectsEnum effect)
        {
            Assert.Equal(EffectCategory.SpellModifier, EffectCategoryMapper.GetCategory(effect));
        }

        [Fact]
        public void OsamodasChargeMarker_IsAClassResourceEffect()
        {
            Assert.Equal(EffectCategory.ClassResource, EffectCategoryMapper.GetCategory(EffectsEnum.Effect_666));
        }

        [Theory]
        [InlineData(EffectsEnum.Effect_AddTrapBonus)]
        [InlineData(EffectsEnum.Effect_AddTrapBonusPercent)]
        public void TrapDamageBonus_IsABuffNotATrapPlacement(EffectsEnum effect)
        {
            var category = EffectCategoryMapper.GetCategory(effect);

            Assert.Equal(EffectCategory.BuffDamage, category);
            Assert.True(EffectCategoryMapper.IsBuff(category));
        }

        [Fact]
        public void TrapDamageBonus_DoesNotAdvertiseTrapPlacement()
        {
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.ParseEffect(new EffectDice(EffectsEnum.Effect_AddTrapBonusPercent, value: 0, dicenum: 200, diceface: 0), semantic, depth: 0);

            Assert.False(semantic.HasCapability(SpellCapability.PlacesTrap));
            Assert.True(semantic.Buffs.Count > 0);
        }
    }
}
