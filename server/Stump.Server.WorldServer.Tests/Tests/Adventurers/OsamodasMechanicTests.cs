using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class OsamodasMechanicTests
    {
        public static IEnumerable<object[]> CurrentSummonCases()
        {
            var summons = new[] { 13998, 14006, 14007, 14008, 14009, 14010 };
            foreach (var element in new[]
            {
                AdventurerElement.Fire,
                AdventurerElement.Water,
                AdventurerElement.Earth,
                AdventurerElement.Air
            })
            {
                foreach (var spellId in summons)
                    yield return new object[] { element, summons, spellId };
            }
        }

        [Theory]
        [MemberData(nameof(CurrentSummonCases))]
        public void CurrentSummonSlots_AreRecognizedAcrossAllElementalRotations(
            AdventurerElement element,
            int[] learnedSpellIds,
            int spellId)
        {
            var decision = OsamodasAdventurerPolicy.DecideSummonCandidate(
                element,
                learnedSpellIds,
                spellId);

            Assert.True(decision.ShouldCreateCandidate);
            Assert.True(decision.IsAllowed);
            Assert.Null(decision.RejectionReason);
            Assert.True(OsamodasAdventurerPolicy.IsOsamodasSummonSpell(spellId));
        }

        [Fact]
        public void LegacyFamilySummonSpell_IsNoLongerRecognized()
        {
            Assert.False(OsamodasAdventurerPolicy.IsOsamodasSummonSpell(35));
        }

        [Theory]
        [InlineData(AdventurerElement.Air, 5789)]
        [InlineData(AdventurerElement.Air, 5791)]
        [InlineData(AdventurerElement.Water, 5792)]
        [InlineData(AdventurerElement.Water, 5794)]
        [InlineData(AdventurerElement.Earth, 5795)]
        [InlineData(AdventurerElement.Earth, 5797)]
        [InlineData(AdventurerElement.Fire, 5798)]
        [InlineData(AdventurerElement.Fire, 5800)]
        public void CurrentDynamicSummonMonsterIds_MapToTheirDominantFamily(
            AdventurerElement element,
            int monsterId)
        {
            Assert.True(OsamodasAdventurerPolicy.IsDominantFamilySummon(element, monsterId));
        }

        [Fact]
        public void NakedInformo_RemainsFamilyNeutral()
        {
            foreach (var element in new[]
            {
                AdventurerElement.Fire,
                AdventurerElement.Water,
                AdventurerElement.Earth,
                AdventurerElement.Air
            })
            {
                Assert.False(OsamodasAdventurerPolicy.IsDominantFamilySummon(element, 5813));
            }
        }

        [Fact]
        public void Ponction_FromDepleted_IsUsefulWithARealMatchingFamilySummon()
        {
            Assert.True(OsamodasAdventurerPolicy.CanPonctionImproveNextSummon(
                currentFamily: null,
                preferredFamily: OsamodasSummonFamily.Tofu,
                rank: 0,
                targetMatchesPreferredFamily: true));
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 2)]
        public void Ponction_DoesNotInventAnIncompatibleOrRedundantCharge(
            bool targetMatchesPreferredFamily,
            int rank)
        {
            Assert.False(OsamodasAdventurerPolicy.CanPonctionImproveNextSummon(
                currentFamily: OsamodasSummonFamily.Tofu,
                preferredFamily: OsamodasSummonFamily.Tofu,
                rank,
                targetMatchesPreferredFamily));
        }

        [Fact]
        public void Ponction_DoesNotSwitchAnAlreadyActiveDifferentFamily()
        {
            Assert.False(OsamodasAdventurerPolicy.CanPonctionImproveNextSummon(
                currentFamily: OsamodasSummonFamily.Bouftou,
                preferredFamily: OsamodasSummonFamily.Tofu,
                rank: 0,
                targetMatchesPreferredFamily: true));
        }

        [Fact]
        public void LegacyAndUnassignedDynamicSummons_AreNotDominantFamilyMembers()
        {
            foreach (var element in new[]
            {
                AdventurerElement.Fire,
                AdventurerElement.Water,
                AdventurerElement.Earth,
                AdventurerElement.Air
            })
            {
                Assert.False(OsamodasAdventurerPolicy.IsDominantFamilySummon(element, 4561));
                Assert.False(OsamodasAdventurerPolicy.IsDominantFamilySummon(element, 5813));
            }
        }

        [Fact]
        public void Recall_WithoutOwnedOrWithUsefulSummon_ProducesExactStructuredRejection()
        {
            var caster = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            var targets = OsamodasAdventurerPolicy.SelectRecallTargets(
                    caster,
                    Enumerable.Empty<FightActor>())
                .ToArray();
            var context = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Osamodas,
                AdventurerElement.Fire);
            SetContextProperty(context, "Fighter", caster);
            var policy = new OsamodasAdventurerPolicy();
            var sentinel = Assert.Single(targets);
            var candidate = new AdventurerCandidate
            {
                SpellId = 12564,
                Target = sentinel
            };

            Assert.Same(caster, sentinel);
            Assert.True(policy.TryRejectCandidate(context, candidate, out var missingReason));
            Assert.Equal("osamodas recall requires an owned summon", missingReason);

            var usefulDecision = OsamodasAdventurerPolicy.DecideRecallCandidate(
                isOwnedSummon: true,
                lifeRatio: 1d,
                nearestEnemyDistance: 3);

            Assert.True(usefulDecision.ShouldCreateCandidate);
            Assert.False(usefulDecision.IsAllowed);
            Assert.Equal("osamodas recall target is still useful", usefulDecision.RejectionReason);
        }

        [Theory]
        [InlineData(0.25d, 3)]
        [InlineData(1d, 9)]
        public void Recall_ObsoleteOwnedSummon_RemainsLegal_WithoutScoreInflation(
            double lifeRatio,
            int nearestEnemyDistance)
        {
            var decision = OsamodasAdventurerPolicy.DecideRecallCandidate(
                isOwnedSummon: true,
                lifeRatio,
                nearestEnemyDistance);

            Assert.True(decision.ShouldCreateCandidate);
            Assert.True(decision.IsAllowed);
            Assert.Null(decision.RejectionReason);
            Assert.Equal(105d, decision.PolicyScore);
            Assert.True(140d > decision.PolicyScore);
        }

        [Fact]
        public void EmptyBoardPreferredSummon_OutscoresDominantDamage()
        {
            var context = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Osamodas,
                AdventurerElement.Earth);
            var policy = new OsamodasAdventurerPolicy();
            var summon = new AdventurerCandidate
            {
                SpellId = 13998,
                IsSummon = true,
                ApCost = 4
            };
            var fossile = new AdventurerCandidate
            {
                SpellId = 12555,
                IsDamage = true,
                ApCost = 3,
                EstimatedDamage = 64
            };

            Assert.True(policy.ScoreCandidate(context, summon) > policy.ScoreCandidate(context, fossile) + 200d);
        }

        [Theory]
        // A real preferred-family charge unlocks the invocation.
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        // A charge of another family still summons a creature through the
        // 181 entries, so the invocation stays available.
        [InlineData(false, true, false)]
        // Charge-less caster: the cast would only produce the Informo
        // placeholder 5813, so the AP is preserved to build a real rank.
        [InlineData(false, false, true)]
        public void Invocation_IsDeferredWithoutAnyCharge(
            bool hasPreferredFamilyCharge,
            bool hasAnyFamilyCharge,
            bool expected)
        {
            Assert.Equal(
                expected,
                OsamodasAdventurerPolicy.ShouldDeferInvocationForCharge(
                    hasPreferredFamilyCharge,
                    hasAnyFamilyCharge));
        }

        // Le Fouet d'Osamodas (14155) applies Tofu rank 4 (1216) then the
        // Depleted state (1212), so its net effect clears the summon charge
        // instead of building one. The planner must never treat it as a
        // charge-preserving setup.
        [Theory]
        [InlineData(14155, true)]
        [InlineData(14026, false)]
        [InlineData(14025, false)]
        [InlineData(14028, false)]
        [InlineData(13998, false)]
        public void DepletedApplyingSpells_AreRecognizedAsChargeDestroying(
            int spellId,
            bool expected)
        {
            Assert.Equal(expected, OsamodasAdventurerPolicy.AddsDepletedState(spellId));
        }

        // The hidden whip (13992) adds one charge per family damage spell and
        // casts 14155 once the caster already holds the third rank. The turn
        // planner cannot see the charges a plan adds before it casts, so the
        // policy keeps one rank of headroom instead of filling the chain.
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        // Rank 4 is the spent morphose state: the invocation has to clear it.
        [InlineData(4, false)]
        public void ChargeGrantingDamage_KeepsOneRankOfHeadroom(int rank, bool expected)
        {
            Assert.Equal(expected, OsamodasAdventurerPolicy.CanSpendChargeGrantingDamage(rank));
        }

        // 13997 lists creature effects for ranks 1-3: rank 4 is the spent
        // morphose state, and any rank still lets the invocation run so the
        // chain can be cleared.
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(3, false)]
        [InlineData(4, false)]
        public void InvocationRequiresARank_NotAUsableCreature(int rank, bool expectedDeferred)
        {
            Assert.Equal(
                expectedDeferred,
                OsamodasAdventurerPolicy.ShouldDeferInvocationForCharge(
                    hasPreferredFamilyCharge: rank > 0,
                    hasAnyFamilyCharge: rank > 0));
        }

        [Fact]
        public void ChargedFamiliesStopTheWhipOneRankBeforeTheOverflow()
        {
            foreach (var family in new[]
            {
                OsamodasSummonFamily.Tofu,
                OsamodasSummonFamily.Bouftou,
                OsamodasSummonFamily.Crapaud,
                OsamodasSummonFamily.Dragonnet
            })
            {
                var states = OsamodasSummonChargeRules.GetRankStates(family);
                Assert.Equal(4, states.Length);

                var firstRank = OsamodasSummonChargeRules.GetRank(new[] { states[0] }, family);
                Assert.True(OsamodasAdventurerPolicy.CanSpendChargeGrantingDamage(firstRank));

                var secondRank = OsamodasSummonChargeRules.GetRank(new[] { states[1] }, family);
                Assert.False(OsamodasAdventurerPolicy.CanSpendChargeGrantingDamage(secondRank));

                var thirdRank = OsamodasSummonChargeRules.GetRank(new[] { states[2] }, family);
                Assert.Equal(OsamodasAdventurerPolicy.TopUsableChargeRank, thirdRank);
                Assert.False(OsamodasAdventurerPolicy.CanSpendChargeGrantingDamage(thirdRank));
            }
        }

        [Theory]
        [InlineData(12549, true)]
        [InlineData(12560, true)]
        [InlineData(12600, true)]
        [InlineData(12555, true)]
        [InlineData(12563, true)]
        [InlineData(14019, true)]
        [InlineData(12605, true)]
        [InlineData(12615, true)]
        [InlineData(14018, true)]
        [InlineData(12548, true)]
        [InlineData(12551, true)]
        [InlineData(14022, true)]
        [InlineData(12557, false)]
        [InlineData(13998, false)]
        public void ChargeGrantingDamageSpells_CoverEveryFamilyDamageLine(int spellId, bool expected)
        {
            Assert.Equal(expected, OsamodasAdventurerPolicy.IsChargeGrantingDamageSpell(spellId));
        }

        [Fact]
        public void ChargeGrantingDamage_RequiresImmediateReplan()
        {
            var context = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Osamodas,
                AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 12605,
                IsDamage = true,
                EstimatedDamage = 500
            };

            var policy = new OsamodasAdventurerPolicy();

            Assert.False(policy.TryRejectCandidate(context, candidate, out var reason));
            Assert.Null(reason);
            Assert.True(candidate.RequiresImmediateReplan);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, false)]
        public void FallbackDamage_RespectsTheChargeCeiling(int rank, bool expected)
        {
            Assert.Equal(
                expected,
                OsamodasAdventurerPolicy.CanSpendChargeGrantingDamage(rank));
        }

        [Theory]
        [InlineData(false, 2, true, true, false)]
        [InlineData(true, 1, true, true, false)]
        [InlineData(true, 2, false, true, false)]
        [InlineData(true, 2, true, false, false)]
        [InlineData(true, 2, true, true, true)]
        [InlineData(true, 3, true, true, true)]
        public void FullSummonBoard_RecyclesOnlyTheLeastValuableSummonAtTheChargeCeiling(
            bool boardFull,
            int preferredFamilyRank,
            bool isOwnedSummon,
            bool isLeastValuableTarget,
            bool expected)
        {
            Assert.Equal(
                expected,
                OsamodasAdventurerPolicy.ShouldRecycleFullSummonBoard(
                    boardFull,
                    preferredFamilyRank,
                    isOwnedSummon,
                    isLeastValuableTarget));
        }

        [Fact]
        public void OsamodasPolicy_ExposesTheFallbackChargeGuard()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");

            Assert.Contains("AllowsFallbackDamageChoice", policy);
            Assert.Contains("IsChargeGrantingDamageSpell(candidate.SpellId)", policy);
            Assert.Contains("ResolvePreferredFamilyRank(ctx)", policy);
        }

        private static void SetContextProperty(AdventurerContext context, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                System.Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}
