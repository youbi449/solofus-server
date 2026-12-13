using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class OsamodasSummonChargeRulesTests
    {
        static readonly int[] TofuStates = OsamodasSummonChargeRules.GetRankStates(OsamodasSummonFamily.Tofu);
        static readonly int[] BouftouStates = OsamodasSummonChargeRules.GetRankStates(OsamodasSummonFamily.Bouftou);

        [Theory]
        [InlineData(OsamodasSummonFamily.Tofu, 12549)]
        [InlineData(OsamodasSummonFamily.Bouftou, 12555)]
        [InlineData(OsamodasSummonFamily.Crapaud, 12615)]
        [InlineData(OsamodasSummonFamily.Dragonnet, 12548)]
        public void BaseElementDamageSpell_GrantsItsOwnFamilyCharge(
            OsamodasSummonFamily family,
            int spellId)
        {
            Assert.Contains(spellId, OsamodasSummonChargeRules.GetChargeGrantingDamageSpells(family));
        }

        [Fact]
        public void ChargeGrantingDamageLines_DoNotBleedIntoAnotherFamily()
        {
            Assert.DoesNotContain(
                12555,
                OsamodasSummonChargeRules.GetChargeGrantingDamageSpells(OsamodasSummonFamily.Tofu));
            Assert.DoesNotContain(
                12548,
                OsamodasSummonChargeRules.GetChargeGrantingDamageSpells(OsamodasSummonFamily.Bouftou));
        }

        [Fact]
        public void Gain_FromDepleted_StartsRankOne()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int>(), OsamodasSummonFamily.Tofu, 1);

            Assert.Equal(OsamodasSummonFamily.Tofu, result.Family);
            Assert.Equal(1, result.Rank);
            Assert.Equal(0, result.MorphoseTriggers);
        }

        [Fact]
        public void Gain_SameFamily_IncrementsRank()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int> { TofuStates[0] }, OsamodasSummonFamily.Tofu, 1);

            Assert.Equal(2, result.Rank);
            Assert.Equal(0, result.MorphoseTriggers);
        }

        [Fact]
        public void Gain_OtherFamily_KeepsCurrentRankAndSpendsTheGain()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int> { BouftouStates[1] }, OsamodasSummonFamily.Tofu, 1);

            Assert.Equal(OsamodasSummonFamily.Tofu, result.Family);
            Assert.Equal(2, result.Rank);
            Assert.Equal(0, result.MorphoseTriggers);
        }

        [Fact]
        public void Gain_ReachingRankFour_TriggersMorphoseAndAppliesDepleted()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int> { TofuStates[2] }, OsamodasSummonFamily.Tofu, 1);

            Assert.Equal(0, result.Rank);
            Assert.Equal(1, result.MorphoseTriggers);
        }

        [Fact]
        public void Gain_ManyChargesAcrossFullCharge_ResumesAfterMorphose()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int> { TofuStates[2] }, OsamodasSummonFamily.Tofu, 3);

            Assert.Equal(2, result.Rank);
            Assert.Equal(1, result.MorphoseTriggers);
        }

        [Fact]
        public void Gain_ThreeFromDepleted_ReachesRankThreeWithoutMorphose()
        {
            var result = OsamodasSummonChargeRules.Apply(new List<int>(), OsamodasSummonFamily.Crapaud, 3);

            Assert.Equal(3, result.Rank);
            Assert.Equal(0, result.MorphoseTriggers);
        }

        [Theory]
        [InlineData(14175, OsamodasSummonFamily.Tofu, 1, 1)]
        [InlineData(14176, OsamodasSummonFamily.Bouftou, 1, 1)]
        [InlineData(14177, OsamodasSummonFamily.Crapaud, 1, 1)]
        [InlineData(14178, OsamodasSummonFamily.Dragonnet, 1, 1)]
        [InlineData(18531, OsamodasSummonFamily.Crapaud, 2, 2)]
        [InlineData(21148, OsamodasSummonFamily.Bouftou, 3, 3)]
        [InlineData(21149, OsamodasSummonFamily.Crapaud, 3, 3)]
        [InlineData(21150, OsamodasSummonFamily.Dragonnet, 3, 3)]
        [InlineData(21151, OsamodasSummonFamily.Tofu, 3, 3)]
        [InlineData(24845, OsamodasSummonFamily.Bouftou, 1, 2)]
        [InlineData(24846, OsamodasSummonFamily.Dragonnet, 1, 2)]
        [InlineData(25471, OsamodasSummonFamily.Tofu, 1, 2)]
        [InlineData(28735, OsamodasSummonFamily.Crapaud, 1, 2)]
        public void ChargeSpells_MapToTheirFamilyAndCount(
            int spellId,
            OsamodasSummonFamily expectedFamily,
            int expectedMin,
            int expectedMax)
        {
            Assert.True(OsamodasSummonChargeRules.TryResolveChargeSpell(
                spellId, out var family, out var min, out var max));
            Assert.Equal(expectedFamily, family);
            Assert.Equal(expectedMin, min);
            Assert.Equal(expectedMax, max);
        }

        [Fact]
        public void CosmeticEffect666Spells_AreIgnored()
        {
            Assert.False(OsamodasSummonChargeRules.TryResolveChargeSpell(1800, out _, out _, out _));
        }

        [Fact]
        public void RankStates_AreFourPerFamilyAndContiguous()
        {
            Assert.Equal(4, TofuStates.Length);
            Assert.Equal(new[] { 1213, 1214, 1215, 1216 }, TofuStates);
            Assert.Equal(16, OsamodasSummonChargeRules.AllRankStateIds.Count());
        }

        [Fact]
        public void AccumulatedRanks_ResolveToTheHighestOwnedRank()
        {
            Assert.True(OsamodasSummonChargeRules.IsFamilyTopRank(
                new[] { TofuStates[0], TofuStates[1] }, TofuStates[1]));
            Assert.False(OsamodasSummonChargeRules.IsFamilyTopRank(
                new[] { TofuStates[0], TofuStates[1] }, TofuStates[0]));
            Assert.True(OsamodasSummonChargeRules.IsFamilyTopRank(
                new[] { BouftouStates[2] }, BouftouStates[2]));
            Assert.True(OsamodasSummonChargeRules.IsRankState(TofuStates[0]));
            Assert.False(OsamodasSummonChargeRules.IsRankState(OsamodasSummonChargeRules.DepletedStateId));
            Assert.True(OsamodasSummonChargeRules.IsInvocationSpell(13998));
        }

        // The native whip only adds states, so a three-charge family keeps
        // ranks 1, 2 and 3 active at once. The effective rank (what the
        // invocation resolves and what the next whip overflows) is the
        // highest one, not the first state found in the table.
        [Fact]
        public void AccumulatedRanks_ReportTheHighestOwnedRank()
        {
            Assert.Equal(3, OsamodasSummonChargeRules.GetRank(
                new[] { TofuStates[0], TofuStates[1], TofuStates[2] }, OsamodasSummonFamily.Tofu));
            Assert.Equal(2, OsamodasSummonChargeRules.GetRank(
                new[] { TofuStates[0], TofuStates[1] }, OsamodasSummonFamily.Tofu));
            Assert.Equal(1, OsamodasSummonChargeRules.GetRank(
                new[] { TofuStates[0] }, OsamodasSummonFamily.Tofu));
            Assert.Equal(0, OsamodasSummonChargeRules.GetRank(
                new[] { BouftouStates[2] }, OsamodasSummonFamily.Tofu));
        }

        [Theory]
        [InlineData(OsamodasSummonFamily.Tofu, 14159)]
        [InlineData(OsamodasSummonFamily.Bouftou, 14160)]
        [InlineData(OsamodasSummonFamily.Crapaud, 14161)]
        [InlineData(OsamodasSummonFamily.Dragonnet, 14162)]
        public void InformoAscendantSpell_FollowsItsChargeFamily(
            OsamodasSummonFamily family,
            int expectedSpellId)
        {
            Assert.Equal(expectedSpellId,
                OsamodasSummonChargeRules.ResolveAscendantSpellId(
                    OsamodasSummonChargeRules.GetRankStates(family)));
        }

        [Fact]
        public void ApplyingARealChargeRank_ClearsTheDepletedMarker()
        {
            Assert.All(
                OsamodasSummonChargeRules.AllRankStateIds,
                stateId => Assert.True(
                    OsamodasSummonChargeRules.ShouldClearDepletedStateWhenApplying(stateId)));

            Assert.False(OsamodasSummonChargeRules.ShouldClearDepletedStateWhenApplying(
                OsamodasSummonChargeRules.DepletedStateId));
        }

        [Fact]
        public void ChargeHandlerAndSummonGate_AreWiredInTheServer()
        {
            var handler = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Summon", "OsamodasSummonCharges.cs");
            Assert.Contains("[EffectHandler(EffectsEnum.Effect_666)]", handler);
            Assert.Contains("ConsumeSpellId", handler);

            var summon = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Summon", "Summon.cs");
            Assert.Contains("MatchesCasterCriteria()", summon);
            Assert.Contains("entry is StateCriterion state && state.Caster", summon);

            var castSpell = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Others", "CastSpell.cs");
            Assert.Contains("Effect_2794", castSpell);
            Assert.Contains("Caster.CastAutoSpell(new Spell(subSpellId, subSpellLevel), TargetedCell)", castSpell);
        }

        // The charge guard has to stay reachable from the planner veto, or the
        // Osamodas silently goes back to feeding the hidden whip past the cap.
        [Fact]
        public void OsamodasChargeGuard_IsWiredInThePolicy()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");
            Assert.Contains("IsChargeGrantingDamageSpell(candidate.SpellId)", policy);
            Assert.Contains("CanSpendChargeGrantingDamage(ResolvePreferredFamilyRank(ctx))", policy);
            Assert.Contains("ShouldDeferInvocationForCharge(", policy);
        }

        [Fact]
        public void InformoBrain_IsRegisteredAndIncludedInTheExplicitWorldServerProject()
        {
            var brain = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Summons", "Osamodas", "InformoBrain.cs");
            Assert.Contains("[BrainIdentifier(5813)]", brain);
            Assert.Contains("Fighter.CastSpell", brain);

            var project = ReadRepositoryFile(
                "server", "stump.server.worldserver", "stump.server.worldserver.csproj");
            Assert.Contains(
                "AI\\Fights\\Brain\\Custom\\Summons\\Osamodas\\InformoBrain.cs",
                project);
        }

        static string ReadWorldServerFile(params string[] parts)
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

        static string ReadRepositoryFile(params string[] parts)
        {
            var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var path = Path.Combine(directory.FullName, Path.Combine(parts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}
