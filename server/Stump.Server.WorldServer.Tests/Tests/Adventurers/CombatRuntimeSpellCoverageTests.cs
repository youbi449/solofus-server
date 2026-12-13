using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class CombatRuntimeSpellCoverageTests
    {
        [Fact]
        public void ReportSerializesSpellCoverageActorContract()
        {
            var run = new CombatRuntimeRun();
            run.SpellCoverageActors.Add(new CombatRuntimeSpellCoverageActor
            {
                ActorId = -11,
                Allied = true,
                Breed = "Cra",
                Element = "Air",
                Level = 60,
                LearnedSpells = new List<CombatRuntimeLearnedSpell>
                {
                    new CombatRuntimeLearnedSpell
                    {
                        SpellId = 169,
                        SpellLevel = 3,
                        Name = "Fleche de Recul"
                    }
                },
                DominantElementSpellIds = new List<int> { 169, 173 }
            });

            var report = new CombatRuntimeReport
            {
                Runs = new List<CombatRuntimeRun> { run }
            };

            var json = JObject.Parse(JsonConvert.SerializeObject(report));
            var actor = (JObject)json["Runs"][0]["SpellCoverageActors"][0];
            var learned = (JObject)actor["LearnedSpells"][0];

            Assert.Equal(-11d, (double)actor["ActorId"]);
            Assert.True((bool)actor["Allied"]);
            Assert.Equal("Cra", (string)actor["Breed"]);
            Assert.Equal("Air", (string)actor["Element"]);
            Assert.Equal(60, (int)actor["Level"]);
            Assert.Equal(169, (int)learned["SpellId"]);
            Assert.Equal(3, (int)learned["SpellLevel"]);
            Assert.Equal("Fleche de Recul", (string)learned["Name"]);
            Assert.Equal(new[] { 169, 173 }, actor["DominantElementSpellIds"].ToObject<int[]>());
        }

        [Fact]
        public void TraceRecordsARejectionOnlyWhenEveryCandidateForTheSpellIsRejected()
        {
            var trace = new AdventurerDecisionTrace("Cra", AdventurerElement.Air);
            trace.RecordSpellRejections(new[]
            {
                new AdventurerCandidate { SpellId = 130, RejectionReason = "out of range" },
                new AdventurerCandidate { SpellId = 130, RejectionReason = "line of sight" },
                new AdventurerCandidate { SpellId = 131, RejectionReason = "out of range" },
                new AdventurerCandidate { SpellId = 131 }
            });

            var rejection = Assert.Single(trace.SpellRejections);
            Assert.Equal(130, rejection.SpellId);
            Assert.Equal(2, rejection.CandidateCount);
            Assert.Equal(new[] { "line of sight", "out of range" }, rejection.Reasons);
            Assert.DoesNotContain(trace.SpellRejections, entry => entry.SpellId == 131);
        }

        [Fact]
        public void SadidaCoverageUsesRealLearnedAirSpellsAndIncludesInoculation()
        {
            var dominantSpellIds = CombatRuntimeRunner.ResolveCoverageDominantElementSpellIds(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Air,
                level: 150,
                configuredDominantSpellIds: new[] { 9766, 9758, 9768 },
                learnedSemantics: new[]
                {
                    DamageSpell(9758, ElementType.Air),
                    DamageSpell(9759, ElementType.Air),
                    DamageSpell(183, ElementType.Earth)
                });

            Assert.Equal(new[] { 9758, 9759 }, dominantSpellIds);
        }

        private static SpellSemantic DamageSpell(int spellId, ElementType element)
        {
            var semantic = new SpellSemantic { SpellId = spellId };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = 10,
                Max = 12
            });
            return semantic;
        }
    }
}
