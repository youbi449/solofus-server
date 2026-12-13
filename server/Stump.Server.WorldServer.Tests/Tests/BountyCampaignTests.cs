using System;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyCampaignTests
    {
        [Theory]
        [InlineData(1)]
        [InlineData(70)]
        [InlineData(200)]
        public void Missions_HaveDifferentTargetPatternsAndBoundedTotalEffort(int level)
        {
            for (var chapter = 1; chapter <= 3; chapter++)
            {
                Assert.Equal(1, BountyCampaign.GetTargetCount(chapter, 0));
                Assert.InRange(BountyCampaign.GetTargetCount(chapter, 1), 2, 3);
                Assert.Equal(1, BountyCampaign.GetTargetCount(chapter, 2));
                for (var slot = 0; slot < 3; slot++)
                    Assert.InRange(BountyCampaign.GetKillBudget(level, chapter, slot), 3, 10);
                Assert.True(BountyCampaign.GetKillBudget(level, chapter, 2)
                    < BountyCampaign.GetKillBudget(level, chapter, 1));
            }
        }

        [Fact]
        public void Completion_RejectsStaleChapterWrongOwnerAndDuplicateFinale()
        {
            var state = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 9, 0, 1);
            var finale = new BountySlotRecord { CharacterId = 1, SeriesBatch = 4,
                CycleRoute = BountyHuntingSeriesService.FinalSlotMarker };
            Assert.True(BountyCampaign.CanComplete(state, finale));
            Assert.False(BountyCampaign.CanComplete(state.With(step: 10), finale));
            Assert.False(BountyCampaign.CanComplete(state.With(step: 6), finale));
            finale.CharacterId = 2;
            Assert.False(BountyCampaign.CanComplete(state, finale));
        }

        [Fact]
        public void CampaignOffers_SurviveAbsenceWithoutChangingOtherCategories()
        {
            var slot = new BountySlotRecord { Status = BountySlotStatus.Available,
                ExpiresAt = DateTime.UtcNow.AddDays(-10), CycleRoute = BountyHuntingSeriesService.SlotMarker };
            Assert.False(slot.IsExpired);
            slot.CycleRoute = null;
            Assert.True(slot.IsExpired);
        }

        [Fact]
        public void CompletedCampaign_RemainsCompleteAndDisplaysItsEarnedDistinction()
        {
            var state = new BountyHuntingSeriesState(1, 18, 7, 100, 10, 20, 10, 0, 1);
            Assert.True(BountyHuntingSeriesService.AdvanceNormal(state).IsComplete);
            var overlay = BountyHuntingSeriesService.BuildOverlayEntry(state, "Bouftous", "A", "B", "Donjon Bouftou");
            Assert.True((bool)overlay["complete"]);
            Assert.Equal(10, overlay["current"]);
            Assert.Equal(BountyCampaign.ScoutTitle, overlay["titleReward"]);
        }

        [Fact]
        public void CampaignMultipliers_StayModest()
        {
            for (var chapter = 1; chapter <= 4; chapter++)
                Assert.InRange(BountyCompletionRewardService.GetHuntingSeriesRewardMultiplier(chapter), 1d, 1.35d);
        }
    }
}
