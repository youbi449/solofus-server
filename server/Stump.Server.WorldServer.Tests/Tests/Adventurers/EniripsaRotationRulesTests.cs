using System;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class EniripsaRotationRulesTests
    {
        [Fact]
        public void LapinoAdvisorRunsBeforeTheGenericRotation()
        {
            var registry = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "AdventurerMechanicRegistry.cs");
            var advisor = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "EniripsaLapinoAdvisor.cs");

            Assert.Contains("PlayableBreedEnum.Eniripsa, new EniripsaLapinoAdvisor()", registry);
            Assert.Contains("LapinoSpells = { 25795 }", advisor);
            Assert.Contains("lapino_priority summon before rotation", advisor);
            Assert.Contains("HasOwnedLapino(ctx)", advisor);
        }
        [Fact]
        public void Fire_DominantElementSpells_UseFireAttacks()
        {
            AssertElementSpells(AdventurerElement.Fire, 25858, 25857, 25856, 25860, 25862, 25861);
        }

        [Fact]
        public void Water_DominantElementSpells_UseWaterAttacks()
        {
            AssertElementSpells(AdventurerElement.Water, 25870, 25872, 25871, 25876, 25873, 25875, 13217);
        }

        [Fact]
        public void Earth_DominantElementSpells_UseEarthAttacks()
        {
            AssertElementSpells(AdventurerElement.Earth, 25867, 25869, 25865, 25868, 25863, 25864, 25866);
        }

        [Fact]
        public void Air_DominantElementSpells_UseAirAttacks()
        {
            AssertElementSpells(AdventurerElement.Air, 25877, 25878, 25879, 25882, 25880, 25881, 25883);
        }

        private static void AssertElementSpells(AdventurerElement element, params int[] expected)
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, element);

            Assert.Equal(expected, BreedElementPriorityRegistry.GetDominantElementSpells(ctx).ToArray());
        }

        [Fact]
        public void UnknownElement_HasNoDominantAttackFallback()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Unknown);

            Assert.Empty(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
        }

        [Fact]
        public void FirePlanner_PrefersDominantDamageEvenWhenWaterHasHigherBaseDamage()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Fire);
            var planner = new AdventurerPlanner();
            var fire = CreateDamageCandidate(25858, ElementType.Fire, 20);
            var water = CreateDamageCandidate(25873, ElementType.Water, 100);

            var ranked = planner.RankCandidates(
                ctx,
                AdventurerCombatRole.Healer,
                new[] { water, fire });

            Assert.Contains(fire, ranked);
            Assert.Equal(fire, ranked.First());
            Assert.DoesNotContain(water, ranked);
        }

        [Fact]
        public void FirePlanner_RejectsNonLethalWaterDamageWhenNoFireDamageIsCastable()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Fire);
            var planner = new AdventurerPlanner();
            var unavailableFire = CreateDamageCandidate(25858, ElementType.Fire, 100);
            unavailableFire.RejectionReason = "no legal cast plan";
            var water = CreateDamageCandidate(25873, ElementType.Water, 20);

            var ranked = planner.RankCandidates(
                ctx,
                AdventurerCombatRole.Healer,
                new[] { unavailableFire, water });

            Assert.DoesNotContain(water, ranked);
            Assert.DoesNotContain(unavailableFire, ranked);
        }

        [Fact]
        public void FirePlanner_KeepsSupportAlongsideDominantDamage()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Fire);
            var planner = new AdventurerPlanner();
            var fire = CreateDamageCandidate(25858, ElementType.Fire, 20);
            var water = CreateDamageCandidate(25873, ElementType.Water, 100);
            var lapino = new AdventurerCandidate
            {
                SpellId = 25795,
                Semantic = new SpellSemantic(),
                IsSummon = true,
                UtilityPayoffScore = 100
            };

            var ranked = planner.RankCandidates(
                ctx,
                AdventurerCombatRole.Healer,
                new[] { water, lapino, fire });

            Assert.Contains(lapino, ranked);
            Assert.Contains(fire, ranked);
            Assert.DoesNotContain(water, ranked);
        }

        [Fact]
        public void EniripsaMovement_DoesNotSeekEnemyContact()
        {
            var policy = new EniripsaAdventurerPolicy();

            Assert.False(policy.MovementPolicy.AllowsEnemyContact);
            Assert.Equal(3, policy.MovementPolicy.PreferredMinDistance);
            Assert.Equal(6, policy.MovementPolicy.PreferredMaxDistance);
        }

        [Fact]
        public void EniripsaMovement_AirStaysCloserForCasterHealZone()
        {
            var policy = new EniripsaAdventurerPolicy();
            policy.ConfigureMovementForElement(AdventurerElement.Air);

            Assert.Equal(2, policy.MovementPolicy.PreferredMinDistance);
            Assert.Equal(4, policy.MovementPolicy.PreferredMaxDistance);
            Assert.Equal(0d, policy.MovementPolicy.AllySpacingWeight);
        }

        [Fact]
        public void EniripsaMovement_WaterKeepsSupportBandAroundHitTargetHeals()
        {
            var policy = new EniripsaAdventurerPolicy();
            policy.ConfigureMovementForElement(AdventurerElement.Water);

            Assert.Equal(3, policy.MovementPolicy.PreferredMinDistance);
            Assert.Equal(6, policy.MovementPolicy.PreferredMaxDistance);
            Assert.Equal(4d, policy.MovementPolicy.AllySpacingWeight);
        }

        [Theory]
        [InlineData(true, false, true)]
        [InlineData(false, true, true)]
        [InlineData(false, false, false)]
        public void Sram_Invisibility_OnlyForTackleEscapeOrTrapFollowUp(
            bool enemyAdjacent,
            bool canFollowWithTrap,
            bool expected)
        {
            Assert.Equal(
                expected,
                Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics.SramTrapAdvisor.ShouldProposeInvisibility(
                    enemyAdjacent,
                    canFollowWithTrap));
        }

        [Fact]
        public void AirCasterHealBonus_ScalesWithMissingHpAroundCaster()
        {
            Assert.Equal(0d, EniripsaTacticalRules.GetAirCasterHealBonus(0));
            Assert.True(EniripsaTacticalRules.GetAirCasterHealBonus(100) >= 178d);
            Assert.Equal(2, EniripsaTacticalRules.AirCasterHealRadius);
        }

        [Fact]
        public void Lapino_WhenNoneIsOwned_HasMaximumPriority()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = 25795,
                IsSummon = true,
                Priority = AdventurerCandidatePriority.StrongImmediate
            };

            var score = new EniripsaAdventurerPolicy().ScoreCandidate(ctx, candidate);

            Assert.Equal(AdventurerCandidatePriority.Emergency, candidate.Priority);
            Assert.True(score >= 1000d);
        }

        [Fact]
        public void Lapino_IsAllowedAsAFirstTurnPressureOpener()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Eniripsa, AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = 25795,
                IsSummon = true
            };

            Assert.True(AdventurerPlanner.IsBreedPressureSetup(ctx, candidate));
        }

        [Fact]
        public void Lapino_IsAllowedToMoveBeforeItsFirstCast()
        {
            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("isEniripsaLapino", planner);
            Assert.Contains("&& !isEniripsaLapino", planner);
        }

        [Fact]
        public void MotStimulant_IsCastOnActorsAndOnlySummonsOnAFreeCell()
        {
            Assert.True(EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(25742));
            Assert.False(EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(25795));

            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(facts.SpellId)", planner);
        }

        [Fact]
        public void StimulatingWord_RejectsSummonsExceptTheOwnedLapino()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EniripsaAdventurerPolicy.cs");
            var rules = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "SpecialSpellRuleRegistry.cs");

            Assert.Contains("IsOwnedLapino(ctx, ally)", policy);
            Assert.Contains("!ally.IsSummoned()", policy);
            Assert.Contains("EniripsaAdventurerPolicy.IsOwnedLapino(ctx, candidate.Target)", rules);
            Assert.Contains("|| !candidate.Target.IsSummoned()", rules);
        }

        [Fact]
        public void StimulatingWord_ZoneIsTwoCellsAroundItsTarget()
        {
            Assert.Equal(2, EniripsaTacticalRules.StimulatingWordRadius);

            var center = new MapPoint(10, 5);
            var positions = new[]
            {
                new MapPoint(10, 7),
                new MapPoint(12, 5),
                new MapPoint(8, 3),
                new MapPoint(13, 5)
            };

            Assert.Equal(2, EniripsaTacticalRules.CountStimulableAllies(positions, center));
        }

        [Fact]
        public void LapinoAdvisor_PrefersCellsCoveringTheMostAllies()
        {
            var advisor = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "EniripsaLapinoAdvisor.cs");

            Assert.Contains("EniripsaTacticalRules.CanReceiveStimulation", advisor);
            Assert.Contains("OrderByDescending(cell => EniripsaTacticalRules.CountStimulableAllies", advisor);
        }

        [Fact]
        public void DirectHealTargets_ExcludeSummonedActors()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EniripsaAdventurerPolicy.cs");

            var helperStart = policy.IndexOf("private static bool IsMeaningfulHealTarget", StringComparison.Ordinal);
            Assert.True(helperStart >= 0);
            var helper = policy.Substring(helperStart);

            Assert.Contains("!actor.IsSummoned()", helper);
        }

        [Fact]
        public void StimulatingWord_IsKeptWhenItHasAUsefulAllyTarget()
        {
            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("ctx.Breed == PlayableBreedEnum.Eniripsa", planner);
            Assert.Contains("candidate.SpellId == 25742", planner);
        }

        [Fact]
        public void MotAlternatif_OnAnEnemy_IsNotScoredAsHealingAnUnrelatedAlly()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EniripsaAdventurerPolicy.cs");
            var start = policy.IndexOf("private static double ScoreEnemyTarget", StringComparison.Ordinal);
            var end = policy.IndexOf("private static double ScoreFireHybridTarget", StringComparison.Ordinal);

            Assert.True(start >= 0 && end > start);
            var enemyScoring = policy.Substring(start, end - start);

            Assert.DoesNotContain("FireHybridSpells.Contains(spellId)", enemyScoring);
            Assert.Contains("ScoreWaterHealAroundTarget", enemyScoring);
        }

        private static AdventurerCandidate CreateDamageCandidate(
            int spellId,
            ElementType element,
            int damage)
        {
            var semantic = new SpellSemantic
            {
                SpellId = spellId,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = damage,
                Max = damage
            });

            return new AdventurerCandidate
            {
                SpellId = spellId,
                Semantic = semantic,
                IsDamage = true,
                EstimatedDamage = damage,
                TargetLifePoints = 1000
            };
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
