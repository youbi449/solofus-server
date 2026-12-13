using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.DofusProtocol.Enums;
using System;
using System.Collections.Generic;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class CombatRuntimeOptionsTests
    {
        [Fact]
        public void FromArgs_ParsesSmartPrepPlacementFlag()
        {
            var options = CombatRuntimeOptions.FromArgs(new[] { "--smart-prep-placement" });
            Assert.True(options.SmartPrepPlacement);

            var off = CombatRuntimeOptions.FromArgs(new string[0]);
            Assert.False(off.SmartPrepPlacement);
        }

        [Fact]
        public void FromArgs_ParsesOsamodasInformoTransformScenario()
        {
            var options = CombatRuntimeOptions.FromArgs(
                new[] { "--osamodas-informo-transform" });

            Assert.Equal("osamodas-informo-transform", options.Scenario);
            Assert.True(CombatRuntimeScenario.IsOsamodasScenario(options.Scenario));
            Assert.True(CombatRuntimeScenario.IsOsamodasInformoTransform(options.Scenario));
        }

        [Fact]
        public void ParseBatchRequests_ParsesSeveralIndependentRuns()
        {
            var requests = CombatRuntimeCli.ParseBatchRequests(
                "[[\"--breed\",\"Sram\",\"--report-name\",\"one\"]," +
                "[\"--breed\",\"Eliotrope\",\"--report-name\",\"two\"]]");

            Assert.Equal(2, requests.Count);
            Assert.Equal("Sram", requests[0][1]);
            Assert.Equal("two", requests[1][3]);
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[[]]")]
        [InlineData("[null]")]
        public void ParseBatchRequests_RejectsEmptyBatches(string json)
        {
            Assert.Throws<ArgumentException>(
                () => CombatRuntimeCli.ParseBatchRequests(json));
        }

        [Fact]
        public void AggregateBatchVerdict_FailsWhenOneReportFails()
        {
            Assert.Equal(
                "fail",
                CombatRuntimeCli.AggregateBatchVerdict(new[] { "pass", "fail", "pass" }));
        }

        [Fact]
        public void AggregateBatchVerdict_PassesOnlyWhenEveryReportPasses()
        {
            Assert.Equal(
                "pass",
                CombatRuntimeCli.AggregateBatchVerdict(new[] { "pass", "pass" }));
        }

        [Fact]
        public void BatchStats_UsesOnlyPlayedCombatsForWinRate()
        {
            var stats = CombatRuntimeBatchStats.Build(
                new[] { "win", "win", "loss", "draw", "invalid" });

            Assert.Equal(5, stats.TotalRuns);
            Assert.Equal(4, stats.PlayedCombats);
            Assert.Equal(2, stats.Wins);
            Assert.Equal(1, stats.Losses);
            Assert.Equal(1, stats.Draws);
            Assert.Equal(1, stats.InvalidRuns);
            Assert.Equal(50d, stats.WinRatePercent);
        }

        [Fact]
        public void FromArgs_ParsesMonsterOpponentAndPlacementCells()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--breed", "Steamer",
                "--element", "Fire",
                "--level", "60",
                "--mode", "trace",
                "--monster-id", "1234",
                "--monster-grade", "2",
                "--adventurer-cell", "343",
                "--enemy-cell", "326",
                "--map", "177603586",
                "--turns", "10"
            });

            Assert.Equal("Steamer", options.BreedName);
            Assert.Equal("Fire", options.ElementName);
            Assert.Equal(60, options.Level);
            Assert.True(options.TraceMode);
            Assert.Equal(1234, options.MonsterId);
            Assert.Equal(2, options.MonsterGrade);
            Assert.Equal(343, options.AdventurerCellId);
            Assert.Equal(326, options.EnemyCellId);
            Assert.Equal(177603586, options.MapId);
            Assert.Equal(10, options.Turns);
        }

        [Fact]
        public void FromArgs_UsesKolizeumMapByDefault()
        {
            var options = CombatRuntimeOptions.FromArgs(new string[0]);

            Assert.Equal(177475586, options.MapId);
            Assert.Equal(0, options.RuntimeTimeoutMs);
        }

        [Fact]
        public void FromArgs_ParsesAndClonePreservesRuntimeTimeout()
        {
            var options = CombatRuntimeOptions.FromArgs(
                new[] { "--runtime-timeout-ms", "3000" });
            var clone = options.CloneFor(
                PlayableBreedEnum.Sram,
                ElementType.Fire,
                1);

            Assert.Equal(3000, options.RuntimeTimeoutMs);
            Assert.Equal(3000, clone.RuntimeTimeoutMs);
        }

        [Fact]
        public void FromArgs_ParsesAndClonePreservesAlternateVariantProfile()
        {
            var options = CombatRuntimeOptions.FromArgs(
                new[] { "--variant-profile", "alternate" });
            var clone = options.CloneFor(
                PlayableBreedEnum.Sram,
                ElementType.Air,
                1);

            Assert.True(options.UseAlternateVariants);
            Assert.Equal("alternate", options.VariantProfile);
            Assert.True(clone.UseAlternateVariants);
            Assert.Equal("alternate", clone.VariantProfile);
        }

        [Fact]
        public void CloneFor_PreservesMonsterOpponentAndPlacementCells()
        {
            var source = CombatRuntimeOptions.FromArgs(new[]
            {
                "--monster-id", "1234",
                "--monster-grade", "2",
                "--adventurer-cell", "343",
                "--enemy-cell", "326"
            });

            var clone = source.CloneFor(PlayableBreedEnum.Steamer, ElementType.Fire, 2);

            Assert.Equal(1234, clone.MonsterId);
            Assert.Equal(2, clone.MonsterGrade);
            Assert.Equal(343, clone.AdventurerCellId);
            Assert.Equal(326, clone.EnemyCellId);
        }

        [Fact]
        public void FromArgs_ParsesReplaySeed()
        {
            var options = CombatRuntimeOptions.FromArgs(new[] { "--seed", "42" });

            Assert.Equal(42, options.Seed);
        }

        [Fact]
        public void CloneFor_DerivesAReplaySeedForEachIteration()
        {
            var source = CombatRuntimeOptions.FromArgs(new[] { "--seed", "42" });
            var clone = source.CloneFor(PlayableBreedEnum.Steamer, ElementType.Fire, 2);

            Assert.Equal(43, clone.Seed);
        }

        [Fact]
        public void CloneFor_LeavesReplaySeedUnsetWhenNoBaseSeedWasRequested()
        {
            var source = CombatRuntimeOptions.FromArgs(new string[0]);

            Assert.Null(source.CloneFor(PlayableBreedEnum.Steamer, ElementType.Fire, 8).Seed);
        }

        [Fact]
        public void FromArgs_ParsesAdventurerOpponent()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--opponent-breed", "Iop",
                "--opponent-element", "Earth",
                "--opponent-level", "55",
                "--opponent-cell", "326"
            });

            Assert.True(options.AdventurerDuel);
            Assert.Equal("Iop", options.OpponentBreedName);
            Assert.Equal("Earth", options.OpponentElementName);
            Assert.Equal(55, options.OpponentLevel);
            Assert.Equal(326, options.OpponentCellId);
        }

        [Fact]
        public void CloneFor_PreservesAdventurerOpponent()
        {
            var source = CombatRuntimeOptions.FromArgs(new[]
            {
                "--opponent-breed", "Iop",
                "--opponent-element", "Earth",
                "--opponent-level", "55",
                "--opponent-cell", "326"
            });

            var clone = source.CloneFor(PlayableBreedEnum.Steamer, ElementType.Fire, 2);

            Assert.True(clone.AdventurerDuel);
            Assert.Equal("Iop", clone.OpponentBreedName);
            Assert.Equal("Earth", clone.OpponentElementName);
            Assert.Equal(55, clone.OpponentLevel);
            Assert.Equal(326, clone.OpponentCellId);
        }

        [Fact]
        public void FromArgs_ParsesTeamActorCounts()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--monster-id", "36",
                "--allied-monsters", "1",
                "--enemy-monsters", "2",
                "--allied-adventurers", "2",
                "--enemy-adventurers", "3"
            });

            Assert.Equal(1, options.AlliedMonsterCount);
            Assert.Equal(2, options.EffectiveEnemyMonsterCount);
            Assert.Equal(2, options.AlliedAdventurerCount);
            Assert.Equal(3, options.EffectiveEnemyAdventurerCount);
        }

        [Fact]
        public void CloneFor_PreservesTeamActorCounts()
        {
            var source = CombatRuntimeOptions.FromArgs(new[]
            {
                "--monster-id", "36",
                "--allied-monsters", "1",
                "--enemy-monsters", "2",
                "--allied-adventurers", "2",
                "--enemy-adventurers", "3"
            });

            var clone = source.CloneFor(PlayableBreedEnum.Feca, ElementType.Fire, 2);

            Assert.Equal(1, clone.AlliedMonsterCount);
            Assert.Equal(2, clone.EnemyMonsterCount);
            Assert.Equal(2, clone.AlliedAdventurerCount);
            Assert.Equal(3, clone.EnemyAdventurerCount);
        }

        [Fact]
        public void FromArgs_ParsesMixedThreeVersusThreeTeams()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--allied-team", "Xelor:Water:39,Huppermage:Water:39,Feca:Fire:39",
                "--enemy-team", "Roublard:Water:39,Sacrieur:Water:39,Iop:Earth:39"
            });

            var allies = options.ResolveAlliedTeam();
            var enemies = options.ResolveEnemyTeam();

            Assert.Equal(3, options.EffectiveAlliedAdventurerCount);
            Assert.Equal(3, options.EffectiveEnemyAdventurerCount);
            Assert.Equal(PlayableBreedEnum.Xelor, allies[0].Breed);
            Assert.Equal(ElementType.Water, allies[0].Element);
            Assert.Equal(39, allies[0].Level);
            Assert.Equal(PlayableBreedEnum.Feca, allies[2].Breed);
            Assert.Equal(PlayableBreedEnum.Roublard, enemies[0].Breed);
            Assert.Equal(PlayableBreedEnum.Iop, enemies[2].Breed);
        }

        [Fact]
        public void CloneFor_PreservesMixedTeams()
        {
            var source = CombatRuntimeOptions.FromArgs(new[]
            {
                "--allied-team", "Xelor:Water:39,Huppermage:Water:39,Feca:Fire:39",
                "--enemy-team", "Roublard:Water:39,Sacrieur:Water:39,Iop:Earth:39"
            });

            var clone = source.CloneFor(PlayableBreedEnum.Xelor, ElementType.Water, 2);

            Assert.Equal(source.AlliedTeam, clone.AlliedTeam);
            Assert.Equal(source.EnemyTeam, clone.EnemyTeam);
            Assert.Equal(3, clone.ResolveAlliedTeam().Count);
            Assert.Equal(3, clone.ResolveEnemyTeam().Count);
        }

        [Fact]
        public void RuntimeMetadata_ClassifiesShortRunsAsSmokeOnly()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--breed", "Cra",
                "--element", "Air",
                "--seed", "41",
                "--adventurer-cell", "343",
                "--enemy-cell", "326"
            });
            options.Breed = PlayableBreedEnum.Cra;
            options.Element = ElementType.Air;
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = ElementType.Air,
                MapId = options.MapId,
                OwnerCellId = 188,
                RequestedAdventurerCellId = 343,
                RequestedEnemyCellId = 326,
                Seed = 41
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -1,
                ActorBreed = "Cra",
                ActorElement = "Air"
            });

            CombatRuntimeReport.EnrichRunMetadata(run, options);

            Assert.Equal("SMOKE_ONLY", run.ProofClass);
            Assert.Equal("SMOKE_ONLY", run.TeamVerdict);
            Assert.Equal("Cra:Air:lvl60", run.AlliedComposition);
            Assert.Contains("map=", run.Placement);
            Assert.Equal(41, run.Seed);
            Assert.False(string.IsNullOrWhiteSpace(run.RulesVersion));
            Assert.False(string.IsNullOrWhiteSpace(run.WorldServerDllHash));
            Assert.Single(run.ActorVerdicts);
            Assert.Equal("SMOKE_ONLY", run.ActorVerdicts[0].Verdict);
        }

        [Fact]
        public void RuntimeReport_DoesNotCallSmokeOnlyRunPass()
        {
            var run = new CombatRuntimeRun { ProofClass = "SMOKE_ONLY" };

            Assert.Equal(
                "SMOKE_ONLY",
                CombatRuntimeReport.BuildVerdict(
                    new CombatRuntimeOptions(),
                    new[] { run },
                    new List<CombatRuntimeViolation>()));
        }

        [Fact]
        public void FromArgs_ParsesAndBoundsAdventurerLifePercent()
        {
            var parsed = CombatRuntimeOptions.FromArgs(new[]
            {
                "--adventurer-life-percent", "25"
            });
            var bounded = CombatRuntimeOptions.FromArgs(new[]
            {
                "--adventurer-life-percent", "150"
            });

            Assert.Equal(25, parsed.AdventurerLifePercent);
            Assert.Equal(100, bounded.AdventurerLifePercent);
        }

        [Fact]
        public void CloneFor_PreservesAdventurerLifePercent()
        {
            var source = CombatRuntimeOptions.FromArgs(new[]
            {
                "--adventurer-life-percent", "25"
            });

            var clone = source.CloneFor(PlayableBreedEnum.Eniripsa, ElementType.Fire, 2);

            Assert.Equal(25, clone.AdventurerLifePercent);
        }

        [Theory]
        [InlineData(100, 25, 75)]
        [InlineData(3, 25, 2)]
        [InlineData(1, 1, 0)]
        public void CalculateStartingDamageTaken_LeavesRequestedLifeWithMinimumOneHp(
            int maximumLife,
            int lifePercent,
            int expectedDamageTaken)
        {
            Assert.Equal(
                expectedDamageTaken,
                CombatRuntimeRunner.CalculateStartingDamageTaken(
                    maximumLife,
                    lifePercent));
        }
    }
}
