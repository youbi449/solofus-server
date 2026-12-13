using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerEnemyTargetSelectionTests
    {
        [Fact]
        public void SelectPreferredLegalEnemyTargets_KeepsNormalFighterWhenBothTargetsAreLegal()
        {
            var targets = new[] { "normal", "summon" };

            var selected = AdventurerActions.SelectPreferredLegalEnemyTargets(
                targets,
                target => target == "summon",
                target => true);

            Assert.Equal(new[] { "normal" }, selected);
        }

        [Fact]
        public void SelectPreferredLegalEnemyTargets_UsesSummonWhenNormalFighterIsNotLegal()
        {
            var targets = new[] { "normal", "summon" };

            var selected = AdventurerActions.SelectPreferredLegalEnemyTargets(
                targets,
                target => target == "summon",
                target => target == "summon");

            Assert.Equal(new[] { "summon" }, selected);
        }

        [Fact]
        public void SelectPreferredLegalEnemyTargets_ReturnsNothingWhenNoTargetIsLegal()
        {
            var targets = new[] { "normal", "summon" };

            var selected = AdventurerActions.SelectPreferredLegalEnemyTargets(
                targets,
                target => target == "summon",
                target => false);

            Assert.Empty(selected);
        }
    }
}
