using System.Collections.Generic;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Spells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class SpellStateCriterionTests
    {
        [Fact]
        public void EmptyAndNullCriteriaAreSatisfied()
        {
            bool result;

            Assert.True(SpellStateCriterion.TryEvaluate(string.Empty, state => false, out result));
            Assert.True(result);
            Assert.True(SpellStateCriterion.TryEvaluate("null", state => false, out result));
            Assert.True(result);
        }

        [Fact]
        public void AndHasPriorityOverOrAndParenthesesOverrideIt()
        {
            var states = new HashSet<int> { 3 };
            bool result;

            Assert.True(SpellStateCriterion.TryEvaluate("HS=3|HS=18&HS=19", states.Contains, out result));
            Assert.True(result);
            Assert.True(SpellStateCriterion.TryEvaluate("(HS=3|HS=18)&HS!19", states.Contains, out result));
            Assert.True(result);
            Assert.True(SpellStateCriterion.TryEvaluate("HS=18|HS=3&HS!19", states.Contains, out result));
            Assert.True(result);
        }

        [Fact]
        public void InvalidCriteriaFailClosed()
        {
            bool result;

            Assert.False(SpellStateCriterion.TryEvaluate("HS=", state => false, out result));
            Assert.False(result);
            Assert.False(SpellStateCriterion.TryEvaluate("HS=3&", state => true, out result));
            Assert.False(result);
            Assert.False(SpellStateCriterion.TryEvaluate("HS=3 trailing", state => true, out result));
            Assert.False(result);
        }

        [Fact]
        public void RequiredStateDetectionIgnoresForbiddenStateAtoms()
        {
            Assert.True(SpellStateCriterion.ContainsRequiredState("HS!7&HS=41", 41));
            Assert.False(SpellStateCriterion.ContainsRequiredState("HS!7", 7));
        }

        [Fact]
        public void LegacyAuthorizedStateCsvDoesNotParseModernCriterionAsIntegers()
        {
            var level = new SpellLevelTemplate
            {
                StatesAuthorizedCSV = "HS=3|(HS=3531&HS!1&HS!534&HS!661&HS!8)"
            };

            Assert.Empty(level.StatesAuthorized);

            level.StatesAuthorizedCSV = "3, 8";
            Assert.Equal(new[] { 3, 8 }, level.StatesAuthorized);
        }
    }
}
