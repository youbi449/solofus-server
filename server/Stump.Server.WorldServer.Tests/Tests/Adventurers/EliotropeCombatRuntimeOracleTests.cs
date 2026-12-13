using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class EliotropeCombatRuntimeOracleTests
    {
        [Fact]
        public void PortalDamageWindowCountsOnlyEliotropeTurnsInATeamFight()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                AdventurerTurnCount = 8
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 14574,
                AdventurerTurn = 1
            });

            AddAnalyzedTurns(run, "Eliotrope", 3, -1);
            AddAnalyzedTurns(run, "Sadida", 3, -2);
            AddAnalyzedTurns(run, "Xelor", 2, -3);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_PORTAL_SETUP_WITHOUT_DAMAGE_WINDOW");
        }

        [Fact]
        public void PortalCastLimitAllowsAFullBuildThatLandsRoutedDamage()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope
            };
            run.Actions.Add(PortalCast(14604));
            run.Actions.Add(PortalCast(14604));
            run.Actions.Add(PortalCast(14574));
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 14584,
                AdventurerTurn = 1,
                PortalIds = new short[] { 1, 2, 3 }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -4,
                AdventurerTurn = 1,
                Loss = 400
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_PORTAL_CAST_LIMIT");
        }

        [Fact]
        public void PortalCastLimitStillRejectsMoreThanAFullNetworkBuild()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope
            };
            run.Actions.Add(PortalCast(14604));
            run.Actions.Add(PortalCast(14604));
            run.Actions.Add(PortalCast(14574));
            run.Actions.Add(PortalCast(14574));
            run.Actions.Add(PortalCast(14574));

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_PORTAL_CAST_LIMIT");
        }

        private static CombatRuntimeAction PortalCast(int spellId)
        {
            return new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = spellId,
                AdventurerTurn = 1
            };
        }

        private static void AddAnalyzedTurns(
            CombatRuntimeRun run,
            string breed,
            int count,
            double actorId)
        {
            for (var turn = 1; turn <= count; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    Analyzed = true,
                    ActorId = actorId,
                    ActorBreed = breed,
                    Turn = turn
                });
            }
        }
    }
}
