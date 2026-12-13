using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// ExpectimaxEvaluator pure-arithmetic contract: the answer discount and
    /// the net-score conversion are the two knobs that decide whether the
    /// expectimax pass can reorder plans. The tests pin the scaling so a
    /// future tuning cannot silently make the answer term dominant or dead.
    /// </summary>
    public sealed class ExpectimaxEvaluatorTests
    {
        [Fact]
        public void NetScoreIsUnchangedWithoutAnswer()
        {
            Assert.Equal(500d, ExpectimaxEvaluator.NetScore(500d, 0d, 5000d), 3);
            Assert.Equal(500d, ExpectimaxEvaluator.NetScore(500d, -20d, 5000d), 3);
        }

        [Fact]
        public void NetScorePenaltyMirrorsTheTradeScale()
        {
            // An answer worth 600 damage costs 210 score points — comparable
            // to a strong attack plan (~550), enough to punish exposed plans
            // without displacing real damage.
            var penalty = 500d - ExpectimaxEvaluator.NetScore(500d, 600d, 5000d);
            Assert.InRange(penalty, 150d, 260d);
        }

        [Fact]
        public void NetScorePenaltyIsCapped()
        {
            // Even a one-shot answer cannot wash out the plan score: the cap
            // keeps damage plans above pure safety plans.
            var penalty = 500d - ExpectimaxEvaluator.NetScore(500d, 5000d, 500d);
            Assert.Equal(260d, penalty, 3);
        }

        [Fact]
        public void LifePoolDoesNotInflateThePenalty()
        {
            // The trade conversion is life-independent: a small pool no
            // longer explodes the penalty (regression guard for the old
            // life-relative scaling).
            var penalty = 500d - ExpectimaxEvaluator.NetScore(500d, 600d, 10d);
            Assert.Equal(210d, penalty, 3);
        }
    }
}
