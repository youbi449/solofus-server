using System;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SramTacticalEvaluatorTests
    {
        [Fact]
        public void TriggeredAirTrap_IsRejectedForFireEvenWhenPlacementHasNoDirectDamage()
        {
            var placement = TrapPlacement(triggerSpellId: 7001, triggerSpellLevel: 2);
            var airTrigger = DamageSemantic(ElementType.Air);

            var evaluation = SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = AdventurerElement.Fire
                },
                SramTacticalEvaluator.CreateProposal(
                    placement,
                    (spellId, spellLevel) =>
                        spellId == 7001 && spellLevel == 2 ? airTrigger : null));

            Assert.False(evaluation.Accepted);
            Assert.Equal(
                SramCandidateExposure.OneRejectedProbe,
                evaluation.CandidateExposure);
            Assert.Equal("sram trap payload is outside dominant element", evaluation.Reason);
        }

        [Fact]
        public void TrapWithoutResolvedDamageElement_UsesADistinctRejectedProbeReason()
        {
            var placement = TrapPlacement(triggerSpellId: 7003, triggerSpellLevel: 1);

            var evaluation = SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = AdventurerElement.Fire
                },
                SramTacticalEvaluator.CreateProposal(
                    placement,
                    (spellId, spellLevel) => new SpellSemantic()));

            Assert.False(evaluation.Accepted);
            Assert.Equal(
                SramCandidateExposure.OneRejectedProbe,
                evaluation.CandidateExposure);
            Assert.Equal(
                "sram trap payload has no resolved damage element",
                evaluation.Reason);
        }

        [Fact]
        public void RejectedTrapExposure_EmitsExactlyOneFreeLegalProbeCell()
        {
            var occupied = new Cell(0) { Id = 100 };
            var firstLegal = new Cell(0) { Id = 101 };
            var secondLegal = new Cell(0) { Id = 102 };
            var evaluation = new SramTacticalEvaluation
            {
                Accepted = false,
                CandidateExposure = SramCandidateExposure.OneRejectedProbe,
                Reason = "sram trap payload is outside dominant element"
            };

            var cells = SramAdventurerPolicy.SelectTrapCandidateCells(
                evaluation,
                normalTargets: new Cell[0],
                probeCandidates: new[] { occupied, firstLegal, secondLegal },
                isFreeLegalProbe: cell => cell.Id != occupied.Id);

            var probe = Assert.Single(cells);
            Assert.Equal(firstLegal.Id, probe.Id);
        }

        [Fact]
        public void AcceptedTrapExposure_KeepsAllNormalTargetCellsAndNeverUsesProbe()
        {
            var firstNormal = new Cell(0) { Id = 110 };
            var secondNormal = new Cell(0) { Id = 111 };
            var probe = new Cell(0) { Id = 120 };
            var evaluation = new SramTacticalEvaluation
            {
                Accepted = true,
                CandidateExposure = SramCandidateExposure.NormalTargets,
                Reason = "sram elemental tool accepted"
            };

            var cells = SramAdventurerPolicy.SelectTrapCandidateCells(
                    evaluation,
                    normalTargets: new[] { firstNormal, secondNormal },
                    probeCandidates: new[] { probe },
                    isFreeLegalProbe: cell => true)
                .ToArray();

            Assert.Equal(new[] { firstNormal.Id, secondNormal.Id }, cells.Select(cell => cell.Id));
        }

        [Fact]
        public void PolicyRejectedProbe_UsesElementResolutionReasonBeforePhaseFilters()
        {
            var context = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Sram,
                AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = 7003,
                Semantic = TrapPlacement(triggerSpellId: 7003, triggerSpellLevel: 1)
            };

            var rejected = new SramAdventurerPolicy().TryRejectCandidate(
                context,
                candidate,
                out var reason);

            Assert.True(rejected);
            Assert.Equal("sram trap payload has no resolved damage element", reason);
        }

        [Fact]
        public void RejectedTrapProbes_RecordCandidateCountOneForEveryMissingSpell()
        {
            var spellIds = new[] { 69, 71, 73, 75, 77, 79 };
            var candidates = spellIds.Select(spellId =>
            {
                var reason = spellId == 69 || spellId == 77
                    ? "sram trap payload has no resolved damage element"
                    : "sram trap payload is outside dominant element";
                var evaluation = new SramTacticalEvaluation
                {
                    Accepted = false,
                    CandidateExposure = SramCandidateExposure.OneRejectedProbe,
                    Reason = reason
                };
                var probe = Assert.Single(SramAdventurerPolicy.SelectTrapCandidateCells(
                    evaluation,
                    normalTargets: new Cell[0],
                    probeCandidates: new[] { new Cell(0) { Id = (short)(1000 + spellId) } },
                    isFreeLegalProbe: cell => true));

                return new AdventurerCandidate
                {
                    SpellId = spellId,
                    CastCell = probe,
                    RejectionReason = evaluation.Reason
                };
            }).ToArray();
            var trace = new AdventurerDecisionTrace("Sram", AdventurerElement.Fire);

            trace.RecordSpellRejections(candidates);

            Assert.Equal(spellIds, trace.SpellRejections.Select(entry => entry.SpellId));
            Assert.All(trace.SpellRejections, entry => Assert.Equal(1, entry.CandidateCount));
            Assert.Equal(
                "sram trap payload has no resolved damage element",
                trace.SpellRejections.Single(entry => entry.SpellId == 69).Reasons.Single());
            Assert.Equal(
                "sram trap payload is outside dominant element",
                trace.SpellRejections.Single(entry => entry.SpellId == 71).Reasons.Single());
        }

        [Fact]
        public void NonLethalOffElementDirect_IsRejectedWhenDominantDirectRouteExists()
        {
            var evaluation = SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = AdventurerElement.Fire,
                    HasDominantDirectRoute = true
                },
                new SramTacticalProposal
                {
                    IsDirectDamage = true,
                    IsLethal = false,
                    DamageElements = new[] { AdventurerElement.Earth }
                });

            Assert.False(evaluation.Accepted);
            Assert.Equal("sram non-lethal off-element direct damage rejected", evaluation.Reason);
        }

        [Fact]
        public void LethalOffElementDirect_RemainsAllowed()
        {
            var evaluation = SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = AdventurerElement.Fire,
                    HasDominantDirectRoute = true
                },
                new SramTacticalProposal
                {
                    IsDirectDamage = true,
                    IsLethal = true,
                    DamageElements = new[] { AdventurerElement.Earth }
                });

            Assert.True(evaluation.Accepted);
        }

        [Fact]
        public void OffElementDirect_RemainsFallbackWhenNoDominantDirectRouteExists()
        {
            var evaluation = SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = AdventurerElement.Water,
                    HasDominantDirectRoute = false
                },
                new SramTacticalProposal
                {
                    IsDirectDamage = true,
                    IsLethal = false,
                    DamageElements = new[] { AdventurerElement.Earth }
                });

            Assert.True(evaluation.Accepted);
        }

        [Fact]
        public void PolicyTrapAdapter_UsesTriggeredPayloadInsteadOfSpellIdList()
        {
            var placement = TrapPlacement(triggerSpellId: 7002, triggerSpellLevel: 1);
            var fireTrigger = DamageSemantic(ElementType.Fire);

            Assert.True(SramAdventurerPolicy.IsTrapAllowed(
                AdventurerElement.Fire,
                placement,
                (spellId, spellLevel) =>
                    spellId == 7002 && spellLevel == 1 ? fireTrigger : null));
            Assert.False(SramAdventurerPolicy.IsTrapAllowed(
                AdventurerElement.Earth,
                placement,
                (spellId, spellLevel) =>
                    spellId == 7002 && spellLevel == 1 ? fireTrigger : null));
        }

        [Fact]
        public void PolicyTrapAdapter_AllowsMatchingAirTrapPayload()
        {
            var placement = TrapPlacement(triggerSpellId: 7003, triggerSpellLevel: 1);
            var airTrigger = DamageSemantic(ElementType.Air);

            Assert.True(SramAdventurerPolicy.IsTrapAllowed(
                AdventurerElement.Air,
                placement,
                (spellId, spellLevel) =>
                    spellId == 7003 && spellLevel == 1 ? airTrigger : null));
            Assert.False(SramAdventurerPolicy.IsTrapAllowed(
                AdventurerElement.Fire,
                placement,
                (spellId, spellLevel) =>
                    spellId == 7003 && spellLevel == 1 ? airTrigger : null));
        }

        private static SpellSemantic TrapPlacement(int triggerSpellId, int triggerSpellLevel)
        {
            var semantic = new SpellSemantic();
            semantic.Capabilities |= SpellCapability.PlacesTrap;
            semantic.Specials.Add(new SpecialEffectSemantic
            {
                Type = SpecialType.Trap,
                TriggerSpellId = triggerSpellId,
                TriggerSpellLevel = triggerSpellLevel
            });
            return semantic;
        }

        private static SpellSemantic DamageSemantic(ElementType element)
        {
            var semantic = new SpellSemantic();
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
