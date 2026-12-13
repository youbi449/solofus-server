using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerPrepRoleResolverTests
    {
        [Theory]
        [InlineData(new[] { 1, 1, 2 }, AdventurerPrepRole.Melee, 1, 2)]
        [InlineData(new[] { 3, 3, 4, 5 }, AdventurerPrepRole.Ranged, 3, 5)]
        [InlineData(new[] { 6, 6, 7, 8 }, AdventurerPrepRole.RangedSupport, 6, 8)]
        public void Infer_UsesOffensiveSpellRangeDistribution(
            int[] ranges,
            AdventurerPrepRole expectedRole,
            int expectedMin,
            int expectedMax)
        {
            var levels = ranges.Select(r => DamageLevel(r)).ToList();
            var profile = AdventurerPrepRoleResolver.InferPlacementProfileFromLevels(
                levels, null, PlayableBreedEnum.UNDEFINED);

            Assert.Equal(expectedRole, profile.Role);
            Assert.Equal(expectedMin, profile.PreferredMinRange);
            Assert.Equal(expectedMax, profile.PreferredMaxRange);
            Assert.Equal(ranges.Max(), profile.MaxOffensiveRange);
        }

        [Fact]
        public void Infer_HealPlusShortDamage_IsBodySupport()
        {
            var levels = new[]
            {
                DamageLevel(2),
                DamageLevel(3),
                HealLevel(4)
            };
            var profile = AdventurerPrepRoleResolver.InferPlacementProfileFromLevels(
                levels, null, PlayableBreedEnum.Cra);

            Assert.Equal(AdventurerPrepRole.BodySupport, profile.Role);
            Assert.Equal(2, profile.PreferredMinRange);
            Assert.Equal(3, profile.PreferredMaxRange);
        }

        [Fact]
        public void Infer_IgnoresNonDamageSpellRanges()
        {
            var levels = new[]
            {
                DamageLevel(1),
                DamageLevel(2),
                UtilityLevel(12) // buff / utility must not pull band to 12
            };
            var profile = AdventurerPrepRoleResolver.InferPlacementProfileFromLevels(
                levels, null, PlayableBreedEnum.Cra);

            Assert.Equal(AdventurerPrepRole.Melee, profile.Role);
            Assert.True(profile.PreferredMaxRange <= 3);
            Assert.Equal(2, profile.MaxOffensiveRange);
        }

        [Fact]
        public void CollectOffensiveRanges_SkipsNonDamage()
        {
            var ranges = AdventurerPrepRoleResolver.CollectOffensiveRangesFromLevels(new[]
            {
                DamageLevel(5),
                UtilityLevel(15),
                HealLevel(6)
            });

            Assert.Equal(new[] { 5 }, ranges.ToArray());
        }

        [Fact]
        public void Infer_EmptySpells_FallsBackToBreed_ForEveryPlayableClass()
        {
            var breeds = new Dictionary<PlayableBreedEnum, AdventurerPrepRole>
            {
                { PlayableBreedEnum.Feca, AdventurerPrepRole.BodySupport },
                { PlayableBreedEnum.Osamodas, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Enutrof, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Sram, AdventurerPrepRole.Ranged },
                { PlayableBreedEnum.Xelor, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Ecaflip, AdventurerPrepRole.Ranged },
                { PlayableBreedEnum.Eniripsa, AdventurerPrepRole.BodySupport },
                { PlayableBreedEnum.Iop, AdventurerPrepRole.Melee },
                { PlayableBreedEnum.Cra, AdventurerPrepRole.Ranged },
                { PlayableBreedEnum.Sadida, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Sacrieur, AdventurerPrepRole.Melee },
                { PlayableBreedEnum.Pandawa, AdventurerPrepRole.Melee },
                { PlayableBreedEnum.Roublard, AdventurerPrepRole.Ranged },
                { PlayableBreedEnum.Zobal, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Steamer, AdventurerPrepRole.Ranged },
                { PlayableBreedEnum.Eliotrope, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Huppermage, AdventurerPrepRole.RangedSupport },
                { PlayableBreedEnum.Ouginak, AdventurerPrepRole.Melee }
            };

            Assert.Equal(18, breeds.Count);

            foreach (var pair in breeds)
            {
                var profile = AdventurerPrepRoleResolver.InferPlacementProfileFromLevels(
                    Enumerable.Empty<SpellLevelTemplate>(), null, pair.Key);
                Assert.Equal(pair.Value, profile.Role);
            }
        }

        [Theory]
        [InlineData(AdventurerCombatRole.MeleeBruiser, AdventurerPrepRole.Melee)]
        [InlineData(AdventurerCombatRole.Tank, AdventurerPrepRole.BodySupport)]
        [InlineData(AdventurerCombatRole.RangedDamage, AdventurerPrepRole.Ranged)]
        [InlineData(AdventurerCombatRole.Controller, AdventurerPrepRole.RangedSupport)]
        public void FromCombatRole_MapsExpectedBands(AdventurerCombatRole combat, AdventurerPrepRole prep)
        {
            Assert.Equal(prep, AdventurerPrepRoleResolver.FromCombatRole(combat));
        }

        private static SpellLevelTemplate DamageLevel(int range) =>
            new SpellLevelTemplate
            {
                Range = (uint)range,
                Effects = new List<EffectDice>
                {
                    new EffectDice(EffectsEnum.Effect_DamageFire, 10, 5, 10)
                }
            };

        private static SpellLevelTemplate HealLevel(int range) =>
            new SpellLevelTemplate
            {
                Range = (uint)range,
                Effects = new List<EffectDice>
                {
                    new EffectDice(EffectsEnum.Effect_HealHP_108, 10, 5, 10)
                }
            };

        private static SpellLevelTemplate UtilityLevel(int range) =>
            new SpellLevelTemplate
            {
                Range = (uint)range,
                Effects = new List<EffectDice>
                {
                    new EffectDice(EffectsEnum.Effect_AddAP_111, 1, 0, 0)
                }
            };
    }
}
