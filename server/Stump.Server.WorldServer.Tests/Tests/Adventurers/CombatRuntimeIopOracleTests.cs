using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class CombatRuntimeIopOracleTests
    {
        [Theory]
        [InlineData(-2)]
        [InlineData(31725002)]
        public void FastDamagePayoff_AcceptsEnemySpellBeforeItsForcedSlideAndDamageMessage(long enemyId)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Element = ElementType.Water
            };
            var actions = new List<CombatRuntimeAction>
            {
                new CombatRuntimeAction { Kind = "spell", ActorId = -1, TargetId = -1, SpellId = 153 },
                new CombatRuntimeAction { Kind = "move", ActorId = -1, Display = "move actor=-1 endCell=216 steps=4" },
                new CombatRuntimeAction { Kind = "spell", ActorId = -1, TargetId = enemyId, SpellId = 410 },
                new CombatRuntimeAction { Kind = "move", ActorId = -1, Display = "slide source=-1 target=-1 startCell=216 endCell=203" },
                new CombatRuntimeAction { Kind = "lifeLost", ActorId = -1, TargetId = enemyId, Loss = 411 }
            };

            Assert.True(CombatRuntimeRules.HasFastDamagePayoff(run, actions, 0));
        }

        [Fact]
        public void FastDamagePayoff_AcceptsAirDivineDamageAfterPuissance()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Element = ElementType.Air
            };
            var actions = new List<CombatRuntimeAction>
            {
                new CombatRuntimeAction { Kind = "spell", ActorId = -1, TargetId = -1, SpellId = 153 },
                new CombatRuntimeAction { Kind = "move", ActorId = -1, Display = "move actor=-1 endCell=230 steps=3" },
                new CombatRuntimeAction { Kind = "spell", ActorId = -1, TargetId = -1, SpellId = 145 },
                new CombatRuntimeAction { Kind = "lifeLost", ActorId = -1, TargetId = -2, Loss = 313 }
            };

            Assert.True(CombatRuntimeRules.HasFastDamagePayoff(run, actions, 0));
        }
    }
}
