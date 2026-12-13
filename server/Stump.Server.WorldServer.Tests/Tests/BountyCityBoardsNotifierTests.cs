using Xunit;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyCityBoardsNotifierTests
    {
        [Fact]
        public void ShouldAnnounce_ExactlyAtFifty()
        {
            Assert.True(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(50, 1));
        }

        [Fact]
        public void ShouldAnnounce_MultiLevelJumpCrossingFifty()
        {
            Assert.True(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(52, 7));
        }

        [Fact]
        public void ShouldAnnounce_NotBelowFifty()
        {
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(49, 1));
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(35, 5));
        }

        [Fact]
        public void ShouldAnnounce_NotAboveFifty()
        {
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(51, 1));
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(120, 3));
        }

        [Fact]
        public void ShouldAnnounce_IgnoresLevelLoss()
        {
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(49, -1));
            Assert.False(BountyCityBoardsNotifier.ShouldAnnounceOnLevelUp(50, 0));
        }

        [Fact]
        public void RecruitmentMessage_PointsToCapitalMilitias()
        {
            var message = BountyCityBoardsNotifier.RecruitmentMessage;

            Assert.False(string.IsNullOrWhiteSpace(message));
            Assert.Contains("50", message);
            Assert.Contains("Bonta", message);
            Assert.Contains("Brakmar", message);
            Assert.Contains("Milice", message);
        }
    }
}
