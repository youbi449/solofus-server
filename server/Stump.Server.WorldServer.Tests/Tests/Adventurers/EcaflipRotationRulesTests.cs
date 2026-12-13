using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class EcaflipRotationRulesTests
    {
        // Roulette (12840) is a range-0 self cast in 2.73. As an enemy-targeted
        // candidate it could never be cast, which is why the class never played
        // its signature coin spell in the hazards certification.
        [Fact]
        public void Roulette_IsCastOnTheEcaflipItself()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Ecaflip, AdventurerElement.Fire);
            var caster = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            typeof(AdventurerContext)
                .GetProperty("Fighter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, caster, null);

            var targets = new EcaflipAdventurerPolicy()
                .SelectActorTargets(context, 12840, new SpellSemantic())
                .ToList();

            Assert.Single(targets);
            Assert.Same(caster, targets[0]);
        }

        [Theory]
        [InlineData(false, false, false, true, true)]
        [InlineData(true, false, false, true, false)]
        [InlineData(false, true, false, true, false)]
        [InlineData(false, false, true, true, false)]
        [InlineData(false, false, false, false, false)]
        public void Bond_IsOnlyPreparedBeforeMovementWhenTheCurrentCellNeedsIt(
            bool hasDirectDamage,
            bool currentCellSafe,
            bool movementAlreadyExecuted,
            bool hasUsefulExtraMove,
            bool expected)
        {
            Assert.Equal(
                expected,
                EcaflipAdventurerPolicy.ShouldUseBondForMovement(
                    hasDirectDamage,
                    currentCellSafe,
                    movementAlreadyExecuted,
                    hasUsefulExtraMove));
        }

        [Theory]
        [InlineData(true, false, 3, 3, true)]
        [InlineData(false, true, 3, 3, true)]
        [InlineData(false, false, 3, 4, true)]
        [InlineData(false, false, 3, 2, false)]
        [InlineData(false, false, 3, 3, false)]
        public void BondExtraCell_MustImproveSafetyAttackOrDistance(
            bool safer,
            bool opensAttack,
            int currentEnemyDistance,
            int destinationEnemyDistance,
            bool expected)
        {
            Assert.Equal(
                expected,
                EcaflipAdventurerPolicy.IsUsefulBondDestination(
                    safer,
                    opensAttack,
                    currentEnemyDistance,
                    destinationEnemyDistance));
        }

        [Fact]
        public void PerceptionPolicy_UsesAnAliveFriendlyAllyTarget()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EcaflipAdventurerPolicy.cs");

            Assert.Contains("if (spellId == Perception)", source);
            Assert.Contains("IsFriendly(ctx, ally)", source);
            Assert.Contains("EcaflipTacticalRules.CanUsePerception(ctx, target)", source);
        }

        [Fact]
        public void PerceptionSpecialRule_UsesTheSameTacticalGate()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "SpecialSpellRuleRegistry.cs");

            Assert.Contains("EcaflipTacticalRules.CanUsePerception(ctx, candidate?.Target)", source);
        }

        [Fact]
        public void PerceptionWithoutRuntimeFighterIsRejected()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Ecaflip, AdventurerElement.Water);

            Assert.False(EcaflipTacticalRules.CanUsePerception(context, null));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 12846, true, true)]
        [InlineData(AdventurerElement.Fire, 12841, true, false)]
        [InlineData(AdventurerElement.Fire, 12841, false, true)]
        [InlineData(AdventurerElement.Fire, 12849, false, true)]
        [InlineData(AdventurerElement.Fire, 12844, true, true)]
        [InlineData(AdventurerElement.Fire, 12858, true, true)]
        [InlineData(AdventurerElement.Earth, 12846, true, false)]
        [InlineData(AdventurerElement.Earth, 12846, false, true)]
        public void Route_AllowsOffRouteDamageOnlyWhenDominantHasNoLegalPlan(
            AdventurerElement element,
            int spellId,
            bool routeDamageAvailableThisTurn,
            bool expected)
        {
            Assert.Equal(
                expected,
                EcaflipAdventurerPolicy.AllowsSpellOnRoute(
                    element,
                    spellId,
                    routeDamageAvailableThisTurn));
        }

        [Fact]
        public void Perception273_TargetSelectionIsAllyBased_NotSelfOnly()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EcaflipAdventurerPolicy.cs");
            var rules = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EcaflipTacticalRules.cs");

            Assert.Contains("spellId == Perception", policy);
            Assert.Contains("IsFriendly(ctx, ally)", policy);
            Assert.DoesNotContain("target.Id != ctx.Fighter.Id", rules);
            Assert.Contains("target.Team != ctx.Fighter.Team", rules);
        }

        [Fact]
        public void CardHand_ReadsTheHighestOneHotRankState()
        {
            Assert.Equal(0, EcaflipCardHand.CountHandSize(_ => false));
            Assert.Equal(1, EcaflipCardHand.CountHandSize(state => state == 5461));
            Assert.Equal(2, EcaflipCardHand.CountHandSize(state => state == 5461 || state == 5462));
            Assert.Equal(3, EcaflipCardHand.CountHandSize(state => state == 5463));
            Assert.Equal(4, EcaflipCardHand.CountHandSize(state => state == 5464));
        }

        [Fact]
        public void CardHand_ColorBonusScalesWithCardsInHand()
        {
            Assert.Equal(0d, EcaflipAdventurerPolicy.CardHandColorBonus(0));
            Assert.True(EcaflipAdventurerPolicy.CardHandColorBonus(2) > EcaflipAdventurerPolicy.CardHandColorBonus(1));
            Assert.Equal(
                EcaflipAdventurerPolicy.CardHandColorBonus(EcaflipCardHand.MaxCards),
                EcaflipAdventurerPolicy.CardHandColorBonus(EcaflipCardHand.MaxCards + 2));
        }

        [Fact]
        public void BonnePioche_IsPrioritizedWhenTheHandIsEmpty()
        {
            Assert.True(SpecialSpellRuleRegistry.EcaflipBonnePiocheHandBonus(0)
                > SpecialSpellRuleRegistry.EcaflipBonnePiocheHandBonus(1));
            Assert.True(SpecialSpellRuleRegistry.EcaflipBonnePiocheHandBonus(1)
                > SpecialSpellRuleRegistry.EcaflipBonnePiocheHandBonus(3));
        }

        [Fact]
        public void EcaflipColorSpells_AndBonnePioche_UseTheServerSideCardHand()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EcaflipAdventurerPolicy.cs");
            var registry = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "SpecialSpellRuleRegistry.cs");

            Assert.Contains("EcaflipCardHand.Count(ctx?.Fighter)", policy);
            Assert.Contains("CardHandColorBonus", policy);
            Assert.Contains("EcaflipBonnePiocheHandBonus(EcaflipCardHand.Count(ctx?.Fighter))", registry);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);
                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}
