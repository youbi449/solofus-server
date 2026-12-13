using System.Collections.Generic;
using System.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerEquipmentSelectorTests
    {
        [Fact]
        public void SteamerAir_IsAvailableWithVerifiedAirKit()
        {
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Steamer,
                ElementType.Air));
        }

        [Theory]
        [InlineData(100, false)]
        [InlineData(114, false)]
        [InlineData(115, true)]
        [InlineData(150, true)]
        [InlineData(200, true)]
        public void EnutrofAir_IsAvailableFromItsFirstReliableAirSpell(
            int level,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerElementAvailability.IsAllowed(
                    PlayableBreedEnum.Enutrof,
                    ElementType.Air,
                    (ushort)level));
        }

        [Theory]
        [InlineData(20, false)]
        [InlineData(60, false)]
        [InlineData(100, false)]
        [InlineData(144, false)]
        [InlineData(150, true)]
        [InlineData(200, true)]
        public void SadidaAir_IsAvailableOnceItsAirDamageRouteIsLearned(
            int level,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerElementAvailability.IsAllowed(
                    PlayableBreedEnum.Sadida,
                    ElementType.Air,
                    (ushort)level));
        }

        [Fact]
        public void OsamodasWater_IsNotAvailableBeforeFirstWaterAttackSpell()
        {
            Assert.False(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Osamodas,
                ElementType.Water,
                60));
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Osamodas,
                ElementType.Water,
                62));
        }

        [Fact]
        public void CraEarth_IsNotAvailableBeforeFlecheDestructrice()
        {
            Assert.False(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Cra,
                ElementType.Earth,
                60));
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Cra,
                ElementType.Earth,
                62));
        }

        [Fact]
        public void RoublardEarth_IsNotAvailableBeforeSismobombe()
        {
            Assert.False(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Roublard,
                ElementType.Earth,
                60));
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Roublard,
                ElementType.Earth,
                69));
        }

        [Theory]
        [InlineData(ElementType.Fire)]
        [InlineData(ElementType.Water)]
        [InlineData(ElementType.Earth)]
        public void SteamerSupportedElements_RemainAvailable(ElementType element)
        {
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Steamer,
                element));
        }

        [Fact]
        public void OtherBreeds_CanStillUseAir()
        {
            Assert.True(AdventurerElementAvailability.IsAllowed(
                PlayableBreedEnum.Cra,
                ElementType.Air));
        }

        [Fact]
        public void OffElementPowerSet_DoesNotSeedWaterLoadout()
        {
            var itemSet = MakeSet(
                new EffectInteger(EffectsEnum.Effect_AddDamageBonusPercent, 40),
                new EffectInteger(EffectsEnum.Effect_AddDamageBonus, 10),
                new EffectInteger(EffectsEnum.Effect_AddVitality, 120));

            var items = new[]
            {
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddStrength, 30)),
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddIntelligence, 30)),
            };

            Assert.False(AdventurerEquipmentSelector.IsUsefulSetForElement(items, ElementType.Water));
        }

        [Fact]
        public void PrimaryFixedDamageSet_SeedsMatchingLoadout()
        {
            var itemSet = MakeSet(new EffectInteger(EffectsEnum.Effect_AddWaterDamageBonus, 10));

            var items = new[]
            {
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddVitality, 80)),
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddRange, 1)),
            };

            Assert.True(AdventurerEquipmentSelector.IsUsefulSetForElement(items, ElementType.Water));
        }

        [Fact]
        public void PrimaryElementSet_SeedsMatchingLoadout()
        {
            var itemSet = MakeSet(new EffectInteger(EffectsEnum.Effect_AddChance, 25));

            var items = new[]
            {
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddChance, 20)),
                MakeSetItem(itemSet, new EffectInteger(EffectsEnum.Effect_AddVitality, 80)),
            };

            Assert.True(AdventurerEquipmentSelector.IsUsefulSetForElement(items, ElementType.Water));
        }

        [Fact]
        public void GenericPowerItem_HasNoWaterAffinity()
        {
            var item = MakeLooseItem(
                new EffectInteger(EffectsEnum.Effect_AddDamageBonusPercent, 40),
                new EffectInteger(EffectsEnum.Effect_AddDamageBonus, 10),
                new EffectInteger(EffectsEnum.Effect_AddVitality, 120));

            Assert.False(AdventurerEquipmentSelector.HasItemElementAffinity(item, ElementType.Water));
        }

        [Fact]
        public void PrimaryStatItem_HasMatchingAffinity()
        {
            var item = MakeLooseItem(new EffectInteger(EffectsEnum.Effect_AddChance, 20));

            Assert.True(AdventurerEquipmentSelector.HasItemElementAffinity(item, ElementType.Water));
        }

        private static ItemTemplate MakeSetItem(ItemSetTemplate itemSet, params EffectInteger[] effects)
        {
            var item = MakeLooseItem(effects);
            item.ItemSetId = (int)itemSet.Id;

            typeof(ItemTemplate)
                .GetField("m_itemSet", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(item, itemSet);

            return item;
        }

        private static ItemTemplate MakeLooseItem(params EffectInteger[] effects)
        {
            return new ItemTemplate
            {
                Effects = new List<Stump.Server.WorldServer.Game.Effects.Instances.EffectBase>(effects)
            };
        }

        private static ItemSetTemplate MakeSet(params EffectInteger[] twoItemBonus)
        {
            return new ItemSetTemplate
            {
                Id = 900001,
                Effects = new List<List<Stump.Server.WorldServer.Game.Effects.Instances.EffectBase>>
                {
                    new List<Stump.Server.WorldServer.Game.Effects.Instances.EffectBase>(),
                    new List<Stump.Server.WorldServer.Game.Effects.Instances.EffectBase>(twoItemBonus)
                }
            };
        }
    }
}
