using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SadidaTacticalEvaluatorTests
    {
        [Fact]
        public void SecousseWithoutReadyLeafyTree_IsRejectedBeforeAnyMove()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13559,
                    IsAirRoute = true,
                    CastFromCurrentCell = true,
                    ReadyLeafyTreeCount = 0,
                    TriggeredEnemyHitCount = 1,
                    TriggeredDamagePerHit = 36
                });

            Assert.False(decision.Accepted);
            Assert.Equal(0, decision.ProjectedDamage);
            Assert.Equal(
                "secousse needs a ready leafy tree and an enemy in its triggered zone",
                decision.Reason);
        }

        [Fact]
        public void SecousseWithReadyLeafyTree_UsesTriggeredSubSpellValue()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13559,
                    IsAirRoute = true,
                    CastFromCurrentCell = true,
                    ReadyLeafyTreeCount = 1,
                    TriggeredEnemyHitCount = 2,
                    TriggeredDamagePerHit = 36
                });

            Assert.True(decision.Accepted);
            Assert.Equal(SadidaAirMechanicKind.Secousse, decision.Kind);
            Assert.Equal(72, decision.ProjectedDamage);
        }

        [Fact]
        public void SecousseNeverCreatesAMoveForATreeCenteredEffect()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13559,
                    IsAirRoute = true,
                    CastFromCurrentCell = false,
                    ReadyLeafyTreeCount = 1,
                    TriggeredEnemyHitCount = 1,
                    TriggeredDamagePerHit = 36
                });

            Assert.False(decision.Accepted);
            Assert.Equal(
                "secousse is tree-centered; moving the caster has no payoff",
                decision.Reason);
        }

        [Fact]
        public void InoculationOnOrdinaryEnemy_IsAcceptedAsDirectAirDamage()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13569,
                    IsAirRoute = true,
                    CastFromCurrentCell = true,
                    TargetIsReadyLeafyTree = false,
                    TargetIsInfectedEnemy = false,
                    TargetIsEnemy = true,
                    TriggeredEnemyHitCount = 1,
                    TriggeredDamagePerHit = 40
                });

            Assert.True(decision.Accepted);
            Assert.Equal(SadidaAirMechanicKind.InoculationDirectDamage, decision.Kind);
            Assert.Equal(40, decision.ProjectedDamage);
            Assert.Equal("inoculation has direct Air damage on an ordinary enemy", decision.Reason);
        }

        [Theory]
        [InlineData(true, false, SadidaAirMechanicKind.InoculationOnLeafyTree)]
        [InlineData(false, true, SadidaAirMechanicKind.InoculationOnInfectedEnemy)]
        public void InoculationWithARealCarrier_UsesTriggeredZoneValue(
            bool targetIsTree,
            bool targetIsInfectedEnemy,
            SadidaAirMechanicKind expectedKind)
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13569,
                    IsAirRoute = true,
                    TargetIsReadyLeafyTree = targetIsTree,
                    TargetIsInfectedEnemy = targetIsInfectedEnemy,
                    TriggeredEnemyHitCount = 3,
                    TriggeredDamagePerHit = 40
                });

            Assert.True(decision.Accepted);
            Assert.Equal(expectedKind, decision.Kind);
            Assert.Equal(120, decision.ProjectedDamage);
        }

        [Fact]
        public void AirLeafyTreeSetup_IsAcceptedOnlyWhenConcreteFollowUpBeatsSimpleTurn()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13560,
                    IsAirRoute = true,
                    SpellKnown = true,
                    SpellCastable = true,
                    HasFreeLeafyTreeCell = true,
                    AvailableAp = 11,
                    SetupApCost = 4,
                    FollowUpApCost = 3,
                    TriggeredEnemyHitCount = 2,
                    ProjectedFollowUpValue = 240d,
                    BestSimpleTurnValue = 180d
                });

            Assert.True(decision.Accepted);
            Assert.Equal(SadidaAirMechanicKind.LeafyTreeSetup, decision.Kind);
            Assert.Equal("leafy tree unlocks a stronger concrete Air follow-up", decision.Reason);
        }

        [Theory]
        [InlineData(6, 4, 3, 240d, 180d,
            "leafy tree cannot keep enough AP for its Air follow-up")]
        [InlineData(11, 4, 3, 180d, 180d,
            "leafy tree Air follow-up does not beat the best simple turn")]
        [InlineData(11, 4, 3, 160d, 180d,
            "leafy tree Air follow-up does not beat the best simple turn")]
        public void AirLeafyTreeSetup_RejectsAnUnprofitableOrUnpayableCombo(
            int availableAp,
            int setupApCost,
            int followUpApCost,
            double followUpValue,
            double simpleTurnValue,
            string expectedReason)
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13560,
                    IsAirRoute = true,
                    SpellKnown = true,
                    SpellCastable = true,
                    HasFreeLeafyTreeCell = true,
                    AvailableAp = availableAp,
                    SetupApCost = setupApCost,
                    FollowUpApCost = followUpApCost,
                    TriggeredEnemyHitCount = 2,
                    ProjectedFollowUpValue = followUpValue,
                    BestSimpleTurnValue = simpleTurnValue
                });

            Assert.False(decision.Accepted);
            Assert.Equal(expectedReason, decision.Reason);
        }

        [Fact]
        public void AirLeafyTreeSetup_RejectsAnUnavailableFollowUp()
        {
            var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                new SadidaAirMechanicSnapshot
                {
                    SpellId = 13560,
                    IsAirRoute = true,
                    SpellKnown = true,
                    SpellCastable = false,
                    HasFreeLeafyTreeCell = true,
                    AvailableAp = 11,
                    SetupApCost = 4,
                    FollowUpApCost = 3,
                    TriggeredEnemyHitCount = 2,
                    ProjectedFollowUpValue = 240d,
                    BestSimpleTurnValue = 180d
                });

            Assert.False(decision.Accepted);
            Assert.Equal(
                "leafy tree has no concrete legal Air follow-up",
                decision.Reason);
        }

        [Fact]
        public void ProvenAirLeafyTreeSetup_IsRecognizedByThePolicyAdapter()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Air);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13560,
                ExpectedPayoff = 240d,
                PlannedSetupSpellId = 13560,
                PlannedFollowUpSpellId = 13559,
                PlannedSetupApCost = 4,
                PlannedFollowUpApCost = 3
            };
            SadidaAirMechanicCandidateAdapter.TryApply(
                candidate,
                new SadidaAirMechanicDecision
                {
                    Accepted = true,
                    Kind = SadidaAirMechanicKind.LeafyTreeSetup,
                    Reason = "leafy tree unlocks a stronger concrete Air follow-up"
                });

            Assert.True(SadidaAirMechanicCandidateAdapter.HasLeafyTreeSetupProof(
                context,
                candidate));
            Assert.False(SadidaAirMechanicCandidateAdapter.HasLeafyTreeSetupProof(
                context,
                new AdventurerCandidate { SpellId = 13560 }));
        }

        [Fact]
        public void AcceptedAirMechanic_StampsTheCandidateWithRealDamageProof()
        {
            var candidate = new AdventurerCandidate { SpellId = 13559 };
            var decision = new SadidaAirMechanicDecision
            {
                Accepted = true,
                Kind = SadidaAirMechanicKind.Secousse,
                ProjectedDamage = 72,
                Reason = "secousse has real leafy-tree triggered damage"
            };

            Assert.True(SadidaAirMechanicCandidateAdapter.TryApply(candidate, decision));
            Assert.True(candidate.IsDamage);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(72, candidate.EstimatedDamage);
            Assert.Equal(decision.Reason, candidate.MechanicPayoffReason);
            Assert.True(candidate.ContractOutcome.HasMeaningfulOutcome);
        }

        [Theory]
        [InlineData(13569, SadidaAirMechanicKind.InoculationOnInfectedEnemy)]
        public void AirMechanicSpecialRule_AllowsOnlyEvaluatorProvenDamage(
            int spellId,
            SadidaAirMechanicKind kind)
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Air);
            var candidate = new AdventurerCandidate { SpellId = spellId };
            SadidaAirMechanicCandidateAdapter.TryApply(
                candidate,
                new SadidaAirMechanicDecision
                {
                    Accepted = true,
                    Kind = kind,
                    ProjectedDamage = 80,
                    Reason = "sadida Air mechanic has real triggered damage"
                });

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(
                context,
                new AdventurerCandidate { SpellId = spellId }));
        }

        [Theory]
        [InlineData(20)]
        [InlineData(60)]
        [InlineData(100)]
        [InlineData(144)]
        public void AirBeforeFirstLearnedDamageSpell_RequiresExplicitFallback(
            int level)
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = (ushort)level,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13527, ElementType.Earth)
                    }
                });

            Assert.False(route.Available);
            Assert.True(route.FallbackRequired);
            Assert.Empty(route.DominantDamageSpellIds);
            Assert.Equal(
                "sadida learned elemental damage route unavailable; fallback required",
                route.Reason);
        }

        [Fact]
        public void Air150_UsesEveryLearnedAirDamageSemantic()
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 150,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13559, ElementType.Air),
                        DamageSpell(13569, ElementType.Air),
                        DamageSpell(13527, ElementType.Earth)
                    }
                });

            Assert.True(route.Available);
            Assert.False(route.FallbackRequired);
            Assert.Equal(new[] { 13559, 13569 }, route.DominantDamageSpellIds);
        }

        [Fact]
        public void Air200_KeepsPreferredOrderAndAddsEveryLearnedAirDamageSpell()
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 200,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13559, ElementType.Air),
                        DamageSpell(13569, ElementType.Air),
                        DamageSpell(13575, ElementType.Air),
                        DamageSpell(13577, ElementType.Air),
                        DamageSpell(13527, ElementType.Earth)
                    }
                });

            var ordered = SadidaTacticalEvaluator.OrderDominantDamageSpells(
                route,
                new[] { 13575, 13527, 13559, 13577 });

            Assert.True(route.Available);
            Assert.Equal(new[] { 13575, 13559, 13577, 13569 }, ordered);
        }

        [Theory]
        [InlineData(13516, ElementType.Earth)]
        [InlineData(13528, ElementType.Water)]
        [InlineData(13533, ElementType.Fire)]
        public void LearnedAirRoute_RejectsNonLethalOffElementDamageAfterAirCastIsConsumed(
            int spellId,
            ElementType element)
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 150,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13559, ElementType.Air),
                        DamageSpell(13569, ElementType.Air),
                        DamageSpell(spellId, element)
                    }
                });

            var decision = SadidaTacticalEvaluator.EvaluateDamageCandidate(
                route,
                AdventurerElement.Air,
                DamageSpell(spellId, element),
                isLethal: false);

            Assert.False(decision.Accepted);
            Assert.Equal(
                "sadida learned Air route rejects non-lethal off-element damage",
                decision.Reason);
        }

        [Fact]
        public void LearnedAirRoute_AllowsAnOffElementLethalFinish()
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 150,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13559, ElementType.Air),
                        DamageSpell(13516, ElementType.Earth)
                    }
                });

            var decision = SadidaTacticalEvaluator.EvaluateDamageCandidate(
                route,
                AdventurerElement.Air,
                DamageSpell(13516, ElementType.Earth),
                isLethal: true);

            Assert.True(decision.Accepted);
            Assert.Equal("sadida lethal damage accepted", decision.Reason);
        }

        [Fact]
        public void LearnedFireRoute_RejectsRonceWhileDominantDamageIsCastable()
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 80,
                    RequestedElement = AdventurerElement.Fire,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13533, ElementType.Fire),
                        DamageSpell(13516, ElementType.Earth)
                    }
                });

            var decision = SadidaTacticalEvaluator.EvaluateDamageCandidate(
                route,
                AdventurerElement.Fire,
                DamageSpell(13516, ElementType.Earth),
                isLethal: false,
                dominantDamageAvailableThisTurn: true);

            Assert.False(decision.Accepted);
            Assert.Equal(
                "sadida learned Fire route rejects non-lethal off-element damage",
                decision.Reason);
        }

        [Fact]
        public void LearnedFireRoute_AllowsRonceWhenDominantDamageIsUnavailableThisTurn()
        {
            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 80,
                    RequestedElement = AdventurerElement.Fire,
                    LearnedSpells = new[]
                    {
                        DamageSpell(13533, ElementType.Fire),
                        DamageSpell(13516, ElementType.Earth)
                    }
                });

            var decision = SadidaTacticalEvaluator.EvaluateDamageCandidate(
                route,
                AdventurerElement.Fire,
                DamageSpell(13516, ElementType.Earth),
                isLethal: false,
                dominantDamageAvailableThisTurn: false);

            Assert.True(decision.Accepted);
            Assert.Equal(
                "sadida off-element filler because dominant damage is unavailable this turn",
                decision.Reason);
        }

        [Theory]
        [InlineData(13519, true, true, 1, true)]
        [InlineData(13519, true, true, 0, false)]
        [InlineData(13519, true, false, 1, false)]
        [InlineData(13560, false, true, 1, true)]
        [InlineData(13560, true, true, 1, false)]
        public void FireTree_IsOfferedOnlyWhenItCoversANewC3Enemy(
            int spellId,
            bool knowsBasicTree,
            bool canSummon,
            int newlyCoveredEnemies,
            bool expected)
        {
            Assert.Equal(
                expected,
                SadidaTacticalEvaluator.ShouldOfferFireTree(
                    spellId,
                    knowsBasicTree,
                    canSummon,
                    newlyCoveredEnemies));
        }

        [Fact]
        public void PuissanceSylvestre_OnFireWithoutATree_IsARejectedProbe()
        {
            var decision = SadidaTacticalEvaluator.EvaluateCandidateExposure(
                new SadidaCandidateExposureSnapshot
                {
                    SpellId = 13530,
                    DominantElement = AdventurerElement.Fire,
                    HasNormalTarget = false,
                    HasOwnedTree = false
                });

            Assert.Equal(
                SadidaCandidateExposure.OneRejectedProbe,
                decision.CandidateExposure);
            Assert.Equal("puissance sylvestre needs an owned tree", decision.Reason);
        }

        [Fact]
        public void PuissanceSylvestreSpecialRule_AllowsOnlyFireWithAnOwnedTree()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13530
            };

            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Theory]
        [InlineData(13519, "sadida tree setup belongs to fire profile")]
        [InlineData(13525, "soothing bramble needs a wounded non-self ally")]
        [InlineData(13530, "sadida tree setup belongs to fire profile")]
        [InlineData(13532, "natural gift needs owned tree and missing ally hp")]
        [InlineData(13534, "sadida tree setup belongs to fire profile")]
        [InlineData(13560, "sadida tree setup belongs to fire profile")]
        [InlineData(13564, "folle requires at least two living enemies")]
        [InlineData(13569, "inoculation needs a living enemy or a ready leafy tree")]
        public void MissingTacticalTarget_UsesOneRejectedProbeWithItsOwnReason(
            int spellId,
            string reason)
        {
            var decision = SadidaTacticalEvaluator.EvaluateCandidateExposure(
                new SadidaCandidateExposureSnapshot
                {
                    SpellId = spellId,
                    DominantElement = AdventurerElement.Air,
                    LivingEnemyCount = 1,
                    HasNormalTarget = false,
                    HasOwnedTree = false,
                    HasMeaningfulHealNeed = false
                });

            Assert.Equal(
                SadidaCandidateExposure.OneRejectedProbe,
                decision.CandidateExposure);
            Assert.Equal(reason, decision.Reason);
        }

        [Fact]
        public void RejectedExposure_EmitsExactlyOneValidProbeAndNeverNormalTargets()
        {
            var decision = new SadidaCandidateExposureDecision
            {
                CandidateExposure = SadidaCandidateExposure.OneRejectedProbe,
                Reason = "sadida tactical target unavailable"
            };

            var targets = SadidaAdventurerPolicy.SelectCandidateTargets(
                decision,
                normalTargets: new[] { 1, 2 },
                probeTargets: new[] { 10, 11, 12 },
                isValidProbe: target => target >= 11);

            Assert.Equal(new[] { 11 }, targets);
        }

        [Fact]
        public void MissingSadidaBehaviors_RecordCandidateCountOneWithStructuredReasons()
        {
            var spellIds = new[] { 13519, 13525, 13532, 13534, 13560, 13564, 13569 };
            var candidates = spellIds.Select(spellId =>
            {
                var decision = SadidaTacticalEvaluator.EvaluateCandidateExposure(
                    new SadidaCandidateExposureSnapshot
                    {
                        SpellId = spellId,
                        DominantElement = AdventurerElement.Air,
                        LivingEnemyCount = 1
                    });
                var probe = Assert.Single(SadidaAdventurerPolicy.SelectCandidateTargets(
                    decision,
                    normalTargets: new int[0],
                    probeTargets: new[] { spellId, spellId + 1 },
                    isValidProbe: target => true));

                return new AdventurerCandidate
                {
                    SpellId = spellId,
                    CastCell = new Stump.Server.WorldServer.Database.World.Cell(0)
                    {
                        Id = (short)probe
                    },
                    RejectionReason = decision.Reason
                };
            }).ToArray();
            var trace = new AdventurerDecisionTrace("Sadida", AdventurerElement.Air);

            trace.RecordSpellRejections(candidates);

            Assert.Equal(spellIds, trace.SpellRejections.Select(entry => entry.SpellId));
            Assert.All(trace.SpellRejections, entry => Assert.Equal(1, entry.CandidateCount));
            Assert.Equal(
                "soothing bramble needs a wounded non-self ally",
                trace.SpellRejections.Single(entry => entry.SpellId == 13525).Reasons.Single());
            Assert.Equal(
                "natural gift needs owned tree and missing ally hp",
                trace.SpellRejections.Single(entry => entry.SpellId == 13532).Reasons.Single());
            Assert.Equal(
                "folle requires at least two living enemies",
                trace.SpellRejections.Single(entry => entry.SpellId == 13564).Reasons.Single());
        }

        [Theory]
        [InlineData(3, true)]
        [InlineData(0, true)]
        [InlineData(4, false)]
        public void TremblementPulse_IsTheTreeC3NotTheCasterPosition(
            int manhattanDistance,
            bool expected)
        {
            Assert.Equal(
                expected,
                SadidaTacticalEvaluator.IsInTremblementPulse(manhattanDistance));
        }

        [Fact]
        public void TreeAtDistance4_DoesNotCoverAnEnemyForTremblement()
        {
            Assert.Equal(
                0,
                SadidaTacticalEvaluator.CountEnemiesInTremblementPulse(new[] { 4 }));
        }

        [Fact]
        public void TreePlacement_PrefersTheCellThatCoversMoreEnemies()
        {
            var farFromPack = SadidaTacticalEvaluator.CountEnemiesInTremblementPulse(
                new[] { 4, 5 });
            var coveringTwo = SadidaTacticalEvaluator.CountEnemiesInTremblementPulse(
                new[] { 2, 3, 4 });

            Assert.Equal(0, farFromPack);
            Assert.Equal(2, coveringTwo);
            Assert.True(coveringTwo > farFromPack);
        }

        [Fact]
        public void TremblementWithoutATree_IsRejected()
        {
            var decision = SadidaTacticalEvaluator.EvaluateTremblement(
                new SadidaTremblementSnapshot
                {
                    IsFireRoute = true,
                    TreeCount = 0,
                    TriggeredEnemyHitCount = 2,
                    TriggeredDamagePerHit = 35
                });

            Assert.False(decision.Accepted);
            Assert.Equal("tremblement needs a big tree on the board", decision.Reason);
        }

        [Fact]
        public void TremblementWithATreeButNoC3Enemy_IsRejected()
        {
            var decision = SadidaTacticalEvaluator.EvaluateTremblement(
                new SadidaTremblementSnapshot
                {
                    IsFireRoute = true,
                    TreeCount = 1,
                    TriggeredEnemyHitCount = 0,
                    TriggeredDamagePerHit = 35
                });

            Assert.False(decision.Accepted);
            Assert.Equal("tremblement needs an enemy in a tree C3", decision.Reason);
        }

        [Fact]
        public void TremblementPulsesEveryBigTreeC3_FromAnywhere()
        {
            var decision = SadidaTacticalEvaluator.EvaluateTremblement(
                new SadidaTremblementSnapshot
                {
                    IsFireRoute = true,
                    TreeCount = 2,
                    TriggeredEnemyHitCount = 3,
                    TriggeredDamagePerHit = 35
                });

            Assert.True(decision.Accepted);
            Assert.Equal(3, decision.EnemyHitCount);
            Assert.Equal(105, decision.ProjectedDamage);
            Assert.Equal("tremblement pulses every big tree C3", decision.Reason);
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, false, 0, true)]
        [InlineData(AdventurerElement.Fire, true, 2, true)]
        [InlineData(AdventurerElement.Fire, true, 0, false)]
        [InlineData(AdventurerElement.Earth, false, 0, false)]
        public void FireFolle_WaitsForTreePlacementOrReadyTremblement(
            AdventurerElement element,
            bool hasOwnedTree,
            int existingHits,
            bool expected)
        {
            Assert.Equal(
                expected,
                SadidaTacticalEvaluator.ShouldDeferFolleForFireTremblement(
                    element,
                    hasOwnedTree,
                    existingHits));
        }

        [Fact]
        public void TremblementSpecialRule_AllowsOnlyEvaluatorProvenDamage()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = SadidaTremblementCandidateAdapter.TremblementSpellId
            };
            SadidaTremblementCandidateAdapter.TryApply(
                candidate,
                new SadidaTremblementDecision
                {
                    Accepted = true,
                    EnemyHitCount = 2,
                    ProjectedDamage = 70,
                    Reason = "tremblement pulses every big tree C3"
                });

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(
                context,
                new AdventurerCandidate
                {
                    SpellId = SadidaTremblementCandidateAdapter.TremblementSpellId
                }));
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
