using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SteamerRuntimeOracleTests
    {
        [Fact]
        public void VerifiedGuardianSetupThatBeatsTheSimpleAttackIsNotReportedAsMissedDamage()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Pandawa,
                Element = ElementType.Earth
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -5,
                ActorName = "Urarn",
                ActorBreed = "Steamer",
                ActorElement = "Air",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 3203,
                DirectLegalDamageTargetId = -1,
                DirectLegalDamageMovementCost = 0,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 269 },
                End = new CombatRuntimeActorState { Ap = 1, Mp = 0, CellId = 311 },
                Decisions = new List<string>
                {
                    "Intent proposed spell#3213 reason=advisor: reason=steamer concrete turret payoff",
                    "Steamer mechanic=SummonGuardian payoff=2324.0 advantage=1931.0 reason=guardian has the best concrete healing payoff"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -5,
                SpellId = 3213
            });
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon",
                ActorId = -5,
                Delta = 1
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY"
                    && violation.ActorName == "Urarn");
        }
    }
}
