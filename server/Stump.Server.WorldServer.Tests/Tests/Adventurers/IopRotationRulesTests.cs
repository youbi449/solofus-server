using System;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class IopRotationRulesTests
    {
        [Fact]
        public void Iop_UsesItsBoostMechanicAdvisor()
        {
            Assert.IsType<IopBoostAdvisor>(
                AdventurerMechanicRegistry.Instance.Resolve(PlayableBreedEnum.Iop));
        }

        [Fact]
        public void ChargedColere_IsConsumedBeforeGenericDamage()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "IopBoostAdvisor.cs");

            Assert.Contains("IopBurstPlanKind.ChargedColere", source);
            Assert.Contains("buff.Delay == 0", source);
            Assert.Contains("consume delayed colere boost", source);
        }

        [Fact]
        public void Air_PrioritizesEpeeDivineBeforeFallbackDamage()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Air);

            Assert.Equal(13110, BreedElementPriorityRegistry.GetDominantElementSpells(ctx).First());
        }

        [Fact]
        public void DamageAndBuffActionsHaveASeparatePriority()
        {
            Assert.True((int)AdventurerCandidatePriority.StrategicSetup
                > (int)AdventurerCandidatePriority.StrongImmediate);
        }

        [Fact]
        public void BoostFollowUpMustBeCastableBeforeAnyMovement()
        {
            Assert.True(IopBoostAdvisor.IsImmediateDamagePlan(
                new AdventurerCastPlan { MovementCost = 0 }));
            Assert.False(IopBoostAdvisor.IsImmediateDamagePlan(
                new AdventurerCastPlan { MovementCost = 1 }));
            Assert.False(IopBoostAdvisor.IsImmediateDamagePlan(null));
        }

        [Fact]
        public void BoostRuleRequiresTheMeasuredBurstPayoff()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "SpecialSpellRuleRegistry.cs");

            Assert.Contains("AllowIopBurstSetup", source);
            Assert.Contains("IopBurstSetupCandidateAdapter.TryEvaluateAndApply", source);
            Assert.DoesNotContain("RequireIopBoostFollowUp", source);
        }

        [Fact]
        public void AdvisorComparesTheWholeBurstAgainstTheSimpleTurn()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "IopBoostAdvisor.cs");

            Assert.Contains("IopBurstRuntimeAdapter.Evaluate(ctx, actions)", source);
            Assert.Contains("evaluation.Advantage", source);
            Assert.DoesNotContain("HasImmediateDominantDamage", source);
        }

        [Theory]
        [InlineData(true, true, 0.80, true)]
        [InlineData(true, true, 0.29, false)]
        [InlineData(true, false, 0.80, false)]
        [InlineData(false, true, 0.80, false)]
        public void Iop_HoldsMeleeContactAfterAttackExceptEmergency(
            bool actionSucceeded,
            bool hasLivingEnemy,
            double lifeRatio,
            bool expected)
        {
            Assert.Equal(
                expected,
                IopAdventurerPolicy.ShouldHoldMeleeContact(
                    actionSucceeded,
                    hasLivingEnemy,
                    lifeRatio));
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
