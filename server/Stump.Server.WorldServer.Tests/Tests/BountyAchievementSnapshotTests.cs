using System;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyAchievementSnapshotTests
    {
        [Fact]
        public void Snapshot_AggregatesAllBountyCriterionValuesFromOneDataset()
        {
            var completions = new[]
            {
                Completion(1, 18, 442, 0, "COMMON"),
                Completion(2, 18, 442, 2, "RARE"),
                Completion(3, 19, 443, 2, "EPIC")
            };
            var reputations = new[]
            {
                new BountyZoneReputationRecord { AreaId = 18, ReputationXp = BountyReputationService.GetXpForRank(4) }
            };

            var snapshot = new BountyAchievementSnapshot(completions, reputations);

            Assert.Equal(3, snapshot.Total);
            Assert.Equal(2, snapshot.CountByArea(18));
            Assert.Equal(3, snapshot.CountByAreas(new[] { 18, 19 }));
            Assert.Equal(2, snapshot.CountByAreas(new[] { 18, 18 }));
            Assert.Equal(2, snapshot.CountBySubArea(442));
            Assert.Equal(2, snapshot.CountByObjectiveType(2));
            Assert.Equal(2, snapshot.CountByMinimumRarity(1));
            Assert.Equal(1, snapshot.CountByMinimumRarity(2));
            Assert.Equal(4, snapshot.GetReputationRank(18));
            Assert.Equal(0, snapshot.GetReputationRank(999));
        }

        private static BountyContractCompletionRecord Completion(int id, int areaId, int subAreaId,
            int objectiveType, string rarity)
        {
            return new BountyContractCompletionRecord
            {
                Id = id,
                CharacterId = 986,
                ContractSlotId = 500 + id,
                AreaId = areaId,
                SubAreaId = subAreaId,
                ObjectiveType = objectiveType,
                Rarity = rarity,
                CompletedAt = DateTime.UtcNow
            };
        }
    }
}
