using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.Dungeon;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyHuntingSeriesTests
    {
        [Fact]
        public void TrySelectInitial_PrefersAFamilySharedByTwoSubAreas()
        {
            var candidates = new[]
            {
                new BountyHuntingSeriesSubArea(10, 20, new[]
                {
                    new BountyHuntingSeriesMonster(100, 7),
                    new BountyHuntingSeriesMonster(101, 7),
                    new BountyHuntingSeriesMonster(200, 9)
                }),
                new BountyHuntingSeriesSubArea(20, 25, new[]
                {
                    new BountyHuntingSeriesMonster(110, 7),
                    new BountyHuntingSeriesMonster(111, 7),
                    new BountyHuntingSeriesMonster(300, 12)
                }),
                new BountyHuntingSeriesSubArea(30, 30, new[]
                {
                    new BountyHuntingSeriesMonster(400, 15)
                })
            };

            Assert.True(BountyHuntingSeriesService.TrySelectInitial(
                1, 18, candidates, new Random(7), out var state));

            Assert.Equal(7, state.MainFamilyId);
            Assert.NotEqual(state.SubAreaAId, state.SubAreaBId);
            Assert.Contains(state.SubAreaAId, new[] { 10, 20 });
            Assert.Contains(state.SubAreaBId, new[] { 10, 20 });
            Assert.Equal(0, state.Step);
            Assert.Equal(1, state.CurrentChapter);
        }

        [Fact]
        public void TrySelectInitial_RejectsAnInvalidDrawBeforeItCanBePersisted()
        {
            var candidates = new[]
            {
                new BountyHuntingSeriesSubArea(10, 20,
                    new[] { new BountyHuntingSeriesMonster(100, 7) })
            };

            Assert.False(BountyHuntingSeriesService.TrySelectInitial(
                1, 18, candidates, new Random(7), out var state));
            Assert.Null(state);
        }

        [Fact]
        public void TrySelectInitial_RejectsTwoSubAreasWithoutAnyKnownFamily()
        {
            var candidates = new[]
            {
                new BountyHuntingSeriesSubArea(10, 20,
                    new[] { new BountyHuntingSeriesMonster(100, 0) }),
                new BountyHuntingSeriesSubArea(20, 20,
                    new[] { new BountyHuntingSeriesMonster(200, 0) })
            };

            Assert.False(BountyHuntingSeriesService.TrySelectInitial(
                1, 18, candidates, new Random(7), out var state));
            Assert.Null(state);
        }

        [Fact]
        public void TrySelectInitial_FallsBackToTwoOpenSubAreasWithDifferentFamilies()
        {
            var candidates = new[]
            {
                new BountyHuntingSeriesSubArea(10, 20,
                    new[] { new BountyHuntingSeriesMonster(100, 7) }),
                new BountyHuntingSeriesSubArea(20, 25,
                    new[] { new BountyHuntingSeriesMonster(200, 9) })
            };

            Assert.True(BountyHuntingSeriesService.TrySelectInitial(
                1, 18, candidates, new Random(7), out var state));
            Assert.NotNull(state);
            Assert.NotEqual(state.SubAreaAId, state.SubAreaBId);
            Assert.Contains(state.SubAreaAId, new[] { 10, 20 });
            Assert.Contains(state.SubAreaBId, new[] { 10, 20 });

            var primary = candidates.Single(candidate => candidate.SubAreaId == state.SubAreaAId);
            Assert.Contains(state.MainFamilyId, primary.Monsters.Select(monster => monster.FamilyId));
            Assert.Contains(state.MainMonsterId, primary.Monsters.Select(monster => monster.MonsterId));
        }

        [Fact]
        public void SelectFinalDungeon_PrefersRelatedDungeonBeforeLevelFallback()
        {
            var related = new[] { MakeDungeon(1, 10) };
            var area = new[] { MakeDungeon(2, 30) };
            var all = new[] { MakeDungeon(3, 70) };

            var selected = BountyHuntingSeriesService.SelectFinalDungeon(
                75, related, area, all, new Random(7));

            Assert.NotNull(selected);
            Assert.Equal(1, selected.Id);
        }

        [Fact]
        public void SelectFinalDungeon_PrefersRecruiterAreaExactBracket()
        {
            var area = new[] { MakeDungeon(2, 70), MakeDungeon(4, 30) };
            var all = new[] { MakeDungeon(3, 70) };

            var selected = BountyHuntingSeriesService.SelectFinalDungeon(
                75, null, area, all, new Random(7));

            Assert.NotNull(selected);
            Assert.Equal(2, selected.Id);
        }

        [Fact]
        public void SelectFinalDungeon_UsesGlobalExactBracketWhenAreaHasNone()
        {
            var area = new[] { MakeDungeon(2, 30) };
            var all = new[] { MakeDungeon(3, 70) };

            var selected = BountyHuntingSeriesService.SelectFinalDungeon(
                75, null, area, all, new Random(7));

            Assert.NotNull(selected);
            Assert.Equal(3, selected.Id);
        }

        [Fact]
        public void SelectFinalDungeon_UsesNearestRecruiterAreaFallbackBeforeGlobalFallback()
        {
            var area = new[] { MakeDungeon(2, 50) };
            var all = new[] { MakeDungeon(3, 90) };

            var selected = BountyHuntingSeriesService.SelectFinalDungeon(
                75, null, area, all, new Random(7));

            Assert.NotNull(selected);
            Assert.Equal(2, selected.Id);
        }

        [Fact]
        public void SelectFinalDungeon_ReturnsNullOnlyWhenNoPlayableDungeonExists()
        {
            var selected = BountyHuntingSeriesService.SelectFinalDungeon(
                75, null, null, new[] { new DungeonRecord { Id = 1, OptimalPlayerLevel = 70 } },
                new Random(7));

            Assert.Null(selected);
        }

        [Fact]
        public void AdvanceNormal_CompletesThreeContractsBeforeOpeningTheNextChapter()
        {
            var state = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 0, 0);

            state = BountyHuntingSeriesService.AdvanceNormal(state);
            Assert.Equal(1, state.Step);
            Assert.Equal(1, state.CompletedInChapter);
            Assert.Equal(1, state.CurrentChapter);

            state = BountyHuntingSeriesService.AdvanceNormal(state);
            Assert.Equal(2, state.Step);
            Assert.Equal(2, state.CompletedInChapter);

            state = BountyHuntingSeriesService.AdvanceNormal(state);
            Assert.Equal(3, state.Step);
            Assert.Equal(0, state.CompletedInChapter);
            Assert.Equal(2, state.CurrentChapter);
            Assert.True(state.ChapterJustCompleted);
        }

        [Fact]
        public void AdvanceNormal_DoesNotAdvanceTheFinale()
        {
            var state = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 9, 0);

            Assert.Same(state, BountyHuntingSeriesService.AdvanceNormal(state));
        }

        [Fact]
        public void CanReplaceNormalContract_OnlyForTheCurrentChapter()
        {
            var chapterOne = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 2, 2);
            var chapterTwo = chapterOne.With(step: 3, completedInChapter: 0);
            var finale = chapterOne.With(step: 9, completedInChapter: 0);

            Assert.True(BountyHuntingSeriesService.CanReplaceNormalContract(chapterOne, 1));
            Assert.False(BountyHuntingSeriesService.CanReplaceNormalContract(chapterOne, 2));
            Assert.True(BountyHuntingSeriesService.CanReplaceNormalContract(chapterTwo, 2));
            Assert.False(BountyHuntingSeriesService.CanReplaceNormalContract(finale, 4));
        }

        [Fact]
        public void HuntingDifficulty_IncreasesByQuantityAndVarianceAcrossChapters()
        {
            Assert.True(BountyHuntingSeriesService.GetMinimumKillCount(20, 1)
                < BountyHuntingSeriesService.GetMinimumKillCount(20, 2));
            Assert.True(BountyHuntingSeriesService.GetMinimumKillCount(20, 2)
                < BountyHuntingSeriesService.GetMinimumKillCount(20, 3));
            Assert.True(BountyHuntingSeriesService.GetTargetVariance(1)
                < BountyHuntingSeriesService.GetTargetVariance(2));
            Assert.True(BountyHuntingSeriesService.GetTargetVariance(2)
                < BountyHuntingSeriesService.GetTargetVariance(3));
            Assert.True(BountyHuntingSeriesService.GetFinalKillBudget(20)
                > BountyHuntingSeriesService.GetFinalKillBudget(20, 3));
        }

        [Fact]
        public void HuntingSeriesRewards_IncreaseByChapter()
        {
            Assert.True(BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(1)
                < BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(2));
            Assert.True(BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(2)
                < BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(3));
            Assert.True(BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(3)
                < BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(4));
        }

        [Fact]
        public void Overlay_ShowsTheDestinationFromTheStart()
        {
            var hidden = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 3, 0);
            var hiddenOverlay = BountyHuntingSeriesService.BuildOverlayEntry(
                hidden, "Bouftous", "Forêt d'Astrub", "Plaine des Bouftous", "Donjon Bouftou");

            Assert.Equal("series", hiddenOverlay["nextKind"]);
            Assert.Equal("Chapitre 2", hiddenOverlay["chapterLabel"]);
            Assert.True((bool)hiddenOverlay["finalRevealed"]);
            Assert.Equal("Donjon Bouftou", hiddenOverlay["finalPreview"]);
            Assert.False((bool)hiddenOverlay["rerollAllowed"]);

            var revealed = hidden.With(step: 6);
            var revealedOverlay = BountyHuntingSeriesService.BuildOverlayEntry(
                revealed, "Bouftous", "Forêt d'Astrub", "Plaine des Bouftous", "Donjon Bouftou");

            Assert.True((bool)revealedOverlay["finalRevealed"]);
            Assert.Equal("Donjon Bouftou", revealedOverlay["finalPreview"]);
        }

        [Fact]
        public void AdvanceNormal_MapsEveryCompletedContractToTheExpectedChapter()
        {
            var state = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 0, 0);
            var chapters = new List<int>();

            for (var i = 0; i < 9; i++)
            {
                state = BountyHuntingSeriesService.AdvanceNormal(state);
                chapters.Add(state.CurrentChapter);
            }

            Assert.Equal(new[] { 1, 1, 2, 2, 2, 3, 3, 3, 4 }, chapters);
            Assert.True(state.IsFinale);
        }

        [Theory]
        [InlineData(0, false, false, false)]
        [InlineData(141, false, false, true)]
        [InlineData(78, false, false, false)]
        [InlineData(9, true, false, false)]
        [InlineData(9, false, true, false)]
        public void IsBountyEligibleRace_RejectsSummonTemplates(int raceId, bool isBoss,
            bool isMiniBoss, bool expected)
        {
            Assert.Equal(expected, BountySlotManager.IsBountyEligibleRace(raceId, isBoss, isMiniBoss));
        }

        [Fact]
        public void HasUsableHuntingSeriesPools_RequiresBothSubAreasToKeepMonsters()
        {
            Assert.True(BountySlotManager.HasUsableHuntingSeriesPools(
                new[] { 971, 972 }, new[] { 4046 }));

            Assert.False(BountySlotManager.HasUsableHuntingSeriesPools(
                new[] { 971, 972 }, new int[0]));

            Assert.False(BountySlotManager.HasUsableHuntingSeriesPools(
                null, new[] { 971 }));
        }

        private static DungeonRecord MakeDungeon(int id, int optimalLevel)
        {
            return new DungeonRecord
            {
                Id = id,
                OptimalPlayerLevel = optimalLevel,
                EntranceMapId = id + 1000,
                MapIds = new[] { id + 2000 }
            };
        }
    }
}
