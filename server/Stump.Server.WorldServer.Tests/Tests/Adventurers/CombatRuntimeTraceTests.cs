using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class CombatRuntimeTraceTests
    {
        [Fact]
        public void TeamAllyPortalScenarioUsesTheRealEliotropeRuntimeSetup()
        {
            Assert.True(CombatRuntimeScenario.IsTeamAllyPortal("team-ally-portal"));
            Assert.True(CombatRuntimeScenario.IsEliotropeScenario("team-ally-portal"));
            Assert.True(CombatRuntimeScenario.ShouldApply(new CombatRuntimeOptions
            {
                Scenario = "team-ally-portal",
                EnemyTeam = "Iop:Earth:60"
            }));
        }

        [Fact]
        public void TeamAllyTrapScenarioUsesTheRealSramRuntimeSetup()
        {
            Assert.True(CombatRuntimeScenario.IsTeamAllyTrap("team-ally-trap"));
            Assert.True(CombatRuntimeScenario.ShouldApply(new CombatRuntimeOptions
            {
                Scenario = "team-ally-trap",
                EnemyTeam = "Iop:Earth:60"
            }));
        }

        [Theory]
        [InlineData("roublard-roublabot-push-into-wall", 13451)]
        [InlineData("roublard-roublabot-pull-into-wall", 13452)]
        public void RoublabotWallOracleAcceptsAnEnemySlideFromTheBot(string scenario, int controlSpellId)
        {
            var firstBomb = new MapPoint(2, 2).CellId;
            var secondBomb = new MapPoint(4, 2).CellId;
            var wallCell = new MapPoint(3, 2).CellId;

            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = scenario,
                FinalEnemyCellId = -1
            };
            run.ScenarioSeededBombCells.Add(firstBomb);
            run.ScenarioSeededBombCells.Add(secondBomb);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13429,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -5,
                SpellId = controlSpellId,
                AdventurerTurn = 0
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -2,
                TargetId = -5,
                CellId = new MapPoint(3, 1).CellId,
                EndCellId = wallCell,
                Steps = 1,
                AdventurerTurn = 0
            });

            Assert.Empty(CombatRuntimeRules.FindViolations(run));
        }

        [Fact]
        public void Effect3792ScenarioAcceptsAnOrdinaryRootCastWithoutGhostSpell()
        {
            var run = BuildEffect3792Run(includeGhostCast: false);

            Assert.True(CombatRuntimeScenario.IsEffect3792NoGhostScenario("effect3792-no-ghost"));
            Assert.True(CombatRuntimeScenario.ShouldApply(new CombatRuntimeOptions
            {
                Breed = PlayableBreedEnum.Iop,
                Scenario = "effect3792-no-ghost",
                OpponentBreedName = "Cra"
            }));

            var violations = CombatRuntimeRules.FindViolations(run).ToList();
            Assert.DoesNotContain(violations, violation => violation.Code == "EFFECT_3792_ROOT_CAST_NOT_PROVEN");
            Assert.DoesNotContain(violations, violation => violation.Code == "EFFECT_3792_ROOT_AP_NOT_DEBITED");
            Assert.DoesNotContain(violations, violation => violation.Code == "EFFECT_3792_GHOST_CAST");
        }

        [Fact]
        public void Effect3792ScenarioRejectsMetadataValueExecutedAsSpell()
        {
            var run = BuildEffect3792Run(includeGhostCast: true);

            var violations = CombatRuntimeRules.FindViolations(run).ToList();
            Assert.Contains(violations, violation => violation.Code == "EFFECT_3792_GHOST_CAST");
        }

        [Fact]
        public void CombatRuntimeActionRecordsStateIdAndStateRemoval()
        {
            var state = new Stump.DofusProtocol.Types.FightTemporaryBoostStateEffect(
                uid: 77,
                targetId: -2,
                turnDuration: 2,
                dispelable: 1,
                spellId: 13244,
                effectId: 950,
                parentBoostUid: 0,
                delta: 1,
                stateId: 3618);

            var added = CombatRuntimeAction.FromMessage(
                new GameActionFightDispellableEffectMessage(101, -1, state));
            var removed = CombatRuntimeAction.FromMessage(
                new GameActionFightDispellEffectMessage(102, -1, -2, true, 77));

            Assert.Equal("buff", added.Kind);
            Assert.Equal(3618, added.StateId);
            Assert.Equal((uint)77, added.EffectUid);
            Assert.Equal("buffRemoved", removed.Kind);
            Assert.Equal((uint)77, removed.EffectUid);
            Assert.Equal(-2d, removed.TargetId);
        }

        [Fact]
        public void PandawaTeamCarryScenarioFindsARealWalkableGroupingLine()
        {
            short pandawaCell;
            short carriedEnemyCell;
            short groupedEnemyCell;
            short throwCell;

            Assert.True(CombatRuntimeScenario.IsPandawaTeamCarry("pandawa-team-carry"));
            Assert.True(CombatRuntimeScenario.ShouldApply(new CombatRuntimeOptions
            {
                Breed = PlayableBreedEnum.Pandawa,
                Scenario = "pandawa-team-carry",
                EnemyTeam = "Iop:Earth:200,Cra:Air:200,Sram:Air:200"
            }));
            Assert.True(CombatRuntimeScenario.TryFindPandawaTeamCarryFixtureCells(
                new short[] { 395, 381, 409, 424 },
                395,
                out pandawaCell,
                out carriedEnemyCell,
                out groupedEnemyCell,
                out throwCell));
            Assert.Equal((short)395, pandawaCell);
            Assert.Equal((short)381, carriedEnemyCell);
            Assert.Equal((short)424, groupedEnemyCell);
            Assert.Equal((short)409, throwCell);
        }

        [Fact]
        public void XelorTelefragChainScenarioAcceptsCompliceFrappeThenSablier()
        {
            var validation = CombatRuntimeScenario.ValidateXelorTelefragChainFixture(
                new CombatRuntimeXelorTelefragFixtureSnapshot(
                    xelorCellId: new MapPoint(5, 4).CellId,
                    anchorCellId: new MapPoint(4, 4).CellId,
                    targetCellId: new MapPoint(6, 4).CellId,
                    anchorFree: true,
                    compliceLegal: true,
                    teleportationLegal: true,
                    consumerLegal: true,
                    hasSeededComplice: false,
                    hasSeededTelefrag: false,
                    compliceSpellId: 13287,
                    teleportationSpellId: 13252,
                    consumerSpellId: 13261,
                    availableAp: 6,
                    compliceApCost: 2,
                    teleportationApCost: 3,
                    telefragRewardAp: 2,
                    consumerApCost: 3,
                    sequenceValue: 24d,
                    bestSimpleTurnValue: 20d));

            Assert.True(CombatRuntimeScenario.IsXelorTelefragChain("xelor-telefrag-chain"));
            Assert.True(validation.IsValid, validation.Reason);
        }

        [Fact]
        public void XelorTelefragChainFixtureRejectsAiguilleAsTheConsumer()
        {
            var validation = CombatRuntimeScenario.ValidateXelorTelefragChainFixture(
                new CombatRuntimeXelorTelefragFixtureSnapshot(
                    xelorCellId: new MapPoint(5, 4).CellId,
                    anchorCellId: new MapPoint(4, 4).CellId,
                    targetCellId: new MapPoint(6, 4).CellId,
                    anchorFree: true,
                    compliceLegal: true,
                    teleportationLegal: true,
                    consumerLegal: true,
                    hasSeededComplice: false,
                    hasSeededTelefrag: false,
                    compliceSpellId: 13287,
                    teleportationSpellId: 13252,
                    consumerSpellId: 13244,
                    availableAp: 6,
                    compliceApCost: 2,
                    teleportationApCost: 3,
                    telefragRewardAp: 2,
                    consumerApCost: 3,
                    sequenceValue: 24d,
                    bestSimpleTurnValue: 20d));

            Assert.False(validation.IsValid);
        }

        [Fact]
        public void XelorTelefragChainFixtureRejectsANonMidpointAnchor()
        {
            var validation = CombatRuntimeScenario.ValidateXelorTelefragChainFixture(
                new CombatRuntimeXelorTelefragFixtureSnapshot(
                    xelorCellId: new MapPoint(4, 4).CellId,
                    anchorCellId: new MapPoint(5, 5).CellId,
                    targetCellId: new MapPoint(6, 4).CellId,
                    anchorFree: true,
                    compliceLegal: true,
                    teleportationLegal: true,
                    consumerLegal: true,
                    hasSeededComplice: false,
                    hasSeededTelefrag: false,
                    compliceSpellId: 13287,
                    teleportationSpellId: 88,
                    consumerSpellId: 13261,
                    availableAp: 6,
                    compliceApCost: 2,
                    teleportationApCost: 2,
                    telefragRewardAp: 2,
                    consumerApCost: 3,
                    sequenceValue: 24d,
                    bestSimpleTurnValue: 20d));

            Assert.False(validation.IsValid);
        }

        [Fact]
        public void XelorTelefragChainScenarioUsesTheXelorDuelSetup()
        {
            Assert.True(CombatRuntimeScenario.IsXelorScenario("xelor-telefrag-chain"));
            Assert.True(CombatRuntimeScenario.ShouldApply(new CombatRuntimeOptions
            {
                Breed = PlayableBreedEnum.Xelor,
                Level = 20,
                Scenario = "xelor-telefrag-chain"
            }));
        }

        [Fact]
        public void XelorTelefragChainSetupRecordsOnlyTheValidatedBoardAndRealValues()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain"
            };
            var snapshot = new CombatRuntimeXelorTelefragFixtureSnapshot(
                xelorCellId: new MapPoint(5, 4).CellId,
                anchorCellId: new MapPoint(4, 4).CellId,
                targetCellId: new MapPoint(6, 4).CellId,
                anchorFree: true,
                compliceLegal: true,
                teleportationLegal: true,
                consumerLegal: true,
                hasSeededComplice: false,
                hasSeededTelefrag: false,
                compliceSpellId: 13287,
                teleportationSpellId: 13252,
                consumerSpellId: 13261,
                availableAp: 6,
                compliceApCost: 2,
                teleportationApCost: 3,
                telefragRewardAp: 2,
                consumerApCost: 3,
                sequenceValue: 24d,
                bestSimpleTurnValue: 20d,
                targetWaterResistance: 50,
                targetFireResistance: -50);

            Assert.True(CombatRuntimeScenario.ApplyXelorTelefragChainFixture(run, snapshot));
            Assert.True(run.ScenarioXelorTelefragFixtureValid);
            Assert.Equal(snapshot.XelorCellId, run.ScenarioXelorSourceCellId);
            Assert.Equal(snapshot.AnchorCellId, run.ScenarioXelorAnchorCellId);
            Assert.Equal(snapshot.TargetCellId, run.ScenarioXelorTargetCellId);
            Assert.Equal(24d, run.ScenarioXelorSequenceValue);
            Assert.Equal(20d, run.ScenarioXelorSimpleTurnValue);
            Assert.Equal(50, run.ScenarioXelorTargetWaterResistance);
            Assert.Equal(-50, run.ScenarioXelorTargetFireResistance);
            Assert.Empty(run.ScenarioSeededEnemyCells);
        }

        [Fact]
        public void XelorTelefragChainScenarioSelectsOnlyTheBestProfitableFixture()
        {
            var unprofitable = XelorFixtureSnapshot(4, 20d, 24d);
            var profitable = XelorFixtureSnapshot(8, 30d, 20d);
            var smallerMargin = XelorFixtureSnapshot(12, 25d, 20d);

            var selected = CombatRuntimeScenario.SelectXelorTelefragChainFixture(
                new[] { unprofitable, smallerMargin, profitable });

            Assert.Same(profitable, selected);
        }

        [Fact]
        public void XelorTelefragChainArenaApplyMarksAnInvalidFixtureAsSetupFailure()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                MapId = 177475586,
                FightCreated = true
            };
            var snapshot = new CombatRuntimeXelorTelefragFixtureSnapshot(
                xelorCellId: 229,
                anchorCellId: 202,
                targetCellId: 175,
                anchorFree: true,
                compliceLegal: true,
                teleportationLegal: true,
                consumerLegal: true,
                hasSeededComplice: false,
                hasSeededTelefrag: false,
                compliceSpellId: 13287,
                teleportationSpellId: 88,
                consumerSpellId: 13261,
                availableAp: 6,
                compliceApCost: 2,
                teleportationApCost: 2,
                telefragRewardAp: 2,
                consumerApCost: 3,
                sequenceValue: 16d,
                bestSimpleTurnValue: 32d);

            Assert.False(CombatRuntimeScenario.ApplyXelorTelefragChainFixture(run, snapshot));
            Assert.Equal("scenario-setup-failed", run.StopReason);
            Assert.False(CombatRuntimeRunner.ShouldStartFightAfterScenarioSetup(
                new CombatRuntimeOptions
                {
                    Breed = PlayableBreedEnum.Xelor,
                    Scenario = "xelor-telefrag-chain",
                    MapId = 177475586
                },
                run));
        }

        [Fact]
        public void XelorHistoryOnlyCooldownProjectsAChainToRoundTwo()
        {
            var proofRound = CombatRuntimeXelorProofRound.Resolve(
                currentRound: 1,
                new[]
                {
                    new CombatRuntimeXelorCastAvailability(
                        legalNow: true,
                        legalIgnoringHistory: true,
                        initialCooldown: 0),
                    new CombatRuntimeXelorCastAvailability(
                        legalNow: false,
                        legalIgnoringHistory: true,
                        initialCooldown: 1),
                    new CombatRuntimeXelorCastAvailability(
                        legalNow: true,
                        legalIgnoringHistory: true,
                        initialCooldown: 0)
                });
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                MapId = 177475586,
                FightCreated = true
            };
            var snapshot = new CombatRuntimeXelorTelefragFixtureSnapshot(
                xelorCellId: new MapPoint(5, 4).CellId,
                anchorCellId: new MapPoint(4, 4).CellId,
                targetCellId: new MapPoint(6, 4).CellId,
                anchorFree: true,
                compliceLegal: true,
                teleportationLegal: true,
                consumerLegal: true,
                hasSeededComplice: false,
                hasSeededTelefrag: false,
                compliceSpellId: 13287,
                teleportationSpellId: 13252,
                consumerSpellId: 13261,
                availableAp: 6,
                compliceApCost: 2,
                teleportationApCost: 3,
                telefragRewardAp: 2,
                consumerApCost: 3,
                sequenceValue: 124d,
                bestSimpleTurnValue: 102d,
                targetWaterResistance: 50,
                targetFireResistance: -60,
                proofRound: proofRound);

            Assert.Equal(2, proofRound);
            Assert.True(CombatRuntimeScenario.ApplyXelorTelefragChainFixture(run, snapshot));
            Assert.Equal(2, run.ScenarioXelorProofRound);
            Assert.Equal(124d, run.ScenarioXelorSequenceValue);
            Assert.Equal(102d, run.ScenarioXelorSimpleTurnValue);
        }

        [Theory]
        [InlineData(SpellCastResult.HISTORY_ERROR, SpellCastResult.OK, 2)]
        [InlineData(SpellCastResult.NO_LOS, SpellCastResult.OK, -1)]
        [InlineData(SpellCastResult.NOT_ENOUGH_AP, SpellCastResult.OK, -1)]
        public void XelorProofRoundProjectsOnlyAHistoryError(
            SpellCastResult currentResult,
            SpellCastResult resultIgnoringHistory,
            int expectedProofRound)
        {
            var availability = CombatRuntimeXelorCastAvailability.FromCastResults(
                currentResult,
                resultIgnoringHistory,
                initialCooldown: 1);

            Assert.Equal(
                expectedProofRound,
                CombatRuntimeXelorProofRound.Resolve(1, new[] { availability }));
        }

        [Theory]
        [InlineData(SpellCastResult.CELL_NOT_FREE, SpellCastResult.HISTORY_ERROR, SpellCastResult.OK, true, true)]
        [InlineData(SpellCastResult.CELL_NOT_FREE, SpellCastResult.NO_LOS, SpellCastResult.NO_LOS, true, false)]
        [InlineData(SpellCastResult.CELL_NOT_FREE, SpellCastResult.HISTORY_ERROR, SpellCastResult.OK, false, false)]
        public void XelorFutureTeleportationRequiresTheVerifiedCompliceOccupancy(
            SpellCastResult currentResult,
            SpellCastResult futureOccupiedResult,
            SpellCastResult futureOccupiedIgnoringHistoryResult,
            bool compliceWillOccupyAnchor,
            bool expectedLegal)
        {
            var availability = CombatRuntimeXelorFutureCastAvailability.Resolve(
                currentResult,
                futureOccupiedResult,
                futureOccupiedIgnoringHistoryResult,
                compliceWillOccupyAnchor,
                initialCooldown: 1);

            Assert.Equal(expectedLegal, availability.LegalIgnoringHistory);
        }

        [Fact]
        public void Reengage_BestSafePartialRouteIsNotReportedAsUnusedMovement()
        {
            var decision = "nearest_enemy_distance=9 reason=reengage reengage_partial_best";

            Assert.False(CombatRuntimeRules.IsUnfinishedReengagement(
                decision,
                remainingMp: 2,
                preferredMaxDistance: 6));
        }

        [Fact]
        public void Reengage_UnexplainedPartialRouteWithMovementLeftIsReported()
        {
            var decision = "nearest_enemy_distance=9 reason=reengage";

            Assert.True(CombatRuntimeRules.IsUnfinishedReengagement(
                decision,
                remainingMp: 2,
                preferredMaxDistance: 6));
        }

        [Fact]
        public void XelorWater_RalentissementIsARegisteredDominantSpell()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Xelor, AdventurerElement.Water);

            Assert.Contains(13242, BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
        }

        [Fact]
        public void OsamodasLowLevelSummons_AlwaysUseCellTargeting()
        {
            var policy = new OsamodasAdventurerPolicy();

            Assert.True(policy.UsesCellTargeting(13998, null));
            Assert.True(policy.UsesCellTargeting(14006, null));
            Assert.True(OsamodasAdventurerPolicy.IsOsamodasSummonSpell(13998));
            Assert.True(OsamodasAdventurerPolicy.IsOsamodasSummonSpell(14006));
            Assert.False(OsamodasAdventurerPolicy.IsOsamodasSummonSpell(35));
        }

        [Fact]
        public void XelorCompliceAndCadran_AlwaysUseCellTargeting()
        {
            var policy = new XelorAdventurerPolicy();

            Assert.True(policy.UsesCellTargeting(13287, null));
            Assert.True(policy.UsesCellTargeting(13258, null));
            Assert.False(policy.UsesCellTargeting(13254, null));
        }

        [Theory]
        [InlineData(AdventurerElement.Water, false)]
        [InlineData(AdventurerElement.Air, false)]
        [InlineData(AdventurerElement.Fire, true)]
        [InlineData(AdventurerElement.Earth, true)]
        public void XelorOnlyReservesTheCompliceForExactFireAndEarthSetups(
            AdventurerElement element,
            bool expected)
        {
            Assert.Equal(expected, XelorTelefragAdvisor.ShouldReserveCompliceForExactSetup(element));
        }

        [Fact]
        public void XelorTeleportation_RequiresARealSymmetricCollision()
        {
            var resolution = XelorTelefragTacticalRules.ResolveSymmetricMove(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                new XelorActorPosition(10, 4, 4),
                new XelorActorPosition(20, 5, 4),
                new[]
                {
                    new XelorActorPosition(10, 4, 4),
                    new XelorActorPosition(20, 5, 4),
                    new XelorActorPosition(30, 6, 4)
                });

            Assert.True(resolution.CreatesTelefrag);
            Assert.Equal(30, resolution.CollidedActorId);
        }

        [Fact]
        public void XelorFireSablier_IsAllowedAsDirectDamage()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 13261,
                IsDamage = true,
                EstimatedDamage = 40
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                AdventurerContext.CreateTest(PlayableBreedEnum.Xelor, AdventurerElement.Fire),
                candidate));
            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(
                AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Earth),
                candidate));
        }

        [Fact]
        public void XelorTelefragAdvisor_KeepsAPlayableTelefragAheadOfALethalSimpleHit()
        {
            var choice = XelorTelefragTacticalRules.ChooseAttack(
                targetLife: 80,
                directDamageValue: 80d,
                telefragSequenceValue: 140d,
                createsTelefrag: true);

            Assert.Equal(XelorAttackChoice.TelefragSequence, choice);
        }

        [Fact]
        public void XelorTelefragAdvisor_DoesNotStageTwoAlternativeCompliceCells()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "XelorTelefragAdvisor.cs");

            Assert.Contains("complice proposal already staged", source);
            Assert.Contains("actions.ProposedCandidates.Any", source);
        }

        [Fact]
        public void LegacyDuelScenario_DoesNotRunForAnAdventurerVersusAdventurerFight()
        {
            var options = new CombatRuntimeOptions
            {
                OpponentBreedName = "Iop"
            };

            Assert.False(CombatRuntimeScenario.ShouldApply(options));
        }

        [Fact]
        public void OsamodasBouftou_IsNotRejectedByTheSpecialSpellRegistry()
        {
            var candidate = new AdventurerCandidate { SpellId = 13998 };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                AdventurerContext.CreateTest(PlayableBreedEnum.Osamodas, AdventurerElement.Earth), candidate));
            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(
                AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Earth), candidate));
        }

        [Theory]
        [InlineData(13052)]
        [InlineData(13058)]
        public void CraSelfBuffs_AreAllowedOnlyForCra(int spellId)
        {
            var cra = AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Air);
            var otherBreed = AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Earth);
            var candidate = new AdventurerCandidate { SpellId = spellId, IsDamage = false };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(cra, candidate));
            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(otherBreed, candidate));
        }

        [Fact]
        public void BuildShortTrace_ContainsStateDecisionsActionsAndEndReason()
        {
            var run = new CombatRuntimeRun
            {
                Iteration = 1,
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Steamer,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                Turn = 1,
                Start = new CombatRuntimeActorState { CellId = 343, Ap = 7, Mp = 3, LifePoints = 579 },
                End = new CombatRuntimeActorState { CellId = 371, Ap = 5, Mp = 2, LifePoints = 579 },
                Decisions = new List<string> { "[AdventurerAI] Steamer Fire: cast Flibuste" },
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction { Kind = "spell", SpellId = 3206, TargetId = -2, Display = "spell source=-1 spellId=3206" }
                },
                EndReason = "turn-ended"
            });

            var trace = CombatRuntimeReport.BuildShortTrace(new[] { run });

            Assert.Single(trace);
            Assert.Contains("timeline=1", trace[0]);
            Assert.Contains("turn=1", trace[0]);
            Assert.Contains("start cell=343 AP=7 MP=3 HP=579", trace[0]);
            Assert.Contains("Flibuste", trace[0]);
            Assert.Contains("spell source=-1 spellId=3206", trace[0]);
            Assert.Contains("end cell=371 AP=5 MP=2 HP=579", trace[0]);
            Assert.Contains("reason=turn-ended", trace[0]);
        }

        [Fact]
        public void Recorder_AssociatesOnlyAdventurerActionsToTheCurrentTurn()
        {
            var recorder = new CombatRuntimeRecorder();
            recorder.RecordTurnStart(-1, 343, 1, true);

            recorder.Record(
                new GameActionFightSpellCastMessage(1, -2, false, true, -1, 326, 0, 148, 1, new short[0]),
                0,
                0,
                null);
            recorder.Record(
                new GameActionFightSpellCastMessage(2, -1, false, true, -2, 326, 0, 148, 1, new short[0]),
                0,
                0,
                null);

            Assert.Equal(0, recorder.Actions[1].AdventurerTurn);
            Assert.Equal(1, recorder.Actions[2].AdventurerTurn);
        }

        [Fact]
        public void Recorder_NormalizesUnsignedLifeLossForTraceDisplay()
        {
            var recorder = new CombatRuntimeRecorder();
            recorder.Record(
                new GameActionFightLifePointsLostMessage(
                    98,
                    -4,
                    -4,
                    unchecked((uint)-49),
                    unchecked((uint)-3),
                    0),
                0,
                0,
                null);

            var action = Assert.Single(recorder.Actions);
            Assert.Equal(-49, action.Loss);
            Assert.Equal(-3, action.PermanentDamages);
            Assert.Contains("loss=-49", action.Display);
            Assert.DoesNotContain("4294967247", action.Display);
        }

        [Fact]
        public void AdventurerDuel_IsDisabledWhenMonsterIsSelected()
        {
            var options = CombatRuntimeOptions.FromArgs(new[]
            {
                "--opponent-breed", "Iop",
                "--monster-id", "260"
            });

            Assert.False(options.AdventurerDuel);
        }

        [Theory]
        [InlineData("started", true)]
        [InlineData("ai_completed", false)]
        [InlineData("cannot_play", false)]
        [InlineData(null, false)]
        public void RuntimeTurnRecorder_WaitsForBrainCallbackWhileExecutionIsRunning(
            string executionStatus,
            bool expected)
        {
            Assert.Equal(
                expected,
                CombatRuntimeRunner.ShouldWaitForExecutionCallback(executionStatus));
        }

        [Fact]
        public void Sram_ReportsSelfDamageAfterOwnTrap()
        {
            var run = new CombatRuntimeRun
            {
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Sram,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "mark",
                ActorId = -1,
                SpellId = 79
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "message",
                MessageType = "GameActionFightTriggerGlyphTrapMessage"
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 9846
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -1,
                Loss = 231
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "SRAM_SELF_DAMAGE_FROM_OWN_TRAP");
        }

        [Fact]
        public void Xelor_ShieldDamageCountsAsOffensivePayoff()
        {
            var run = new CombatRuntimeRun
            {
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Xelor,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "shield",
                ActorId = -1,
                TargetId = -2,
                Loss = 0,
                Delta = 118
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_NO_DAMAGE");
        }

        [Fact]
        public void SummonerDamage_IsAcceptedAsBlockedLineOfSightPayoff()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Osamodas,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "adventurer-blocked-los"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                EndCellId = 343
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -2,
                TargetId = 31725002,
                Loss = 40
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_BLOCKED_LOS_NO_PAYOFF");

            run.Breed = PlayableBreedEnum.Sadida;
            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_BLOCKED_LOS_NO_PAYOFF");
        }

        [Fact]
        public void MovementLoop_WithinOneTurnIsNotReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Pandawa,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 233
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 246
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 233
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart",
                ActorId = -1,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 2,
                SpellId = 695
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 100
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MOVEMENT_LOOP");
        }

        [Fact]
        public void MovementLoop_PathSplitAcrossOneTurnIsNotReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Steamer,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move", ActorId = -1, AdventurerTurn = 2, EndCellId = 203
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move", ActorId = -1, AdventurerTurn = 2, EndCellId = 217
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move", ActorId = -1, AdventurerTurn = 3, EndCellId = 203
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MOVEMENT_LOOP");
        }

        [Fact]
        public void ZobalMaskChurn_WithShieldProgressIsNotReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 13386,
                HasObservedUsefulEffect = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 13397,
                HasObservedUsefulEffect = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "buff", ActorId = -1, SpellId = 13397,
                Loss = 1020
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 13387,
                HasObservedUsefulEffect = true
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ZOBAL_MASK_CHURN_WITHOUT_ATTACK");
        }

        [Fact]
        public void ZobalMaskChurn_WithoutSupportRemainsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 13386,
                HasObservedUsefulEffect = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 13387,
                HasObservedUsefulEffect = true
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ZOBAL_MASK_CHURN_WITHOUT_ATTACK");
        }

        [Fact]
        public void OsamodasSummonCycle_AcceptsOneCurrentSummonWithUsefulFollowUp()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Osamodas,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "osamodas-summon-cycle"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 13998
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 12555,
                HasObservedUsefulEffect = true
            });

            var violations = CombatRuntimeRules.FindViolations(run).ToList();
            Assert.DoesNotContain(violations, violation => violation.Code.StartsWith("OSAMODAS_"));
        }

        [Fact]
        public void OsamodasInformoTransform_RequiresAscendantAndRealReinvocation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Osamodas,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "osamodas-informo-transform"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 13998
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 },
                SummonActorIds = new[] { -3d },
                SummonMonsterIds = new[] { 5813 }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -3, AdventurerTurn = 0, SpellId = 14161
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -3, AdventurerTurn = 0, SpellId = 14235,
                TargetId = -3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 },
                SummonActorIds = new[] { -4d },
                SummonMonsterIds = new[] { 5792 }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 2, SpellId = 12615,
                HasObservedUsefulEffect = true
            });

            var violations = CombatRuntimeRules.FindViolations(run).ToList();
            Assert.DoesNotContain(violations, violation => violation.Code.StartsWith("OSAMODAS_"));
        }

        [Fact]
        public void OsamodasInformoTransform_ReportsSilentInformo()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Osamodas,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "osamodas-informo-transform"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 13998
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonActorIds = new[] { -3d },
                SummonMonsterIds = new[] { 5813 }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "OSAMODAS_INFORMO_ASCENDANT_NOT_CAST");
        }

        [Fact]
        public void ForgelanceWater_AcceptsElementalLanceSetupBeforeJormun()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Forgelance,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "forgelance-lance-payoff"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 23392
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 },
                SummonActorIds = new double[] { -3 },
                SummonMonsterIds = new[] { ForgelanceMechanicAdvisor.LanceMonsterId }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 23268,
                CellId = 217
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost", ActorId = -1, AdventurerTurn = 1, TargetId = -2, Loss = 120
            });

            var violations = CombatRuntimeRules.FindViolations(run).ToList();
            Assert.DoesNotContain(violations, violation => violation.Code == "FORGELANCE_LANCE_NOT_ESTABLISHED");
            Assert.DoesNotContain(violations, violation => violation.Code == "FORGELANCE_SETUP_WITHOUT_LANCE");
            Assert.DoesNotContain(violations, violation => violation.Code == "FORGELANCE_LANCE_PAYOFF_NOT_PLAYED");
        }

        [Fact]
        public void ForgelanceWater_LanceRecallLifecycleMayReuseItsCellOnce()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Forgelance,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "forgelance-lance-payoff"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 23392
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 },
                SummonActorIds = new double[] { -3 },
                SummonMonsterIds = new[] { ForgelanceMechanicAdvisor.LanceMonsterId }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, AdventurerTurn = 1, SpellId = 23319
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost", ActorId = -1, AdventurerTurn = 1, TargetId = -2, Loss = 90
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 1, Delta = 1,
                SummonCellIds = new[] { 217 }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "SUMMON_DUPLICATE_CELL");
            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "FORGELANCE_LANCE_PAYOFF_NOT_PLAYED");
        }

        [Fact]
        public void RepeatedSummonProtocolMessageDoesNotCountAsDuplicateCell()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sacrieur,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "matrix"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 8, ActionId = 181,
                SummonCellIds = new[] { 242 }, SummonActorIds = new[] { -13d }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 8, ActionId = 181,
                SummonCellIds = new[] { 242 }, SummonActorIds = new[] { -12d }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "SUMMON_DUPLICATE_CELL");
        }

        [Fact]
        public void DistinctSummonEventsOnTheSameCellRemainAViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sacrieur,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "matrix"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 8, ActionId = 181,
                SummonCellIds = new[] { 242 }, SummonActorIds = new[] { -12d }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -1, AdventurerTurn = 8, ActionId = 182,
                SummonCellIds = new[] { 242 }, SummonActorIds = new[] { -13d }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "SUMMON_DUPLICATE_CELL");
        }

        [Fact]
        public void SummonCellMayBeReusedAfterPreviousSummonMovesAway()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "xelor-telefrag"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -3, AdventurerTurn = 2, ActionId = 181,
                SummonCellIds = new[] { 202 }, SummonActorIds = new[] { -10d }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move", ActorId = -10, EndCellId = 258, Steps = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "summon", ActorId = -3, AdventurerTurn = 2, ActionId = 182,
                SummonCellIds = new[] { 202 }, SummonActorIds = new[] { -11d }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "SUMMON_DUPLICATE_CELL");
        }

        [Fact]
        public void BlockedLineOfSight_AcceptsMovementVisibleInTurnStates()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sram,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire,
                Scenario = "adventurer-blocked-los"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Start = new CombatRuntimeActorState { CellId = 227 },
                End = new CombatRuntimeActorState { CellId = 117 }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_BLOCKED_LOS_NO_DETOUR");
        }

        [Fact]
        public void BlockedLineOfSight_AcceptsEliotropePortalRouteSetup()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire,
                Scenario = "adventurer-blocked-los",
                AdventurerTurnCount = 4
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell", ActorId = -1, SpellId = 14574
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_BLOCKED_LOS_NO_DETOUR"
                    || violation.Code == "ADVENTURER_BLOCKED_LOS_NO_PAYOFF"
                    || violation.Code == "ELIOTROPE_PORTAL_SETUP_WITHOUT_DAMAGE_WINDOW");
        }

        [Fact]
        public void SharedRules_AcceptUsefulApproachTowardNegativeEnemyId()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Pandawa,
                AdventurerTurnCount = 3
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart", ActorId = -1, CellId = 384
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart", ActorId = -2, CellId = 33
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart", ActorId = 31725002, CellId = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart", ActorId = -1, CellId = 326
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "turnStart", ActorId = -2, CellId = 32
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "COMBAT_RUNTIME_NO_PROGRESS");
        }

        [Fact]
        public void SharedRules_NoProgressDoesNotCombineTurnsAcrossAnalyzedTeamMembers()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Ouginak,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                AdventurerTurnCount = 8
            };

            for (var turn = 1; turn <= 3; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn * 3 - 2,
                    Turn = turn,
                    ActorId = -3,
                    ActorName = "Ecaflip ally",
                    ActorRole = "analyzed",
                    ActorBreed = "Ecaflip",
                    ActorElement = "Air",
                    Analyzed = true,
                    Actions = new List<CombatRuntimeAction>
                    {
                        new CombatRuntimeAction
                        {
                            Kind = "spell",
                            ActorId = -3,
                            SpellId = 12857,
                            AdventurerTurn = turn
                        }
                    }
                });
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn * 3 - 1,
                    Turn = turn,
                    ActorId = -2,
                    ActorName = "Iop ally",
                    ActorRole = "analyzed",
                    ActorBreed = "Iop",
                    ActorElement = "Water",
                    Analyzed = true,
                    Actions = new List<CombatRuntimeAction>
                    {
                        new CombatRuntimeAction
                        {
                            Kind = "spell",
                            ActorId = -2,
                            SpellId = 13068,
                            AdventurerTurn = turn
                        }
                    }
                });
            }

            for (var turn = 1; turn <= 2; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn * 3,
                    Turn = turn,
                    ActorId = -1,
                    ActorName = "Ouginak ally",
                    ActorRole = "analyzed",
                    ActorBreed = "Ouginak",
                    ActorElement = "Earth",
                    Analyzed = true
                });
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "COMBAT_RUNTIME_NO_PROGRESS");
        }

        [Fact]
        public void SharedRules_NoProgressReportsTheStalledAnalyzedActor()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Ouginak,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                AdventurerTurnCount = 3
            };

            for (var turn = 1; turn <= 3; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    Turn = turn,
                    ActorId = -2,
                    ActorName = "Stalled Ouginak",
                    ActorRole = "analyzed",
                    ActorBreed = "Ouginak",
                    ActorElement = "Earth",
                    Analyzed = true
                });
            }

            var violation = Assert.Single(
                CombatRuntimeRules.FindViolations(run)
                    .Where(candidate => candidate.Code == "COMBAT_RUNTIME_NO_PROGRESS"));
            Assert.Equal(-2d, violation.ActorId);
            Assert.Equal("Stalled Ouginak", violation.ActorName);
            Assert.Equal("Ouginak", violation.ActorBreed);
            Assert.Equal("Earth", violation.ActorElement);
        }

        [Fact]
        public void Eniripsa_ReengageWithUnusedMpOutsidePreferredRange_IsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eniripsa,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                ActorRole = "adventurer",
                Start = new CombatRuntimeActorState { Mp = 3 },
                End = new CombatRuntimeActorState { Mp = 2 },
                Decisions = new List<string>
                {
                    "[AdventurerAI] Eniripsa MovePolicy Eniripsa support line policy end cell=259 score=-108.0 reason=reengage",
                    "[AdventurerAI] Eniripsa MovePolicy Eniripsa support line policy current_cell=245 chosen_final_cell=259 nearest_enemy_distance=11"
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_REENGAGE_WITH_UNUSED_MP");
        }

        [Fact]
        public void BehaviorMonitor_IgnoresFreeTriggeredSubSpells()
        {
            Assert.False(Stump.Server.WorldServer.Game.Fights.Behavior.WorldServerBehaviorMonitor
                .IsActionPointSpendingCast(null));
            Assert.True(Stump.Server.WorldServer.Game.Fights.Behavior.WorldServerBehaviorMonitor
                .IsActionPointSpendingCast(3));
        }

        [Fact]
        public void SramTrapSetup_IsAcceptedWhenTheBlockedTargetCannotTriggerIt()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sram,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire,
                Scenario = "adventurer-blocked-los"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                EndCellId = 343
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 65
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ADVENTURER_BLOCKED_LOS_NO_PAYOFF"
                    || violation.Code == "ADVENTURER_BLOCKED_LOS_IDLE_TURNS");
        }

        [Fact]
        public void Roublard_BotteBombMoveRequiresEnteringTheSeededWall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "roublard-useful-bomb-move"
            };
            run.ScenarioSeededBombCells.Add(343);
            run.ScenarioSeededBombCells.Add(382);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -2,
                SpellId = 2795,
                Display = "spell source=-1 spellId=2795"
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -2,
                CellId = 452,
                EndCellId = 343,
                Steps = 1
            });

            Assert.Empty(CombatRuntimeRules.FindViolations(run));
        }

        [Fact]
        public void Roublard_EntourloupeDetonateRequiresSwapThenDetonateur()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-entourloupe-detonate"
            };
            run.ScenarioSeededBombCells.Add(400);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 2803,
                Display = "spell source=-1 spellId=2803"
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_ENTOURLOUPE_SKIPPED_DETONATION");
        }

        [Theory]
        [InlineData(2803, 2778)]
        [InlineData(13439, 13432)]
        public void Roublard_EntourloupeDetonatePassesWhenSwapAndDetonateurAreUsed(
            int entourloupeSpellId,
            int detonateurSpellId)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-entourloupe-detonate"
            };
            run.ScenarioSeededBombCells.Add(400);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = entourloupeSpellId
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = detonateurSpellId
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_MISSED_ENTOURLOUPE_DETONATION_SWAP"
                    || violation.Code == "ROUBLARD_ENTOURLOUPE_SKIPPED_DETONATION");
        }

        [Fact]
        public void Roublard_EntourloupeEscapeRequiresTheSwap()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-entourloupe-escape"
            };
            run.ScenarioSeededBombCells.Add(400);

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_MISSED_ENTOURLOUPE_ESCAPE");
        }

        [Fact]
        public void Roublard_EmptyWallCreatedThisTurnIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -1,
                Turn = 2,
                TimelineTurn = 3,
                Start = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 12,
                    BombCellIds = { 329 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = 30,
                            CellId = 500,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 9,
                    BombCellIds = { 329, 410 },
                    WallCellIds = { 370 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = 30,
                            CellId = 500,
                            Alive = true
                        }
                    }
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_EMPTY_WALL");
        }

        [Fact]
        public void Roublard_WallCreatedWhileRemovingTheLastEnemyIsNotAnEmptyWall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -1,
                Turn = 2,
                TimelineTurn = 3,
                Start = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 12,
                    BombCellIds = { 329 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = 30,
                            CellId = 500,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 2,
                    BombCellIds = { 329, 410 },
                    WallCellIds = { 370 },
                    Targets =
                    {
                        // The Roublard finished the target this turn, so no
                        // living enemy remains to route through the new wall.
                        new CombatRuntimeTargetState
                        {
                            Id = 30,
                            CellId = 500,
                            Alive = false
                        }
                    }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_EMPTY_WALL");
        }

        [Fact]
        public void Roublard_WallThroughAnEnemyIsNotAnEmptyWall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -1,
                Turn = 2,
                TimelineTurn = 3,
                Start = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 12,
                    BombCellIds = { 329 }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 9,
                    BombCellIds = { 329, 410 },
                    WallCellIds = { 370 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = 30,
                            CellId = 370,
                            Alive = true
                        }
                    }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_EMPTY_WALL");
        }

        [Fact]
        public void Roublard_SeededWallIsNotReportedAsAnEmptyWall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-push-into-wall"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -1,
                Turn = 1,
                TimelineTurn = 1,
                Start = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 12,
                    BombCellIds = { 329, 410 },
                    WallCellIds = { 370 }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 300,
                    Ap = 10,
                    BombCellIds = { 329, 410 },
                    WallCellIds = { 370 }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_EMPTY_WALL");
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 3)]
        public void RoublardFixture_SeedsBombAtTheLearnedSpellLevel(
            short learnedSpellLevel,
            short expectedSeedLevel)
        {
            Assert.Equal(
                expectedSeedLevel,
                CombatRuntimeScenario.ResolveRoublardSeedSpellLevel(learnedSpellLevel));
        }

        [Theory]
        [InlineData(ElementType.Fire, 13444)]
        [InlineData(ElementType.Air, 13435)]
        [InlineData(ElementType.Water, 13436)]
        [InlineData(ElementType.Earth, 13491)]
        public void RoublardFixtureUsesCurrent273BombSpellIds(
            ElementType element,
            int expectedSpellId)
        {
            Assert.Equal(
                expectedSpellId,
                CombatRuntimeScenario.ResolveRoublardBombSpell(element));
        }

        [Fact]
        public void Roublard_ObservedSafeDetonationKillIsNotPremature()
        {
            const double enemyId = 31725002;
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-incomplete-wall"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Turn = 1,
                ActorId = -1,
                Analyzed = true,
                Start = new CombatRuntimeActorState
                {
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 120,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 0,
                            Alive = false
                        }
                    }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -2,
                SpellId = 2778,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -2,
                TargetId = -2,
                SpellId = 2822
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -2,
                TargetId = enemyId,
                Loss = 120
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PREMATURE_DETONATION");
        }

        [Fact]
        public void Roublard_StaleBombCleanupPreservesAnExistingWall()
        {
            const double enemyId = 31725002;
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-exploitable-wall"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Turn = 6,
                ActorId = -1,
                Analyzed = true,
                Start = new CombatRuntimeActorState
                {
                    BombCellIds = { 175, 215, 296 },
                    WallCellIds = { 188, 202 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 1200,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    BombCellIds = { 175, 215 },
                    WallCellIds = { 188, 202 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 1200,
                            Alive = true
                        }
                    }
                }
            });
            var detonation = new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -5,
                SpellId = 13432,
                CellId = 296,
                AdventurerTurn = 6
            };
            run.Actions.Add(detonation);

            Assert.True(CombatRuntimeRules.IsObservedSafeRoublardDetonation(run, detonation));
            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PREMATURE_DETONATION");
        }

        [Fact]
        public void Roublard_CurrentDetonatorStillRejectsNonLethalWallBomb()
        {
            const double enemyId = 31725002;
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-exploitable-wall"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Turn = 6,
                ActorId = -1,
                Analyzed = true,
                Start = new CombatRuntimeActorState
                {
                    BombCellIds = { 175, 215 },
                    WallCellIds = { 188, 202 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 1200,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    BombCellIds = { 175 },
                    WallCellIds = { 188, 202 },
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 1200,
                            Alive = true
                        }
                    }
                }
            });
            var detonation = new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 13432,
                CellId = 215,
                AdventurerTurn = 6
            };
            run.Actions.Add(detonation);

            Assert.False(CombatRuntimeRules.IsObservedSafeRoublardDetonation(run, detonation));
            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PREMATURE_DETONATION");
        }

        [Fact]
        public void Roublard_PolicyLethalButSurvivingTargetRemainsPremature()
        {
            const double enemyId = 31725002;
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Scenario = "roublard-incomplete-wall"
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Turn = 10,
                ActorId = -1,
                Analyzed = true,
                Decisions =
                {
                    "RoublardDetonation estimated_damage=556 lethal=True"
                },
                Start = new CombatRuntimeActorState
                {
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 584,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = enemyId,
                            LifePoints = 310,
                            Alive = true
                        }
                    }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = enemyId,
                SpellId = 2794,
                AdventurerTurn = 10
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = enemyId,
                Loss = 56,
                AdventurerTurn = 10
            });
            var detonation = new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -2,
                SpellId = 2778,
                AdventurerTurn = 10
            };
            run.Actions.Add(detonation);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -2,
                TargetId = -2,
                SpellId = 2822
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -2,
                TargetId = enemyId,
                Loss = 218
            });

            Assert.False(CombatRuntimeRules.IsObservedSafeRoublardDetonation(run, detonation));
            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PREMATURE_DETONATION");
        }

        [Fact]
        public void Roublard_UtilityCastWithoutTargetMovementIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "roublard-useful-bomb-move"
            };
            run.ScenarioSeededBombCells.Add(343);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -2,
                SpellId = 2801,
                Display = "spell source=-1 spellId=2801"
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PLACEMENT_CAST_NO_EFFECT");
        }

        [Fact]
        public void Roublard_UnrelatedTargetStateMovementDoesNotHideAFailedPlacement()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                AdventurerTurn = 1,
                SpellId = 2801
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 296 } }
                },
                End = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 324 } }
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PLACEMENT_CAST_NO_EFFECT");
        }

        [Fact]
        public void Roublard_CastTargetStateMovementCountsWhenTheProtocolOmitsTheMoveMessage()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                AdventurerTurn = 1,
                SpellId = 2801
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -4, CellId = 296 } }
                },
                End = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -4, CellId = 324 } }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PLACEMENT_CAST_NO_EFFECT");
        }

        [Fact]
        public void Roublard_SelfTargetedAimantationCountsMovedEnemyFromTurnState()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -1,
                AdventurerTurn = 4,
                SpellId = 2801,
                Display = "spell source=-1 spellId=2801 target=-1"
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 4,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 296 } }
                },
                End = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 311 } }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PLACEMENT_CAST_NO_EFFECT");
        }

        [Fact]
        public void Roublard_SelfTargetedAimantationWithoutTargetMovementIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -1,
                AdventurerTurn = 4,
                SpellId = 2801,
                Display = "spell source=-1 spellId=2801 target=-1"
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 4,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 296 } }
                },
                End = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 296 } }
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_PLACEMENT_CAST_NO_EFFECT");
        }

        [Fact]
        public void Roublard_AimantationBombMoveAndWallDamageCountsAsWallEntry()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                Scenario = "roublard-aimantation-into-wall"
            };
            run.ScenarioSeededBombCells.Add(279);
            run.ScenarioSeededBombCells.Add(306);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -1,
                AdventurerTurn = 1,
                SpellId = 2801
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -3,
                AdventurerTurn = 1,
                CellId = 306,
                EndCellId = 320,
                Steps = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "mark",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 13465,
                Active = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "message",
                AdventurerTurn = 0
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = 42,
                AdventurerTurn = 1,
                Loss = 135
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_AIMANTATION_MISSED_WALL_ENTRY");
        }

        [Fact]
        public void Roublard_PushIntoWallRequiresAnEnemyToEnterTheSeededWall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = DofusProtocol.Enums.PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth,
                Scenario = "roublard-push-into-wall"
            };
            run.ScenarioSeededBombCells.Add(343);
            run.ScenarioSeededBombCells.Add(382);

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_MISSED_WALL_ENTRY");
        }

        [Fact]
        public void Roublard_LinePlacementRejectsOffLineCaster()
        {
            Assert.True(RoublardBombAdvisor.IsLinePlacementAllowed(new MapPoint(343), new MapPoint(357)));
            Assert.False(RoublardBombAdvisor.IsLinePlacementAllowed(new MapPoint(343), new MapPoint(384)));
        }

        [Fact]
        public void Eliotrope_PortalEntryFollowedByExitIsNotReportedAsEndingOnPortal()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "mark",
                ActorId = -1,
                SpellId = 14574,
                MarkId = 1,
                CellId = 202,
                Active = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 202,
                Steps = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 270,
                Steps = 6
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_USED_PORTAL_WITHOUT_ESCAPE");
        }

        [Fact]
        public void Eliotrope_FinalTurnCellOverridesAMissingPortalExitMessage()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "mark",
                ActorId = -1,
                SpellId = 14574,
                MarkId = 1,
                CellId = 202,
                Active = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 202,
                Steps = 2
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                End = new CombatRuntimeActorState { CellId = 270 }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_USED_PORTAL_WITHOUT_ESCAPE");
        }

        [Fact]
        public void Eliotrope_ActuallyEndingMovementOnPortalIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "mark",
                ActorId = -1,
                SpellId = 14574,
                MarkId = 1,
                CellId = 202,
                Active = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerTurn = 1,
                EndCellId = 202,
                Steps = 2
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_USED_PORTAL_WITHOUT_ESCAPE");
        }

        [Fact]
        public void Eliotrope_CicatrisationIsNotReportedAsDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 14587,
                TargetId = -1,
                CellId = 189
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_DelayedDamageWithoutPlannerDecisionIsNotReportedAsDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 3,
                EndReason = "turn-ended",
                Decisions = new List<string>(),
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 257, LifePoints = 1000 } }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 3,
                SpellId = 14584,
                TargetId = -2,
                CellId = 257,
                Outcome = "useful",
                HasObservedUsefulEffect = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                AdventurerTurn = 3,
                TargetId = -2,
                Loss = 100
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_AllyHealAndTriggeredUtilityAreNotReportedAsDirectAttacks()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 189 } }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 9393,
                TargetId = 31725002,
                CellId = 175
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                AdventurerTurn = 1,
                TargetId = 31725002,
                Loss = -1391
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 10309,
                TargetId = 31725002,
                CellId = 175
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_AfflictionTriggeredChildrenInheritParentPortalRoute()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 283, LifePoints = 1000 } }
                },
                Decisions = { "[AdventurerAI] Eliotrope TurnPlan phase=normal_plan selected actions=14584" }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 14584,
                TargetId = -2,
                CellId = 283,
                PortalIds = new short[] { 1, 2 }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 29098,
                TargetId = -2,
                CellId = 283
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 26193,
                TargetId = -2,
                CellId = 283
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                AdventurerTurn = 1,
                TargetId = -2,
                Loss = 100
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_EnemyUtilityWithoutDamageIsNotReportedAsDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 189 } }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 10309,
                TargetId = -2,
                CellId = 189
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_LethalDecisionOnlyExemptsTheMatchingTurn()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 189 } }
                }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 5370,
                TargetId = -2,
                CellId = 189
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                AdventurerTurn = 1,
                TargetId = -2,
                Loss = 100
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                Turn = 2,
                Decisions = { "direct_lethal=true spell#5370" }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_NonLethalFallbackIsExemptWhenPortalRouteIsUnavailable()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                Turn = 1,
                Start = new CombatRuntimeActorState
                {
                    Targets = { new CombatRuntimeTargetState { Id = -2, CellId = 189, LifePoints = 1000 } }
                },
                Decisions = { "Eliotrope direct_non_lethal_fallback recovery=direct_damage" }
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                SpellId = 5370,
                TargetId = -2,
                CellId = 189
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                AdventurerTurn = 1,
                TargetId = -2,
                Loss = 100
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL");
        }

        [Fact]
        public void Eliotrope_ForcedEnemySlideAfterNeutralIsNotReportedAsPlannerAction()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                AdventurerTurn = 1,
                // 14582 is the 2.73 Neutral; the oracle detects the neutral
                // action through EliotropePortalController.IsNeutralSpell, so
                // the old pre-2.73 id made this test pass without exercising
                // the rule it names.
                SpellId = 14582,
                CellId = 215,
                TargetId = 0
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                TargetId = -2,
                AdventurerTurn = 1,
                CellId = 175,
                EndCellId = 202,
                Display = "slide source=-2 target=-1 startCell=175 endCell=202"
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_NEUTRAL_NOT_LAST");
        }

        [Fact]
        public void Roublard_ProjectedBombGeometryProtectsDirectBlastAndWallCells()
        {
            var protectedCell = new MapPoint(343);

            Assert.True(RoublardBombAdvisor.WouldBombPlacementThreatenCells(
                new MapPoint(344),
                new MapPoint[0],
                new[] { protectedCell }));
            Assert.True(RoublardBombAdvisor.WouldBombPlacementThreatenCells(
                new MapPoint(329),
                new[] { new MapPoint(357) },
                new[] { protectedCell }));
            Assert.False(RoublardBombAdvisor.WouldBombPlacementThreatenCells(
                new MapPoint(300),
                new[] { new MapPoint(314) },
                new[] { protectedCell }));
        }

        [Fact]
        public void Roublard_DetonationGeometryUsesProjectedFinalCell()
        {
            Assert.True(RoublardBombAdvisor.WouldDetonationThreatenCell(
                new MapPoint(311),
                new MapPoint(324)));
            Assert.False(RoublardBombAdvisor.WouldDetonationThreatenCell(
                new MapPoint(311),
                new MapPoint(0)));
        }

        [Fact]
        public void Roublard_EnemyDamageAfterFirstCastIsNotReportedAsBombDamage()
        {
            var run = RoublardDamageRun(enemySourceId: -2);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_BOMB_SELF_OR_ALLY_BLAST_RISK");
        }

        [Fact]
        public void Roublard_AlliedAdventurerDamageAfterFirstCastIsNotReportedAsBombDamage()
        {
            var run = RoublardDamageRun(enemySourceId: -2);
            run.Turns[0].Start.Targets.Clear();
            run.Turns[0].Start.Targets.Add(new CombatRuntimeTargetState { Id = -4 });
            run.Turns[0].ActorId = -1;
            run.Turns.Add(new CombatRuntimeTurn
            {
                Analyzed = true,
                ActorId = -2,
                Start = new CombatRuntimeActorState()
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_BOMB_SELF_OR_ALLY_BLAST_RISK");
        }

        [Fact]
        public void Roublard_OwnSummonDamageAfterFirstCastIsReported()
        {
            var run = RoublardDamageRun(enemySourceId: -3);

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_BOMB_SELF_OR_ALLY_BLAST_RISK");
        }

        [Fact]
        public void WorkflowReportOutputSerializesTheLiveReportOnlyOnce()
        {
            var calls = 0;
            string persisted = null;
            var report = new CombatRuntimeReport();

            var json = CombatRuntimeReport.SerializeOnceForOutput(
                report,
                current =>
                {
                    calls++;
                    if (calls > 1)
                        throw new InvalidOperationException("report serialized twice");
                    return "{\"Verdict\":\"pass\"}";
                },
                value => persisted = value);

            Assert.Equal(1, calls);
            Assert.Equal(json, persisted);
        }

        [Fact]
        public void NonPrimaryActor_HistoryErrorAndUnavailableAttackAreReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            for (var timelineTurn = 1; timelineTurn <= 2; timelineTurn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = timelineTurn,
                    ActorId = -4,
                    ActorName = "ZobalEarth",
                    ActorRole = "opponent",
                    ActorBreed = "Zobal",
                    ActorElement = "Earth",
                    Decisions = new List<string>
                    {
                        "Zobal Earth: failed Masque du Psychopathe reason=history_error",
                        "Zobal Zobal attack unavailable target=-5"
                    }
                });
            }

            var violation = Assert.Single(
                CombatRuntimeRules.FindViolations(run),
                entry => entry.Code == "AI_HISTORY_ERROR_DEADLOCK");

            Assert.Equal(-4, violation.ActorId);
            Assert.Equal("ZobalEarth", violation.ActorName);
            Assert.Equal("Zobal", violation.ActorBreed);
            Assert.Equal(1, violation.TimelineTurn);
        }

        [Fact]
        public void RefusedFallbackFollowedByStoppedReplanIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -2,
                ActorBreed = "Xelor",
                ActorElement = "Fire",
                Decisions = new List<string>
                {
                    "TurnPlan phase=normal_plan fallback spell#100 estimatedDamage=65",
                    "TurnPlan fallback spell#100 refused; trying next live choice",
                    "TurnPlan replan stopped because runtime state did not progress"
                },
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 3, CellId = 260 },
                End = new CombatRuntimeActorState { Ap = 11, Mp = 3, CellId = 260 }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_AFTER_RUNTIME_REFUSAL"
                    && violation.ActorId == -2
                    && violation.ActorBreed == "Xelor");
        }

        [Fact]
        public void RefusedFallbackAfterStateChangingCastIsNotReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sadida,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 21,
                ActorId = -4,
                ActorBreed = "Sadida",
                ActorElement = "Fire",
                Decisions = new List<string>
                {
                    "TurnPlan fallback spell#200 refused; trying next live choice",
                    "TurnPlan replan stopped because runtime state did not progress"
                },
                Start = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 242 },
                End = new CombatRuntimeActorState { Ap = 9, Mp = 3, CellId = 283 }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -4,
                AdventurerActorId = -4,
                SpellId = 200,
                TargetId = -1
            });
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "buff",
                ActorId = -4,
                AdventurerActorId = -4,
                SpellId = 200,
                TargetId = -1,
                EffectTypeId = 950,
                EffectDuration = 4
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_AFTER_RUNTIME_REFUSAL");
        }

        [Fact]
        public void RoublardMovementRejectsTheWholeBombExplosionZone()
        {
            // These are the exact cells from the runtime regression where the
            // Roublard moved to 242 while its own bomb was on 215.
            Assert.True(AdventurerActions.IsWithinBombExplosionZone(242, 215));

            var bomb = new MapPoint((short)215);
            var firstSafeCell = Enumerable.Range(0, 560)
                .Select(id => new MapPoint((short)id))
                .First(point => point.ManhattanDistanceTo(bomb) > SummonedBomb.ExplosionZone);

            Assert.False(AdventurerActions.IsWithinBombExplosionZone(firstSafeCell.CellId, 215));
        }

        [Fact]
        public void RoublardPolicyRejectsAnIntermediateBombHazardOnTheMovementPath()
        {
            var path = new[]
            {
                new Cell(9) { Id = 259 },
                new Cell(9) { Id = 242 },
                new Cell(9) { Id = 203 }
            };

            Assert.True(RoublardAdventurerPolicy.MovementPathContainsBombHazard(
                path,
                cell => cell.Id == 242 ? 400 : 0));
            Assert.False(RoublardAdventurerPolicy.MovementPathContainsBombHazard(
                path,
                cell => cell.Id == 242 ? 399 : 0));
        }

        [Fact]
        public void ReplanAfterDeclaredRouteProgress_IsNotReportedAsNoProgress()
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 2; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -2,
                    ActorBreed = "Xelor",
                    Start = new CombatRuntimeActorState { CellId = 240 + turn, Ap = 11, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = 250 + turn, Ap = 11, Mp = 3 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -2,
                    EndCellId = 250 + turn,
                    Steps = 3
                });
                runtimeTurn.Decisions.Add("MovePolicy pre_attack_position cell=" + (250 + turn) + " reason=attack_preparation");
                runtimeTurn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_NO_PROGRESS");
        }

        [Fact]
        public void XelorSharedMovementOracleUsesStructuredPolicyAndMoveEvents()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-movement"
            };
            run.PolicyEvents.Add(new CombatRuntimePolicyEvent
            {
                ActorId = -1,
                PolicyName = "Xelor angle/telefrag policy",
                Operation = "end-turn",
                SharedMovementPolicy = true
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerActorId = -1,
                Steps = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_SHARED_MOVEMENT_POLICY_NOT_USED");
        }

        [Fact]
        public void XelorMovementTextAloneDoesNotSatisfyTheStructuredPolicyOracle()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-movement"
            };
            run.DecisionTrace.Add("MovePolicy pre_attack_position cell=250");
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                AdventurerActorId = -1,
                Steps = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_SHARED_MOVEMENT_POLICY_NOT_USED");
        }

        [Fact]
        public void XelorStructuredCompliceAttemptRequiresTheCompleteTelefragChain()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorLethalTelefragSetupDoesNotRequireAConsumerAfterTargetDeath()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.FinalEnemyActors.Add(new CombatRuntimeFinalActorState
            {
                ActorId = -2,
                Alive = false
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                TargetId = -2,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 599,
                AdventurerTurn = 2
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorTelefragPreparationOnTheRuntimeTurnBoundaryDoesNotRequireANextTurn()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                StopReason = "turn-cap",
                TurnCapReached = true
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                ActorBreed = "Xelor",
                Analyzed = true,
                Turn = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13258,
                AdventurerTurn = 3
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorCadranPreparationForTheNextTurnIsNotAnIncompleteAttempt()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 7
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 8
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13258,
                AdventurerTurn = 7
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        // The Complice clone is the persistent telefrag pivot: the advisor
        // reuses an owned Complice across turns (pivot ?? ownedComplice).
        // Summoning it without a same-turn generator is the same deliberate
        // next-turn preparation the Cadran exception already allows, and the
        // hazards run flagged it as an incomplete attempt for 80 turns.
        [Fact]
        public void XelorComplicePreparationForTheNextTurnIsNotAnIncompleteAttempt()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 7
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 8
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 7
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        // The anchor exception must stay narrow: a Complice followed by a
        // same-turn generator is a real same-turn attempt, so the oracle keeps
        // requiring the AP reward and the consumer after it.
        [Fact]
        public void XelorCompliceWithSameTurnGeneratorStillRequiresTheFullChain()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 7
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                Analyzed = true,
                Turn = 8
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 7
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                ConsumesTelefrag = false,
                AdventurerTurn = 7
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorSimpleTurnWithoutSetupDoesNotRequireATelefragChain()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 81
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Theory]
        [InlineData(-1, 1)]
        [InlineData(2, 2)]
        public void XelorCompleteCompliceFrappeConsumerChainPassesTheOracle(
            int proofRound,
            int actionTurn)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true,
                ScenarioXelorProofRound = proofRound
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = actionTurn
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = actionTurn
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = actionTurn
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = actionTurn
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10,
                AdventurerTurn = actionTurn
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED");
        }

        [Fact]
        public void XelorTelefragChainBeforeTheProjectedProofRoundIsRejected()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true,
                ScenarioXelorProofRound = 2
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_BEFORE_PROOF_ROUND");
        }

        [Fact]
        public void PandawaTeamCarryRequiresCarryThrowThenRealMultiTargetPandatak()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Pandawa,
                Scenario = "pandawa-team-carry"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 12810,
                CellId = 380,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = 0,
                SpellId = 12810,
                CellId = 409,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 12797,
                CellId = 409,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "message",
                ActorId = 0,
                AdventurerTurn = 0
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 24024,
                CellId = 409,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 24025,
                CellId = 409,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -4,
                Loss = 120,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "PANDAWA_TEAM_CARRY_NO_MULTI_TARGET_GAIN");

            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -3,
                Loss = 100,
                AdventurerTurn = 1
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code.StartsWith("PANDAWA_TEAM_CARRY"));
        }

        [Fact]
        public void PandawaTeamCarryRejectsAnIncompleteCarryOnlyAttempt()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Pandawa,
                Scenario = "pandawa-team-carry"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                TargetId = -4,
                SpellId = 12810,
                CellId = 380,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "PANDAWA_TEAM_CARRY_NOT_COMPLETED");
        }

        [Fact]
        public void XelorTelefragChainCannotContinueOnAnotherTurn()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = 2
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10,
                AdventurerTurn = 2
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorTelefragChainRequiresTheApRewardOnTheXelor()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain"
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -2,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorTelefragChainScenarioRejectsASimpleTurnWithoutTheProvenChain()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 81,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED");
        }

        [Fact]
        public void XelorTelefragChainFixtureAcceptsARecordedTelefragConsumer()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13292,
                ConsumesTelefrag = true,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -1,
                TargetId = -2,
                Loss = 10,
                AdventurerTurn = 1
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED");
        }

        [Fact]
        public void XelorTelefragChainFixtureAcceptsTheDominantAirBooster()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13254,
                ConsumesTelefrag = false,
                AdventurerTurn = 1
            });

            var violations = CombatRuntimeRules.FindViolations(run);

            Assert.DoesNotContain(
                violations,
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
            Assert.DoesNotContain(
                violations,
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED");
        }

        [Theory]
        [InlineData(13258)]
        [InlineData(13287)]
        public void XelorLateSetupAfterCompletedTelefragChainPreparesTheNextTurn(int lateSetupSpellId)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = 3
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = lateSetupSpellId,
                AdventurerTurn = 3
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorCompleteCompliceEngrenageConsumerChainPassesTheGenericOracle()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13299,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13261,
                ConsumesTelefrag = true,
                AdventurerTurn = 1
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT");
        }

        [Fact]
        public void XelorTelefragChainFixtureRejectsANonConsumer()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Scenario = "xelor-telefrag-chain",
                ScenarioXelorTelefragFixtureValid = true
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13287,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13252,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "points",
                ActionId = (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN,
                ActorId = -1,
                TargetId = -1,
                Delta = 2,
                AdventurerTurn = 1
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13257,
                ConsumesTelefrag = false,
                AdventurerTurn = 1
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED");
        }

        [Theory]
        [InlineData("progress_reengage")]
        [InlineData("safe_non_flee")]
        [InlineData("safe_range")]
        public void ReplanAfterVerifiedSafetyMovement_IsNotReportedAsNoProgress(string reason)
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 2; turn++)
            {
                var destination = 260 + turn;
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -2,
                    ActorBreed = "Steamer",
                    Start = new CombatRuntimeActorState { CellId = 250 + turn, Ap = 11, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = destination, Ap = 11, Mp = 3 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -2,
                    EndCellId = destination,
                    Steps = 3
                });
                runtimeTurn.Decisions.Add(
                    "EndTurn: moved cell=" + destination + " reason=" + reason + " safe=true");
                runtimeTurn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_NO_PROGRESS");
        }

        [Fact]
        public void VerifiedSafetyMovement_DoesNotReportActorNoProgress()
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var destination = 280 + turn;
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -2,
                    ActorBreed = "Ouginak",
                    Analyzed = true,
                    Start = new CombatRuntimeActorState { CellId = 270 + turn, Ap = 11, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = destination, Ap = 11, Mp = 3 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -2,
                    EndCellId = destination,
                    Steps = 3
                });
                runtimeTurn.Decisions.Add(
                    "EndTurn: moved cell=" + destination + " reason=progress_reengage safe=true");
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "COMBAT_RUNTIME_NO_PROGRESS");
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void SafetyMovementStillFailsWhenDirectDamageWasLegal(
            bool legalAtStart,
            bool legalAfterMovement)
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var destination = 270 + turn;
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -2,
                    ActorBreed = "Steamer",
                    HasDirectLegalDamageAtStart = legalAtStart,
                    HasDirectLegalDamageAfterMovement = legalAfterMovement,
                    Start = new CombatRuntimeActorState { CellId = 260 + turn, Ap = 11, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = destination, Ap = 11, Mp = 3 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -2,
                    EndCellId = destination,
                    Steps = 3
                });
                runtimeTurn.Decisions.Add(
                    "EndTurn: moved cell=" + destination + " reason=safe_non_flee safe=true");
                runtimeTurn.Decisions.Add("TurnPlan no actionable plan");
                runtimeTurn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
                run.Turns.Add(runtimeTurn);
            }

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_NO_PROGRESS");
            Assert.Contains(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
            if (legalAfterMovement)
            {
                Assert.Contains(
                    CombatRuntimeRules.FindViolations(run),
                    violation => violation.Code == "REPEATED_NO_ATTACK_PROGRESS");
            }
        }

        [Fact]
        public void Roublard_BombNetworkBlockedForThreeTurnsIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            for (var timelineTurn = 1; timelineTurn <= 3; timelineTurn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = timelineTurn,
                    ActorId = -5,
                    ActorName = "RoublardWater",
                    ActorRole = "opponent",
                    ActorBreed = "Roublard",
                    ActorElement = "Water",
                    Decisions = new List<string>
                    {
                        "Roublard TurnPlan no actionable plan: bomb limit reached x3[2796,2797,2808]",
                        "Roublard MovePolicy unused_ap_accepted reason=final_cell_safety ap=7"
                    },
                    Start = new CombatRuntimeActorState { Ap = 11, Mp = 3, CellId = 300 + timelineTurn },
                    End = new CombatRuntimeActorState { Ap = 11, Mp = 3, CellId = 300 + timelineTurn }
                });
            }

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ROUBLARD_BOMB_NETWORK_DEADLOCK"
                    && violation.ActorId == -5);
        }

        [Fact]
        public void HistoryErrorWithDamageIsNotReportedAsDeadlock()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -4,
                ActorBreed = "Zobal",
                Decisions = new List<string>
                {
                    "Zobal Earth: failed Masque reason=history_error",
                    "Zobal Zobal attack unavailable target=-5"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -4,
                TargetId = -5,
                Loss = 42
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_HISTORY_ERROR_DEADLOCK");
        }

        [Fact]
        public void HistoryErrorsAfterAUsefulSetupCastAreNotReportedAsDeadlock()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 5,
                ActorId = -4,
                ActorBreed = "Zobal",
                Decisions = new List<string>
                {
                    "Zobal Water: cast Masque de l'Intrépide reason=mask",
                    "Zobal Water: failed Masque du Pleutre reason=history_error",
                    "Zobal Water: failed Masque du Psychopathe reason=history_error",
                    "Zobal Zobal attack unavailable target=-5"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -4,
                SpellId = 13397
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_HISTORY_ERROR_DEADLOCK");
        }

        [Fact]
        public void LegalDirectAttackAtTurnStartWithoutActionIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 2,
                ActorId = -3,
                ActorName = "CraAir",
                ActorBreed = "Cra",
                ActorElement = "Air",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 423,
                DirectLegalDamageTargetId = -5,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Alive = true, Ap = 11, Mp = 6, CellId = 188 },
                Decisions = new List<string> { "Turn ended without a gameplay action" }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY"
                    && violation.ActorId == -3
                    && violation.ActorBreed == "Cra");
        }

        [Fact]
        public void EliotropePortalSetupDoesNotRequireANonLethalDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 2,
                ActorId = -1,
                ActorName = "EliotropeWater",
                ActorBreed = "Eliotrope",
                ActorElement = "Water",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 5383,
                DirectLegalDamageTargetId = -5,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 7, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 9, Mp = 0, CellId = 552 },
                Decisions = new List<string> { "portal setup before routed damage" }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void VerifiedRoublardWallPreparationDoesNotRequireANonLethalDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 19,
                ActorId = -1,
                ActorName = "RoublardFire",
                ActorBreed = "Roublard",
                ActorElement = "Fire",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 10018,
                DirectLegalDamageTargetId = -5,
                Start = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 256 },
                End = new CombatRuntimeActorState { Ap = 12, Mp = 2, CellId = 202 },
                Decisions = new List<string>
                {
                    "Intent proposed movement cell=202 cost=4 reason=prepare verified bomb wall control next turn",
                    "Roublard verified wall-control position reached cell=202; preserving AP for next turn"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                Steps = 4,
                EndCellId = 202
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void EmergencyHealHasPriorityOverLegalDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eniripsa,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 3,
                ActorId = -2,
                ActorName = "EniripsaWater",
                ActorBreed = "Eniripsa",
                ActorElement = "Water",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 121,
                DirectLegalDamageTargetId = -5,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 8, Mp = 6, CellId = 188 },
                Decisions = new List<string> { "emergency useful heal before damage" }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "heal",
                ActorId = -2,
                Delta = 450
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void EmergencySelfHealReportedAsNegativeLifeLostHasPriorityOverLegalDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eniripsa,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 11,
                ActorId = -4,
                ActorName = "EniripsaEarth",
                ActorBreed = "Eniripsa",
                ActorElement = "Earth",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 25865,
                DirectLegalDamageTargetId = -1,
                Start = new CombatRuntimeActorState { Alive = true, Ap = 11, Mp = 6, CellId = 355 },
                End = new CombatRuntimeActorState { Alive = true, Ap = 2, Mp = 6, CellId = 355 },
                Decisions = new List<string>
                {
                    "Earth: cast Vacarme on self reason=damage_heal off-element emergency fallback"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = -4,
                AdventurerActorId = -4,
                TargetId = -4,
                Loss = -150
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void LegalDirectAttackIsReportedWhenSetupOrMovementConsumesOnlyPartOfTheTurn()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -1,
                ActorName = "ZobalWater",
                ActorBreed = "Zobal",
                ActorElement = "Water",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 13396,
                DirectLegalDamageTargetId = -5,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 189 },
                End = new CombatRuntimeActorState { Alive = true, Ap = 4, Mp = 5, CellId = 204 },
                Decisions = new List<string> { "setup consumed the turn" }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13397
            });
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -1,
                Steps = 1,
                EndCellId = 204
            });
            run.Turns.Add(turn);

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY"
                    && violation.ActorId == -1
                    && violation.ActorBreed == "Zobal");
        }

        [Fact]
        public void LegalDirectAttackCastWithoutImmediateDamageIsNotReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sadida,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 6,
                ActorId = -4,
                ActorName = "SadidaFire",
                ActorBreed = "Sadida",
                ActorElement = "Fire",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 185,
                DirectLegalDamageTargetId = -1,
                Start = new CombatRuntimeActorState { Ap = 9, Mp = 3, CellId = 311 },
                End = new CombatRuntimeActorState { Ap = 6, Mp = 3, CellId = 311 }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -4,
                SpellId = 185
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void AlternateDominantDamageCastConsumesLegalDirectAttackOpportunity()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Feca,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 20,
                ActorId = -5,
                ActorName = "FecaEarth",
                ActorBreed = "Feca",
                ActorElement = "Earth",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 13008,
                DirectLegalDamageTargetId = -3,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 296 },
                End = new CombatRuntimeActorState { Alive = true, Ap = 1, Mp = 6, CellId = 296 },
                Decisions = new List<string>
                {
                    "Feca Earth: cast Retour du Bâton on enemy#-3 reason=dominant_damage"
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -5,
                SpellId = 12983
            });
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void LegalDirectAttackAfterMovementWithoutCastIsReported()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 7,
                ActorId = -3,
                ActorName = "CraAir",
                ActorBreed = "Cra",
                ActorElement = "Air",
                HasDirectLegalDamageAfterMovement = true,
                DirectLegalDamageSpellIdAfterMovement = 423,
                DirectLegalDamageTargetIdAfterMovement = -5,
                DirectLegalDamageMovementCostAfterMovement = 0,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Alive = true, Ap = 11, Mp = 2, CellId = 204 },
                Decisions = new List<string> { "moved to direct attack range" },
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction { Kind = "move", ActorId = -3, Steps = 4 }
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_AFTER_MOVEMENT"
                    && violation.ActorId == -3);
        }

        [Fact]
        public void FightEndedCleanupTurnDoesNotReportMissedDirectAttack()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 13,
                ActorId = -1,
                ActorName = "XelorFire",
                ActorBreed = "Xelor",
                ActorElement = "Fire",
                HasDirectLegalDamageAtStart = true,
                DirectLegalDamageSpellId = 81,
                DirectLegalDamageTargetId = -2,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 534 },
                End = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 534 },
                EndReason = "fight-ended"
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_OPPORTUNITY");
        }

        [Fact]
        public void PlannerTimeoutIsAProductionViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 3,
                ActorId = -1,
                ActorBreed = "Iop",
                Decisions = new List<string>
                {
                    "TurnPlan planner_timeout planner time budget exhausted (100ms) fallback=direct_damage"
                }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "PLANNER_TIMEOUT");
        }

        [Fact]
        public void PlannerTimeoutAfterUsefulCastIsNotGameplayViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Zobal,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 8,
                ActorId = -2,
                ActorBreed = "Zobal",
                Start = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 217 },
                End = new CombatRuntimeActorState { Ap = 5, Mp = 1, CellId = 217 },
                Decisions = new List<string>
                {
                    "TurnPlan planner_timeout planner time budget exhausted (750ms) fallback=none"
                },
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction
                    {
                        Kind = "spell",
                        ActorId = -2,
                        SpellId = 1234,
                        Outcome = "APPLIED"
                    }
                }
            };
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "PLANNER_TIMEOUT");
        }

        [Fact]
        public void EliotropeSlowTurnAfterUsefulMovementIsNotGameplayViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Eliotrope,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };
            run.AdventurerTurnDurationsMs.Add(40);
            run.AdventurerTurnDurationsMs.Add(321);
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -1,
                ActorBreed = "Eliotrope",
                Analyzed = true,
                Start = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 188 }
            });
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -1,
                ActorBreed = "Eliotrope",
                Analyzed = true,
                Start = new CombatRuntimeActorState { Ap = 12, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 12, Mp = 4, CellId = 204 },
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction { Kind = "move", ActorId = -1, Steps = 2 }
                }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "ELIOTROPE_TURN_OVER_300MS");
        }

        [Fact]
        public void ExecutingAStalePlanIsAProductionViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -2,
                ActorBreed = "Cra",
                Decisions = new List<string> { "TurnPlan stale_plan_executed spell#423" }
            });

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "STALE_PLAN_EXECUTED");
        }

        [Fact]
        public void CastWithoutObservedEffectIsAProductionViolation()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sadida,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 4,
                ActorId = -3,
                ActorBreed = "Sadida",
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 7, Mp = 6, CellId = 188 },
                Decisions = new List<string> { "Sadida: cast spell#423" }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -3,
                SpellId = 423,
                Outcome = "CAST_NO_EFFECT"
            });
            run.Turns.Add(turn);

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "CAST_NO_EFFECT");
        }

        [Fact]
        public void DirectSpellAfterMovementCountsAsUsingTheOpportunity()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Air
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 7,
                ActorId = -3,
                ActorBreed = "Cra",
                HasDirectLegalDamageAfterMovement = true,
                DirectLegalDamageSpellIdAfterMovement = 423,
                Start = new CombatRuntimeActorState { Ap = 11, Mp = 6, CellId = 188 },
                End = new CombatRuntimeActorState { Ap = 7, Mp = 2, CellId = 204 },
                Decisions = new List<string> { "moved to direct attack range" },
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction { Kind = "move", ActorId = -3, Steps = 4 },
                    new CombatRuntimeAction { Kind = "spell", ActorId = -3, SpellId = 423 }
                }
            };
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "MISSED_DIRECT_ATTACK_AFTER_MOVEMENT");
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);
                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }

        private static CombatRuntimeRun RoublardDamageRun(double enemySourceId)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire
            };
            var turn = new CombatRuntimeTurn
            {
                Analyzed = true,
                Start = new CombatRuntimeActorState()
            };
            turn.Start.Targets.Add(new CombatRuntimeTargetState { Id = -2 });
            run.Turns.Add(turn);
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 2797
            });
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "lifeLost",
                ActorId = enemySourceId,
                TargetId = -1,
                Loss = 14
            });
            return run;
        }

        [Fact]
        public void RepeatedNoActionState_IsReportedAfterThreeTurns()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Xelor,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Earth
            };

            for (var turn = 1; turn <= 3; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    Turn = turn,
                    ActorId = -1,
                    ActorRole = "analyzed",
                    Start = new CombatRuntimeActorState { CellId = 245, Ap = 7, Mp = 3, LifePoints = 584 },
                    End = new CombatRuntimeActorState { CellId = 245, Ap = 7, Mp = 3, LifePoints = 584 },
                    EndReason = "turn-ended"
                });
            }

            Assert.Contains(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_NO_ACTION_STATE"
                    && stall.StartTimelineTurn == 1
                    && stall.EndTimelineTurn == 3);
        }

        [Fact]
        public void RepeatedNoAttackTurnsWithApRemaining_AreReportedAfterTwoTurns()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Ecaflip,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };

            for (var turn = 1; turn <= 2; turn++)
            {
                run.Turns.Add(new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    Turn = turn,
                    ActorId = -1,
                    ActorName = "Shadrabaloth",
                    ActorBreed = "Ecaflip",
                    ActorElement = "Water",
                    Start = new CombatRuntimeActorState { CellId = 483 + turn, Ap = 7, Mp = 3, LifePoints = 200 },
                    End = new CombatRuntimeActorState { CellId = 483 + turn, Ap = 7, Mp = 3, LifePoints = 200 },
                    EndReason = "turn-ended",
                    Decisions = new List<string>
                    {
                        "Ecaflip Water: no actionable plan: generated=18 ranked=0 rejected=18",
                        "TurnPlan replan stopped because runtime state did not progress",
                        "MovePolicy unused_ap_accepted reason=final_cell_safety ap=7"
                    }
                });
            }

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "REPEATED_NO_ATTACK_PROGRESS"
                    && violation.ActorId == -1
                    && violation.ActorBreed == "Ecaflip");
        }

        [Fact]
        public void RepeatedSafeRetreatsWithApRemaining_AreNotReportedAsNoAttackProgress()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Ecaflip,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water
            };

            for (var turn = 1; turn <= 2; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -1,
                    ActorBreed = "Ecaflip",
                    Start = new CombatRuntimeActorState { CellId = 480 + turn, Ap = 7, Mp = 3 },
                    End = new CombatRuntimeActorState { CellId = 490 + turn, Ap = 7, Mp = 0 },
                    Decisions = new List<string>
                    {
                        "Ecaflip TurnPlan no actionable plan: no legal cast plan",
                        "MovePolicy safe_non_flee accepted controlled progress",
                        "Ecaflip EndTurn: moved cell=" + (490 + turn) + " reason=safe_non_flee safe=true",
                        "MovePolicy unused_ap_accepted reason=final_cell_safety ap=7"
                    }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -1,
                    EndCellId = 490 + turn,
                    Steps = 3
                });
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "REPEATED_NO_ATTACK_PROGRESS");
        }

        [Fact]
        public void RepeatedMovementOnlyWithFullAp_IsReportedAfterThreeTurns()
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    Turn = turn,
                    ActorId = -4,
                    ActorName = "XelorWater",
                    ActorBreed = "Xelor",
                    Start = new CombatRuntimeActorState { CellId = 200 + turn, Ap = 7, Mp = 3, LifePoints = 500 },
                    End = new CombatRuntimeActorState { CellId = 210 + turn, Ap = 7, Mp = 0, LifePoints = 500 },
                    EndReason = "turn-ended"
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -4,
                    Steps = 3,
                    EndCellId = 210 + turn
                });
                run.Turns.Add(runtimeTurn);
            }

            Assert.Contains(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP"
                    && stall.ActorId == -4);

            run.StallReports.AddRange(CombatRuntimeRules.FindStalls(run));
            CombatRuntimeRules.PromoteStallsToViolations(run);

            Assert.Contains(
                run.Violations,
                violation => violation.Code == "STALL_REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
        }

        [Fact]
        public void RepeatedMovementOnlyWithVerifiedRouteProgress_IsNotAStall()
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -4,
                    Start = new CombatRuntimeActorState { CellId = 200 + turn, Ap = 7, Mp = 3 },
                    End = new CombatRuntimeActorState { CellId = 210 + turn, Ap = 7, Mp = 0 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction { Kind = "move", Steps = 3 });
                runtimeTurn.Decisions.Add("MovePolicy route progress cell=" + (210 + turn));
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
        }

        [Theory]
        [InlineData("Eliotrope portal reposition_fast replaced=327 entry=203")]
        [InlineData("Eliotrope portal rebuild_move_fast cell=231")]
        [InlineData("MovePolicy Eliotrope portal lane policy mechanic route cell=229")]
        [InlineData("Eliotrope Intent proposed movement cell=317 cost=5 reason=escape toward portal")]
        public void EliotropePortalRoutePreparation_IsNotAStall(string decision)
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -4,
                    Start = new CombatRuntimeActorState { CellId = 200 + turn, Ap = 12, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = 210 + turn, Ap = 12, Mp = 0 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction { Kind = "move", Steps = 3 });
                runtimeTurn.Decisions.Add(decision);
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
        }

        [Theory]
        [InlineData("progress_reengage")]
        [InlineData("safe_non_flee")]
        [InlineData("safe_range")]
        [InlineData("reduce_incoming_damage")]
        public void RepeatedMovementOnlyWithVerifiedSafetyProgress_IsNotAStall(string reason)
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var destination = 220 + turn;
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -4,
                    Start = new CombatRuntimeActorState { CellId = 210 + turn, Ap = 7, Mp = 3 },
                    End = new CombatRuntimeActorState { CellId = destination, Ap = 7, Mp = 0 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -4,
                    EndCellId = destination,
                    Steps = 3
                });
                runtimeTurn.Decisions.Add(
                    "EndTurn: moved cell=" + destination + " reason=" + reason + " safe=true");
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
        }

        [Fact]
        public void RepeatedMovementTowardAVerifiedAttackPreparation_IsNotAStall()
        {
            var run = new CombatRuntimeRun();
            for (var turn = 1; turn <= 3; turn++)
            {
                var runtimeTurn = new CombatRuntimeTurn
                {
                    TimelineTurn = turn,
                    ActorId = -4,
                    Start = new CombatRuntimeActorState { CellId = 200 + turn, Ap = 6, Mp = 2 },
                    End = new CombatRuntimeActorState { CellId = 210 + turn, Ap = 6, Mp = 0 }
                };
                runtimeTurn.Actions.Add(new CombatRuntimeAction { Kind = "move", Steps = 2 });
                runtimeTurn.Decisions.Add(
                    "MovePolicy pre_attack_position cell=" + (210 + turn) +
                    " reason=attack_preparation");
                run.Turns.Add(runtimeTurn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP");
        }

        [Fact]
        public void FirstTurnBlockedByPlacementThenActive_IsNotAStall()
        {
            var run = new CombatRuntimeRun();
            var blocked = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -1,
                AiExecuted = true
            };
            blocked.Decisions.Add("MovePolicy no_non_flee_safe_cell");
            blocked.Decisions.Add("MovePolicy safe fallback skipped");
            run.Turns.Add(blocked);

            var active = new CombatRuntimeTurn
            {
                TimelineTurn = 7,
                ActorId = -1,
                AiExecuted = true
            };
            active.Actions.Add(new CombatRuntimeAction { Kind = "spell", ActorId = -1, SpellId = 2794 });
            run.Turns.Add(active);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN" && stall.StartTimelineTurn == 1);
        }

        [Fact]
        public void RepeatedPlacementBlockWithoutLaterAction_RemainsAStall()
        {
            var run = new CombatRuntimeRun();
            var blocked = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -1,
                AiExecuted = true
            };
            blocked.Decisions.Add("MovePolicy no_non_flee_safe_cell");
            blocked.Decisions.Add("MovePolicy safe fallback skipped");
            run.Turns.Add(blocked);

            Assert.Contains(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN" && stall.StartTimelineTurn == 1);
        }

        [Fact]
        public void CraContactWithVerifiedUnavailableEscapeIsNotAFalsePositive()
        {
            var endCell = new MapPoint(259);
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Scenario = "duel"
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 15,
                Turn = 2,
                ActorId = -2,
                ActorBreed = "Cra",
                Analyzed = true,
                AiExecuted = true,
                Start = new CombatRuntimeActorState
                {
                    CellId = 217,
                    Mp = 3,
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = -6,
                            CellId = endCell.GetAdjacentCells().First().CellId,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = endCell.CellId,
                    Mp = 1,
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = -6,
                            CellId = endCell.GetAdjacentCells().First().CellId,
                            Alive = true
                        }
                    }
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -2,
                Steps = 1,
                EndCellId = endCell.CellId
            });
            turn.Decisions.Add("MovePolicy force_leave_enemy_contact distance=2 mp=1");
            turn.Decisions.Add("MovePolicy no_escape_from_enemy_contact");
            turn.Decisions.Add("MovePolicy no_non_flee_safe_cell");
            turn.Decisions.Add("Cra required contact escape unavailable at planner close");
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "CRA_ENDED_IN_CLOSE_CONTACT");
        }

        [Fact]
        public void CraEmergencyRepositionWithUnavailableEscapeIsNotAFalsePositive()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Scenario = "duel"
            };
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 7,
                Turn = 2,
                ActorId = -2,
                ActorBreed = "Cra",
                Analyzed = true,
                AiExecuted = true,
                Start = new CombatRuntimeActorState
                {
                    CellId = 272,
                    Mp = 6,
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = -6,
                            CellId = 215,
                            Alive = true
                        }
                    }
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 242,
                    Mp = 2,
                    Targets =
                    {
                        new CombatRuntimeTargetState
                        {
                            Id = -6,
                            CellId = 215,
                            Alive = true
                        }
                    }
                }
            };
            turn.Actions.Add(new CombatRuntimeAction
            {
                Kind = "move",
                ActorId = -2,
                Steps = 1,
                EndCellId = 242
            });
            turn.Decisions.Add("Move flee_after_attack skipped: path risks tackle with AP remaining");
            turn.Decisions.Add("MovePolicy no_non_flee_safe_cell");
            turn.Decisions.Add("Move emergency_reposition");
            turn.Decisions.Add("Cra required contact escape unavailable at planner close");
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "CRA_ENDED_IN_CLOSE_CONTACT");
        }

        [Fact]
        public void ExplicitlyBlockedNoAttackTurn_IsNotAStall()
        {
            var run = new CombatRuntimeRun();
            var blocked = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -4,
                AiExecuted = true
            };
            blocked.Decisions.Add("Pandawa no attack available; movement policy found no useful cell");
            blocked.Decisions.Add("MovePolicy hold_position no_safe_move reason=blocker");
            run.Turns.Add(blocked);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN" && stall.StartTimelineTurn == 1);
        }

        [Fact]
        public void PlannerProvedNoLegalAction_IsNotAnIdleStall()
        {
            var run = new CombatRuntimeRun();
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -2,
                ActorBreed = "Xelor",
                AiExecuted = true,
                Start = new CombatRuntimeActorState { CellId = 188, Ap = 13, Mp = 0 },
                End = new CombatRuntimeActorState { CellId = 188, Ap = 13, Mp = 0 }
            };
            turn.Decisions.Add("TurnPlan no actionable plan: generated=28 ranked=0 rejected=28");
            turn.Decisions.Add("TurnPlan fallback spell#100 skipped: special rule rejected");
            turn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN");
        }

        [Fact]
        public void DeadActorSlotWithoutActions_IsNotAnIdleStall()
        {
            var run = new CombatRuntimeRun();
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 16,
                ActorId = -3,
                ActorBreed = "Ecaflip",
                ActorName = "Norionven",
                AiExecuted = true,
                Start = new CombatRuntimeActorState
                {
                    CellId = 233,
                    Ap = 12,
                    Mp = 4,
                    LifePoints = 0,
                    MaxLifePoints = 14589,
                    Alive = false
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 233,
                    Ap = 12,
                    Mp = 4,
                    LifePoints = 0,
                    MaxLifePoints = 14589,
                    Alive = false
                },
                EndReason = "ai-completed"
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN");
        }

        [Fact]
        public void ZeroApActorSlotWithoutActions_IsNotAnIdleStall()
        {
            var run = new CombatRuntimeRun();
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 7,
                ActorId = -5,
                ActorName = "Istyr",
                ActorRole = "opponent",
                ActorBreed = "Forgelance",
                AiExecuted = true,
                Start = new CombatRuntimeActorState
                {
                    CellId = 215,
                    Ap = 0,
                    Mp = 6,
                    LifePoints = 9000,
                    MaxLifePoints = 12000,
                    Alive = true
                },
                End = new CombatRuntimeActorState
                {
                    CellId = 215,
                    Ap = 0,
                    Mp = 6,
                    LifePoints = 9000,
                    MaxLifePoints = 12000,
                    Alive = true
                },
                EndReason = "ai-completed"
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN");
        }

        [Fact]
        public void PlannerBlockedByFriendlyGeometry_IsNotReportedAsReplanDeadlock()
        {
            var run = new CombatRuntimeRun();
            for (var timelineTurn = 1; timelineTurn <= 2; timelineTurn++)
            {
                var turn = new CombatRuntimeTurn
                {
                    TimelineTurn = timelineTurn,
                    ActorId = -1,
                    ActorBreed = "Sacrieur",
                    AiExecuted = true,
                    HasDirectLegalDamageAtStart = false,
                    Start = new CombatRuntimeActorState { CellId = 269, Ap = 11, Mp = 6 },
                    End = new CombatRuntimeActorState { CellId = 216, Ap = 11, Mp = 0 }
                };
                turn.Decisions.Add("TurnPlan no actionable plan: no legal cast plan");
                turn.Decisions.Add("MovePolicy blocker accepted controlled progress despite tackle risk cell=216");
                turn.Decisions.Add("MovePolicy unused_ap_accepted reason=final_cell_safety ap=11");
                turn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
                turn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = -1,
                    EndCellId = 216,
                    Steps = 6
                });
                run.Turns.Add(turn);
            }

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "AI_REPLAN_NO_PROGRESS");
        }

        [Fact]
        public void TackleSafetyWithNoLegalPlan_IsNotAnIdleStall()
        {
            var run = new CombatRuntimeRun();
            var turn = new CombatRuntimeTurn
            {
                TimelineTurn = 1,
                ActorId = -6,
                ActorBreed = "Eniripsa",
                AiExecuted = true,
                Start = new CombatRuntimeActorState { CellId = 270, Ap = 13, Mp = 6 },
                End = new CombatRuntimeActorState { CellId = 270, Ap = 13, Mp = 6 }
            };
            turn.Decisions.Add("TurnPlan no actionable plan: generated=33 ranked=0 rejected=33");
            turn.Decisions.Add("Move blocker skipped: tackle risk with AP remaining");
            turn.Decisions.Add("TurnPlan replan stopped because runtime state did not progress");
            run.Turns.Add(turn);

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "NO_ACTION_TURN");
        }

        [Fact]
        public void TurnStartedAfterRuntimeCap_IsNotReportedAsAiStall()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Sadida,
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Water,
                RequestedTurns = 10,
                TurnCapReached = true
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 11,
                Turn = 6,
                ActorId = -1,
                ActorRole = "analyzed",
                AiExecuted = false,
                EndReason = "turn-ended",
                Start = new CombatRuntimeActorState { CellId = 423, Ap = 11, Mp = 7, LifePoints = 3745 },
                End = new CombatRuntimeActorState { CellId = 423, Ap = 11, Mp = 7, LifePoints = 3745 }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "AI_NOT_EXECUTED");
        }

        [Fact]
        public void FightEndFlushTurn_IsNotReportedAsAiStall()
        {
            var run = new CombatRuntimeRun
            {
                FightEnded = true,
                RequestedTurns = 20
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                TimelineTurn = 19,
                ActorId = -2,
                ActorName = "Pandawa",
                AiExecuted = false,
                EndReason = "turn-ended",
                Start = new CombatRuntimeActorState { CellId = 284, Ap = 11, Mp = 6 },
                End = new CombatRuntimeActorState { CellId = 284, Ap = 11, Mp = 6 }
            });

            Assert.DoesNotContain(
                CombatRuntimeRules.FindStalls(run),
                stall => stall.Code == "AI_NOT_EXECUTED");
        }

        [Theory]
        [InlineData(2795, -2, -3, true)]
        [InlineData(2801, -2, -3, true)]
        [InlineData(2801, -2, -2, true)]
        [InlineData(2801, -1, -2, true)]
        [InlineData(13434, -2, -3, true)]
        [InlineData(13437, -2, -3, true)]
        [InlineData(13437, -2, -2, true)]
        [InlineData(13437, -1, -2, true)]
        public void RoublardPlacementOracle_AreaPlacementAcceptsAnotherActorMovedByItsArea(
            int spellId,
            long castTargetId,
            long movedActorId,
            bool expected)
        {
            Assert.Equal(
                expected,
                CombatRuntimeRules.IsPlacementMoveActorCompatible(
                    spellId,
                    castTargetId,
                    movedActorId));
        }

        [Fact]
        public void BlockedLosOracle_AcceptsAnEstablishedRoublardBombNetwork()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Roublard,
                MarkCellMessages = 2
            };
            run.FinalOwnedBombCells.AddRange(new[] { 355, 312, 301 });
            run.Actions.Add(new CombatRuntimeAction { Kind = "spell", ActorId = -1, SpellId = 2797 });
            run.Actions.Add(new CombatRuntimeAction { Kind = "spell", ActorId = -1, SpellId = 2797 });

            Assert.True(CombatRuntimeRules.HasRoublardBombNetworkSetup(run));
        }

        [Theory]
        [InlineData(14, 6, 3, 3, true)]
        [InlineData(14, 14, 3, 3, false)]
        [InlineData(14, 16, 3, 3, false)]
        [InlineData(14, 6, 1, 3, false)]
        [InlineData(14, 6, 3, 1, false)]
        public void BlockedLosOracle_OnlyAcceptsRepeatedRouteProgressWithNetGain(
            int initialDistance,
            int finalDistance,
            int progressTurns,
            int movementTurns,
            bool expected)
        {
            Assert.Equal(
                expected,
                CombatRuntimeRules.IsSustainedRouteProgress(
                    initialDistance,
                    finalDistance,
                    progressTurns,
                    movementTurns));
        }

        [Theory]
        [InlineData("edge-gravity", true, false, false, false)]
        [InlineData("edge-self-invisible", false, true, false, false)]
        [InlineData("edge-carried", false, false, true, false)]
        [InlineData("edge-heavy-debuff", false, false, false, true)]
        public void ExtremeScenarioNamesRouteToExactlyOneSetup(
            string scenario,
            bool gravity,
            bool invisible,
            bool carried,
            bool debuffed)
        {
            Assert.Equal(gravity, CombatRuntimeEdgeScenario.IsGravity(scenario));
            Assert.Equal(invisible, CombatRuntimeEdgeScenario.IsSelfInvisible(scenario));
            Assert.Equal(carried, CombatRuntimeEdgeScenario.IsCarried(scenario));
            Assert.Equal(debuffed, CombatRuntimeEdgeScenario.IsHeavyDebuff(scenario));
        }

        [Fact]
        public void ExtremeScenarioOracleRejectsAMissingGravitySetup()
        {
            var run = new CombatRuntimeRun
            {
                Scenario = "edge-gravity",
                ScenarioGravityApplied = false
            };

            Assert.Contains(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "EDGE_GRAVITY_SETUP_FAILED");
        }

        [Fact]
        public void ExtremeScenarioOracleAcceptsTheExactHeavyDebuff()
        {
            var run = new CombatRuntimeRun
            {
                Scenario = "edge-heavy-debuff",
                ScenarioDebuffedAp = 6,
                ScenarioDebuffedMp = 2,
                ScenarioDebuffedRange = -6
            };

            Assert.DoesNotContain(
                CombatRuntimeRules.FindViolations(run),
                violation => violation.Code == "EDGE_HEAVY_DEBUFF_SETUP_FAILED");
        }

        [Fact]
        public void CombatResult_AllEnemiesDeadAndOneAlliedAdventurerAlive_IsWin()
        {
            var allies = new[]
            {
                new CombatRuntimeFinalActorState { ActorId = -1, Alive = true }
            };
            var enemies = new[]
            {
                new CombatRuntimeFinalActorState { ActorId = -2, Alive = false }
            };

            var result = CombatRuntimeResultClassifier.Classify(
                fightCreated: true,
                fightStarted: true,
                technicalError: false,
                stopReason: "fight-ended",
                allies: allies,
                enemies: enemies);

            Assert.Equal("win", result.Result);
            Assert.Equal("allied", result.WinningTeam);
        }

        [Fact]
        public void CombatResult_OnlyAnAlliedSummonSurvives_IsLoss()
        {
            var allies = new[]
            {
                new CombatRuntimeFinalActorState { ActorId = -1, Alive = false },
                new CombatRuntimeFinalActorState { ActorId = -3, Alive = true, Summoned = true }
            };
            var enemies = new[]
            {
                new CombatRuntimeFinalActorState { ActorId = -2, Alive = true }
            };

            var result = CombatRuntimeResultClassifier.Classify(
                true,
                true,
                false,
                "fight-ended",
                allies,
                enemies);

            Assert.Equal("loss", result.Result);
            Assert.Equal("enemy", result.WinningTeam);
        }

        [Fact]
        public void CombatResult_TurnCapWithBothTeamsAlive_IsDraw()
        {
            var result = CombatRuntimeResultClassifier.Classify(
                true,
                true,
                false,
                "turn-cap",
                new[] { new CombatRuntimeFinalActorState { ActorId = -1, Alive = true } },
                new[] { new CombatRuntimeFinalActorState { ActorId = -2, Alive = true } });

            Assert.Equal("draw", result.Result);
            Assert.Null(result.WinningTeam);
        }

        [Theory]
        [InlineData(false, true, false, "fight-ended")]
        [InlineData(true, false, false, "not-started")]
        [InlineData(true, true, true, "technical-error")]
        [InlineData(true, true, false, "runtime-timeout")]
        public void CombatResult_IncompleteOrTechnicalRun_IsInvalid(
            bool fightCreated,
            bool fightStarted,
            bool technicalError,
            string stopReason)
        {
            var result = CombatRuntimeResultClassifier.Classify(
                fightCreated,
                fightStarted,
                technicalError,
                stopReason,
                new[] { new CombatRuntimeFinalActorState { ActorId = -1, Alive = true } },
                new[] { new CombatRuntimeFinalActorState { ActorId = -2, Alive = true } });

            Assert.Equal("invalid", result.Result);
            Assert.Null(result.WinningTeam);
        }

        private static CombatRuntimeRun BuildEffect3792Run(bool includeGhostCast)
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Iop,
                Element = ElementType.Earth,
                Scenario = "effect3792-no-ghost",
                ScenarioEffect3792ActorId = -1,
                ScenarioEffect3792RootSpellId = 13107,
                ScenarioEffect3792MetadataValueSpellId = 21052,
                ScenarioEffect3792TargetCellId = 184,
                ScenarioEffect3792RootCastAttempted = true,
                ScenarioEffect3792RootCastSucceeded = true,
                ScenarioEffect3792ApBefore = 12,
                ScenarioEffect3792ApAfter = 8
            };
            run.Actions.Add(new CombatRuntimeAction
            {
                Kind = "spell",
                ActorId = -1,
                SpellId = 13107,
                AdventurerTurn = 1
            });
            if (includeGhostCast)
            {
                run.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "spell",
                    ActorId = -1,
                    SpellId = 21052,
                    AdventurerTurn = 1
                });
            }

            return run;
        }

        private static CombatRuntimeXelorTelefragFixtureSnapshot XelorFixtureSnapshot(
            int sourceX,
            double sequenceValue,
            double simpleValue)
        {
            return new CombatRuntimeXelorTelefragFixtureSnapshot(
                xelorCellId: new MapPoint(sourceX + 1, 4).CellId,
                anchorCellId: new MapPoint(sourceX, 4).CellId,
                targetCellId: new MapPoint(sourceX + 2, 4).CellId,
                anchorFree: true,
                compliceLegal: true,
                teleportationLegal: true,
                consumerLegal: true,
                hasSeededComplice: false,
                hasSeededTelefrag: false,
                compliceSpellId: 13287,
                teleportationSpellId: 13252,
                consumerSpellId: 13261,
                availableAp: 6,
                compliceApCost: 2,
                teleportationApCost: 3,
                telefragRewardAp: 2,
                consumerApCost: 3,
                sequenceValue: sequenceValue,
                bestSimpleTurnValue: simpleValue,
                targetWaterResistance: 50,
                targetFireResistance: -50);
        }

        [Fact]
        public void LifeLost_SelfHealIsUsefulObservedOutcome()
        {
            Assert.True(CombatRuntimeRules.IsUsefulObservedOutcome(
                new CombatRuntimeAction
                {
                    Kind = "lifeLost",
                    ActorId = -5,
                    TargetId = -5,
                    Loss = -1287,
                    SpellId = 10092
                },
                actorId: -5,
                spellId: 10092));
        }

        [Fact]
        public void LifeLost_SelfDamageIsNotUsefulObservedOutcome()
        {
            Assert.False(CombatRuntimeRules.IsUsefulObservedOutcome(
                new CombatRuntimeAction
                {
                    Kind = "lifeLost",
                    ActorId = -1,
                    TargetId = -1,
                    Loss = 231,
                    SpellId = 79
                },
                actorId: -1,
                spellId: 79));
        }

        [Fact]
        public void LifeLost_DamageToOtherIsUsefulObservedOutcome()
        {
            Assert.True(CombatRuntimeRules.IsUsefulObservedOutcome(
                new CombatRuntimeAction
                {
                    Kind = "lifeLost",
                    ActorId = -3,
                    TargetId = -6,
                    Loss = 655,
                    SpellId = 5697
                },
                actorId: -3,
                spellId: 5697));
        }

        [Fact]
        public void AnnotateActionOutcomes_AttributesSharedPayoffAcrossSameSpellBurst()
        {
            var turn = new CombatRuntimeTurn
            {
                ActorId = -5,
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction
                    {
                        Kind = "spell",
                        ActorId = -5,
                        SpellId = 5835,
                        SpellLevel = 1,
                        ActionId = 10
                    },
                    new CombatRuntimeAction
                    {
                        Kind = "spell",
                        ActorId = -5,
                        SpellId = 5835,
                        SpellLevel = 1,
                        ActionId = 11
                    },
                    new CombatRuntimeAction
                    {
                        Kind = "lifeLost",
                        ActorId = -5,
                        TargetId = -2,
                        Loss = 376
                    },
                    new CombatRuntimeAction
                    {
                        Kind = "lifeLost",
                        ActorId = -5,
                        TargetId = -2,
                        Loss = 410
                    }
                }
            };

            CombatRuntimeRules.AnnotateActionOutcomes(turn, actor: null);

            Assert.Equal("useful", turn.Actions[0].Outcome);
            Assert.Equal("useful", turn.Actions[1].Outcome);
            Assert.True(turn.Actions[0].HasObservedUsefulEffect);
            Assert.True(turn.Actions[1].HasObservedUsefulEffect);
            Assert.Equal("runtime_effect_observed", turn.Actions[0].OutcomeReason);
            Assert.Equal("runtime_effect_observed", turn.Actions[1].OutcomeReason);
        }

        [Fact]
        public void AnnotateActionOutcomes_CountsSelfHealLifeLostAsUseful()
        {
            var turn = new CombatRuntimeTurn
            {
                ActorId = -5,
                Actions = new List<CombatRuntimeAction>
                {
                    new CombatRuntimeAction
                    {
                        Kind = "spell",
                        ActorId = -5,
                        SpellId = 10092,
                        SpellLevel = 1,
                        ActionId = 300
                    },
                    new CombatRuntimeAction
                    {
                        Kind = "lifeLost",
                        ActorId = -5,
                        TargetId = -5,
                        Loss = -1287,
                        ActionId = 100
                    }
                }
            };

            CombatRuntimeRules.AnnotateActionOutcomes(turn, actor: null);

            Assert.Equal("useful", turn.Actions[0].Outcome);
            Assert.Equal("runtime_effect_observed", turn.Actions[0].OutcomeReason);
            Assert.True(turn.Actions[0].HasObservedUsefulEffect);
        }

        [Fact]
        public void IsOutcomeContinuationSpell_AllowsSameSpellAndDeclaredSubSpell()
        {
            var semantic = new Stump.Server.WorldServer.Game.Spells.Semantics.SpellSemantic();
            semantic.SubSpells.Add(new Stump.Server.WorldServer.Game.Spells.Semantics.SubSpellSemantic
            {
                SubSpellId = 10732,
                SubSpellLevel = 1
            });

            Assert.True(CombatRuntimeRules.IsOutcomeContinuationSpell(
                new CombatRuntimeAction { SpellId = 5695 },
                new CombatRuntimeAction { SpellId = 5695 },
                semantic));
            Assert.True(CombatRuntimeRules.IsOutcomeContinuationSpell(
                new CombatRuntimeAction { SpellId = 5695 },
                new CombatRuntimeAction { SpellId = 10732 },
                semantic));
            Assert.False(CombatRuntimeRules.IsOutcomeContinuationSpell(
                new CombatRuntimeAction { SpellId = 5695 },
                new CombatRuntimeAction { SpellId = 183 },
                semantic));
        }

        [Fact]
        public void IsOutcomeContinuationSpell_AllowsTriggerBuffSpecialSpell()
        {
            var semantic = new Stump.Server.WorldServer.Game.Spells.Semantics.SpellSemantic();
            semantic.Specials.Add(new Stump.Server.WorldServer.Game.Spells.Semantics.SpecialEffectSemantic
            {
                Type = Stump.Server.WorldServer.Game.Spells.Semantics.SpecialType.TriggerBuff,
                TriggerSpellId = 9943,
                TriggerSpellLevel = 2
            });

            Assert.True(CombatRuntimeRules.IsOutcomeContinuationSpell(
                new CombatRuntimeAction { SpellId = 10013 },
                new CombatRuntimeAction { SpellId = 9943 },
                semantic));
            Assert.False(CombatRuntimeRules.IsOutcomeContinuationSpell(
                new CombatRuntimeAction { SpellId = 10013 },
                new CombatRuntimeAction { SpellId = 9993 },
                semantic));
        }
    }
}
