using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerIntentContractTests
    {
        [Fact]
        public void IntentCollectionDoesNotExecuteTheSpell()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Iop,
                AdventurerElement.Fire);
            var actions = new AdventurerActions(
                context,
                new[] { 42 },
                new[] { 42 },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(
                        42,
                        null,
                        new SpellSemantic
                        {
                            SpellId = 42,
                            ApCost = 3,
                            TargetTypes = SpellTargetType.ENEMY_ALL
                        })
                });

            using (actions.BeginIntentCollection())
            using (actions.BeginIntentSource("test-module"))
            {
                Assert.True(actions.TryCast(42, null, "test intent"));
            }

            Assert.Single(actions.ProposedCandidates);
            Assert.Equal("test-module", actions.ProposedCandidates.Single().IntentSource);
            Assert.Equal(AdventurerActionExecutionResult.None, actions.LastExecutionResult);
        }

        [Fact]
        public void ConflictingModuleProposalsAreReportedInsteadOfOrderedArbitrarily()
        {
            var first = new AdventurerCandidate
            {
                SpellId = 42,
                TargetId = 10,
                CastCell = new Stump.Server.WorldServer.Database.World.Cell(1) { Id = 101 },
                IntentSource = "portal"
            };
            var second = new AdventurerCandidate
            {
                SpellId = 42,
                TargetId = 10,
                CastCell = new Stump.Server.WorldServer.Database.World.Cell(1) { Id = 102 },
                IntentSource = "bomb"
            };

            var conflicts = AdventurerIntentConflictDetector.Find(new[] { first, second });

            Assert.Single(conflicts);
            Assert.Equal("spell=42;target=10", conflicts[0].Key);
        }

        [Fact]
        public void ExecutionResultIsTypedForRuntimeRejection()
        {
            var result = new AdventurerTurnPlanExecutor().Execute(
                new AdventurerTurnPlan(
                    null,
                    new[]
                    {
                        new AdventurerCandidate { SpellId = 42, ApCost = 3 }
                    },
                    3,
                    0,
                    1d),
                null,
                candidate => false);

            Assert.Equal(AdventurerTurnPlanExecutionOutcome.RuntimeRejected, result.Outcome);
            Assert.Equal("planned action was refused by runtime", result.Reason);
        }
    }
}
