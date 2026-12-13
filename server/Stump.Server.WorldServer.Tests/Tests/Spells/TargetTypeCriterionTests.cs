using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class TargetTypeCriterionTests
    {
        [Fact]
        public void TortorugaMaskRecognizesACompanionAsAnAlly()
        {
            Assert.True(TargetTypeCriterion.MatchesAllyActorType(
                SpellTargetType.ALLY_MONSTER,
                typeof(CompanionActor)));
            Assert.True(TargetTypeCriterion.MatchesAllyActorType(
                SpellTargetType.ALLY_COMPANION,
                typeof(CompanionActor)));
            Assert.False(TargetTypeCriterion.MatchesAllyActorType(
                SpellTargetType.ALLY_PLAYER,
                typeof(CompanionActor)));
        }

        [Fact]
        public void EnemyCompanionMasksStaySeparateFromAllyMasks()
        {
            Assert.True(TargetTypeCriterion.MatchesEnemyActorType(
                SpellTargetType.ENEMY_COMPANION,
                typeof(CompanionActor)));
            Assert.False(TargetTypeCriterion.MatchesEnemyActorType(
                SpellTargetType.ENEMY_PLAYER,
                typeof(CompanionActor)));
        }
    }
}
