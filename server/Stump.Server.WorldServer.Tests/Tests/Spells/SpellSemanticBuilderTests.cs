using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class SpellSemanticBuilderTests
    {
        [Fact]
        public void ClientOnlyExecuteEffectDoesNotCreateRuntimeSubSpell()
        {
            var effect = new EffectDice(
                EffectsEnum.Effect_CastSpell_1160,
                value: 0,
                dicenum: 30610,
                diceface: 1)
            {
                ForClientOnly = true
            };
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.ParseEffect(effect, semantic, depth: 0);

            Assert.Empty(semantic.SubSpells);
            Assert.Empty(semantic.Specials);
        }

        [Fact]
        public void ForgelanceEpilogueMissingExecuteMarkerDoesNotCreateRuntimeSubSpell()
        {
            var effect = new EffectDice(
                EffectsEnum.Effect_ExecuteSpell_2960,
                value: 0,
                dicenum: 30610,
                diceface: 1)
            {
                SpellId = 23801
            };
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.ParseEffect(effect, semantic, depth: 0);

            Assert.Empty(semantic.SubSpells);
            Assert.Empty(semantic.Specials);
        }

        // Sadida dolls (13561/13564/13567/13573/13578) summon through effect
        // 405: the kill of the previous tree is part of the summon payload.
        // Read as a Kill control the whole kit failed its contract with
        // effect.wrong_target and the class never summoned in 80 turns.
        [Fact]
        public void KillAndSummonEffectBuildsASummonInsteadOfAKillControl()
        {
            var effect = new EffectDice(
                EffectsEnum.Effect_KillAndSummon,
                value: 0,
                dicenum: 5896,
                diceface: 1);
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.ParseEffect(effect, semantic, depth: 0);

            Assert.Contains(semantic.Summons, summon => summon.Type == SummonType.Creature);
            Assert.DoesNotContain(semantic.Controls, control => control.Type == ControlType.Kill);
        }

        // Roulette (12840) carries 23 team buffs whose names contain
        // Damage/Heal. Classified as payloads the range-0 self buff became a
        // self-centred attack, and those cells can never be cast.
        [Fact]
        public void DamageAndHealBonusEffectsDoNotTurnATeamBuffIntoSelfCentredDamage()
        {
            var semantic = new SpellSemantic();
            SpellSemanticBuilder.ParseEffect(
                new EffectDice(EffectsEnum.Effect_AddPushDamageBonus, 0, 20, 20), semantic, depth: 0);
            SpellSemanticBuilder.ParseEffect(
                new EffectDice(EffectsEnum.Effect_AddCriticalDamageBonus, 0, 40, 40), semantic, depth: 0);
            SpellSemanticBuilder.ParseEffect(
                new EffectDice(EffectsEnum.Effect_AddHealBonus, 0, 40, 40), semantic, depth: 0);

            semantic.Range = 0;

            // A range-0 spell that reports no damage can never be routed to the
            // self-centred attack branch that made every Roulette cell illegal.
            Assert.Equal(0d, semantic.TotalAverageDamage);
            Assert.False(semantic.HasCapability(SpellCapability.DealsDamage));
            Assert.False(semantic.HasCapability(SpellCapability.HealsHp));
        }

        [Fact]
        public void OutgoingDamagePercentReductionBuildsADebuffInsteadOfFakeDamage()
        {
            var effect = new EffectDice(
                EffectsEnum.Effect_SubDamageBonusPercent,
                value: 0,
                dicenum: 500,
                diceface: 500);
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.ParseEffect(effect, semantic, depth: 0);

            Assert.Empty(semantic.Damages);
            var debuff = Assert.Single(semantic.Debuffs);
            Assert.Equal(DebuffType.Damage, debuff.Type);
            Assert.True(debuff.IsPercent);
            Assert.Equal(500, debuff.Value);
        }
        [Fact]
        public void GallMaskExcludesCasterFromTargetTypes()
        {
            var level = new SpellLevelTemplate
            {
                Effects = new List<EffectDice>
                {
                    new EffectDice(EffectsEnum.Effect_StealHPEarth, value: 0, dicenum: 23, diceface: 25)
                    {
                        TargetMask = "g,A"
                    }
                }
            };
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.DeriveTargets(semantic, level);

            Assert.False(semantic.TargetsSelf);
            Assert.True(semantic.TargetsAllies);
            Assert.True(semantic.TargetsEnemies);
        }
        [Fact]
        public void AMaskKeepsCasterInTargetTypes()
        {
            var level = new SpellLevelTemplate
            {
                Effects = new List<EffectDice>
                {
                    new EffectDice(EffectsEnum.Effect_StealHPEarth, value: 0, dicenum: 23, diceface: 25)
                    {
                        TargetMask = "a,A"
                    }
                }
            };
            var semantic = new SpellSemantic();

            SpellSemanticBuilder.DeriveTargets(semantic, level);

            Assert.True(semantic.TargetsSelf);
            Assert.True(semantic.TargetsAllies);
            Assert.True(semantic.TargetsEnemies);
        }
    }
}
