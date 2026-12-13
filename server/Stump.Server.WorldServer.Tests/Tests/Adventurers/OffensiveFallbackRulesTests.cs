using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class OffensiveFallbackRulesTests
    {
        [Fact]
        public void WholeTurnPlanner_UsesLegalDamageFallbackBeforeLeavingUnusedActionPoints()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "BreedRotationBook.cs");

            Assert.Contains("TrySpendRemainingAp(ctx, actions)", rotation);
            Assert.Contains("TrySpendRemainingApAfterDeadline(ctx, actions)", rotation);
            Assert.Contains("attempts++ < 6", rotation);
            Assert.Contains("hold_position reason=legal_attack_remains", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs"));
            Assert.Contains("TryCastBestLegalDamage", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs"));
            Assert.Contains("PlayableBreedEnum.Eliotrope", rotation);
            Assert.Contains("PlayableBreedEnum.Roublard", rotation);
            Assert.Contains("TrySpendRemainingLegalDamage", rotation);
            Assert.DoesNotContain("allowOffDominantFallback: true", rotation);
            Assert.Contains("avoid_empty_turn direct fallback", rotation);
            Assert.Contains("direct fallback used remaining action points", rotation);
            Assert.DoesNotContain("lethal_off_element", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs"));
        }

        [Fact]
        public void BestDamageFallback_RebuildsChoicesAfterEveryRuntimeRefusal()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("var refusedChoices = new HashSet<string>();", actions);
            Assert.Contains("FallbackChoiceKey(choice)", actions);
            Assert.Contains("rebuilding fallback choices after spell#", actions);
            Assert.Contains("BuildFallbackDamageCandidate", actions);
        }

        [Fact]
        public void BestDamageFallback_DoesNotOfferSpellsRejectedBySpecialRules()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var fallback = actions.Substring(
                actions.IndexOf("private IEnumerable<FallbackDamageChoice> FindFallbackDamageChoices", StringComparison.Ordinal));

            Assert.Contains("IsFallbackChoiceAllowed(choice, allowOffDominantElement)", fallback);
            Assert.Contains("SpecialSpellRuleRegistry.Instance.Allows(Context, candidate)", fallback);
            Assert.Contains("skipped: special rule rejected", fallback);
        }

        [Fact]
        public void DamageFallback_RecognizesSelfCenteredDamageZones()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var fallback = actions.Substring(actions.IndexOf("private IEnumerable<FallbackDamageChoice> FindFallbackDamageChoices", StringComparison.Ordinal));

            Assert.Contains("if (IsSelfCenteredDamageSpell(semantic))", fallback);
            Assert.Contains("FindSelfCenteredDamagePlans(spell)", fallback);
            Assert.Contains("CanCastFromCell(spell, moveCell, moveCell)", fallback);
            Assert.Contains("WouldDamageHitTarget(spell.Id, enemy, Fighter.Cell)", fallback);
        }

        [Fact]
        public void Muspel_RemainsDirectDamageDespiteLanceRecallSubspellCapabilities()
        {
            var semantic = new SpellSemantic
            {
                SpellId = 23750,
                TargetTypes = SpellTargetType.ENEMY_ALL,
                Capabilities = SpellCapability.DealsDamage
                    | SpellCapability.SummonsCreature
                    | SpellCapability.PlacesGlyph
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 31,
                Max = 35
            });

            Assert.True(AdventurerActions.IsDirectOffensiveSpell(23750, semantic));
        }

        [Fact]
        public void XelorStrike_RemainsDirectDamageDespiteTelefragSubspellCapabilities()
        {
            var semantic = new SpellSemantic
            {
                SpellId = 13252,
                TargetTypes = SpellTargetType.ENEMY_ALL,
                Capabilities = SpellCapability.DealsDamage
                    | SpellCapability.PlacesGlyph
                    | SpellCapability.AppliesTelefrag
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Earth,
                Min = 14,
                Max = 16
            });

            Assert.True(AdventurerActions.IsDirectOffensiveSpell(13252, semantic));
        }

        [Fact]
        public void MuspelAdvisor_EvaluatesItsSelfCenteredDamageAgainstAnEnemyInTheZone()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var execution = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "AdventurerMechanicExecution.cs");
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "ForgelanceMechanicAdvisor.cs");

            Assert.Contains("bool isDamage = false", execution);
            Assert.Contains("ToCandidate(actions, plan, ctx?.Fighter, reason, isDamage)", execution);
            Assert.Contains("isDamage: true", advisor);
            Assert.Contains("candidate.IsDamage", actions);
            Assert.Contains("contractTarget == Fighter", actions);
            Assert.Contains("contractTarget = GetDamageZoneEnemies(", actions);
        }

        [Fact]
        public void ForgelanceLancePayoff_UsesTheActualSpellDamageZone()
        {
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "ForgelanceMechanicAdvisor.cs");

            Assert.Contains("actions.GetDamageZoneEnemies(spellId, lance.Cell)", advisor);
            Assert.DoesNotContain("lance.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 3", advisor);
        }

        [Fact]
        public void ForgelanceJormun_UsesAnEnemyContractTarget()
        {
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "ForgelanceMechanicAdvisor.cs");

            Assert.Contains("TryExecuteJormunAgainstEnemy", advisor);
            Assert.Contains("actions.FindCastPlan(Jormun, enemy)", advisor);
            Assert.Contains("isDamage: true", advisor);
        }

        [Fact]
        public void PandawaFallback_RespectsTheLiveSoberOrDrunkDamageContract()
        {
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "PandawaAdventurerPolicy.cs");

            Assert.Contains("AllowsFallbackDamageChoice", policy);
            Assert.Contains("IsStateGatedAirDamageReady", policy);
            Assert.Contains("state-gated Air damage requires Sobre or Saoul", policy);
        }

        [Fact]
        public void XelorCellSummons_DoNotReuseAnOccupiedOwnedSummonCell()
        {
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "XelorAdventurerPolicy.cs");

            Assert.Contains("!HasOwnedSummonOnCell(ctx, cell)", policy);
            Assert.Contains("summon.Cell.Id == cell.Id", policy);
        }

        [Fact]
        public void SramInvisibility_OnlyBreaksForLethalOrDirectPhase()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SramAdventurerPolicy.cs");

            Assert.Contains("SramPhaseController.AllowsDirectDamage", actions);
            Assert.Contains("reveal_direct_phase", actions);
            Assert.Contains("SramPhaseController.AllowsDirectDamage", policy);
            Assert.Contains("sram preparation keeps invisibility until reveal turn", policy);
        }

        [Fact]
        public void SharedMovement_AllowsAProvenApproachOrTacticalDamageMoveToReuseAPath()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("var provenApproachMove = IsProvenApproachMove(moveDestination, reason);", actions);
            Assert.Contains("var allowBoundPathReuse = allowBoundAction", actions);
            Assert.Contains("var allowImmediatePathReverse = allowBoundAction", actions);
            Assert.Contains("return destinationDistance < currentDistance;", actions);
            Assert.DoesNotContain("Feca should spend remaining AP before moving for Retour du Baton", actions);
        }

        [Fact]
        public void MovedAreaSpellOnlyRejectsTheCellWhenItsDamageCanHitTheCaster()
        {
            Assert.False(AdventurerActions.ShouldRejectMovedDamageZone(
                explicitTriggerRisk: false,
                damageCanTargetCaster: false,
                casterInDirectZone: true,
                casterInTriggeredZone: false));
            Assert.True(AdventurerActions.ShouldRejectMovedDamageZone(
                explicitTriggerRisk: false,
                damageCanTargetCaster: true,
                casterInDirectZone: true,
                casterInTriggeredZone: false));
            Assert.False(AdventurerActions.ShouldRejectMovedDamageZone(
                explicitTriggerRisk: true,
                damageCanTargetCaster: true,
                casterInDirectZone: true,
                casterInTriggeredZone: true,
                requiredAttackMove: true));
        }

        [Fact]
        public void CurrentCellDamageHintRequiresTheTargetToBeInsideTheRealDamageZone()
        {
            Assert.False(AdventurerActions.ShouldTreatCurrentCellDamageAsAvailable(
                zoneHitsTarget: false,
                contractHasMeaningfulOutcome: true));
            Assert.False(AdventurerActions.ShouldTreatCurrentCellDamageAsAvailable(
                zoneHitsTarget: true,
                contractHasMeaningfulOutcome: false));
            Assert.True(AdventurerActions.ShouldTreatCurrentCellDamageAsAvailable(
                zoneHitsTarget: true,
                contractHasMeaningfulOutcome: true));
        }

        [Fact]
        public void MovedFallbackDamageChecksTheZoneFromItsPlannedOrigin()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("WouldDamageHitTarget(", actions);
            Assert.Contains("plan.MoveCell ?? Fighter.Cell", actions);
        }

        [Fact]
        public void AttackRouteChecksTheDamageZoneFromItsCandidateCell()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            Assert.Contains(
                "actions.WouldDamageHitTarget(spell.Id, target, target.Cell, cell)",
                movement);
        }

        [Fact]
        public void AttackRoute_DoesNotOpenAPathForOffDominantDamage()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            var route = movement.Substring(
                movement.IndexOf("private static bool CanCastUsefulAtTargetFromCell", StringComparison.Ordinal));

            Assert.Contains("GetDominantElementSpellIds", route);
            Assert.Contains("DominantElementOffensePolicy.IsOffDominantElementDamage", route);
            Assert.Contains("continue;", route);
        }

        [Fact]
        public void SharedMovement_KeepsPartialProgressInsteadOfRestartingTheRoute()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("var reachedDestination = moveDestination == null", actions);
            Assert.Contains("if (!reachedDestination)", actions);
            Assert.Contains("movement stopped at cell=", actions);
            Assert.Contains("partial movement accepted", actions);
            Assert.True(AdventurerActions.ShouldAcceptPartialMove(
                sourceCellId: 313,
                currentCellId: 355,
                destinationCellId: 356));
            Assert.False(AdventurerActions.ShouldAcceptPartialMove(
                sourceCellId: 313,
                currentCellId: 313,
                destinationCellId: 356));
        }

        [Fact]
        public void DirectApproach_PrefersACellThatOpensALegalAttack()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            Assert.Contains("var opensUsefulCast = actions != null && target != null", movement);
            Assert.Contains("CanCastUsefulAtTargetFromCell(ctx, actions, candidate, target)", movement);
            Assert.Contains("AllowsGenericDirectApproach(ctx)", movement);
            Assert.Contains("OpensUsefulCast = opensUsefulCast", movement);
            Assert.Contains("Approaches = reducesDistance || opensUsefulCast", movement);
            Assert.Contains("ThenByDescending(candidate => candidate.OpensUsefulCast)", movement);
            Assert.True(movement.IndexOf("ThenByDescending(candidate => candidate.ReducesDistance)", StringComparison.Ordinal) < movement.IndexOf("ThenByDescending(candidate => candidate.OpensLine)", StringComparison.Ordinal));
        }

        [Fact]
        public void Movement_OpensALegalAttackBeforeTakingGenericProgress()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            var directApproach = movement.IndexOf("leaves actionless cell={choice.Cell.Id} for approach cell={approachCell.Id}", StringComparison.Ordinal);
            var genericProgress = movement.IndexOf("leaves low-option cell={choice.Cell.Id} for progress cell={progressCell.Id}", StringComparison.Ordinal);

            Assert.True(directApproach >= 0);
            Assert.True(genericProgress >= 0);
            Assert.True(directApproach < genericProgress);

            var safeObjective = movement.Substring(movement.IndexOf("public bool TryFindSafeObjectiveCell", StringComparison.Ordinal));
            Assert.True(safeObjective.IndexOf("OrderByDescending(candidate => candidate.FutureAttackOptions)", StringComparison.Ordinal) < safeObjective.IndexOf("ThenByDescending(candidate => candidate.OpensLine)", StringComparison.Ordinal));
        }

        [Fact]
        public void ActionlessTurn_OpensALegalAttackBeforeChoosingASafeEndCell()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            var attackOpening = movement.IndexOf("phase=forced_attack_opening", StringComparison.Ordinal);
            var safeEndCell = movement.IndexOf("var choice = FindBestEndCell(ctx, needsUsefulPosition, actions);", StringComparison.Ordinal);

            Assert.True(attackOpening >= 0);
            Assert.True(safeEndCell >= 0);
            Assert.True(attackOpening < safeEndCell);
        }

        [Theory]
        [InlineData(false, false, true)]
        [InlineData(false, true, true)]
        [InlineData(true, true, true)]
        [InlineData(true, false, false)]
        public void ForcedDirectApproach_RequiresAUsefulCastOpening(
            bool forceActionOpening,
            bool opensUsefulCast,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerMovementPolicy.ShouldUseDirectApproach(forceActionOpening, opensUsefulCast));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Roublard, false, true, false, true)]
        [InlineData(PlayableBreedEnum.Roublard, false, true, true, false)]
        [InlineData(PlayableBreedEnum.Roublard, false, false, false, false)]
        [InlineData(PlayableBreedEnum.Iop, true, true, false, true)]
        [InlineData(PlayableBreedEnum.Iop, false, true, false, false)]
        public void Roublard_OnlyUsesDirectApproachAsAForcedNoAttackEscape(
            PlayableBreedEnum breed,
            bool allowsGenericDirectApproach,
            bool forceActionOpening,
            bool hasCurrentCellDirectDamage,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerMovementPolicy.ShouldAllowDirectApproach(
                    breed,
                    allowsGenericDirectApproach,
                    forceActionOpening,
                    hasCurrentCellDirectDamage));
        }

        [Fact]
        public void RoublardPolicy_OwnsItsGenericApproachOptOut()
        {
            Assert.False(
                AdventurerBreedPolicyRegistry.Instance
                    .Resolve(PlayableBreedEnum.Roublard)
                    .AllowsGenericDirectApproach);
            Assert.True(
                AdventurerBreedPolicyRegistry.Instance
                    .Resolve(PlayableBreedEnum.Iop)
                    .AllowsGenericDirectApproach);
        }

        [Fact]
        public void DirectDamageFallback_PrefersReachableDominantDamageBeforeOffElementDamage()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var dominantSpells = new HashSet<int> { 61, 76, 80 };
            var choices = new[]
            {
                new FallbackChoice(5843, isOffDominantElement: true, movementCost: 0, score: 500d),
                new FallbackChoice(13666, isOffDominantElement: false, movementCost: 3, score: 100d)
            };

            Assert.Contains("public bool TrySpendRemainingLegalDamage", actions);
            Assert.Contains("allowOffDominantFallback = false", actions);
            Assert.Contains("BreedElementPriorityRegistry.GetDominantElementSpells(Context)", actions);
            Assert.True(AdventurerActions.IsOffDominantElementDamage(
                AdventurerElement.Earth,
                dominantSpells,
                9803,
                null));
            Assert.False(AdventurerActions.IsOffDominantElementDamage(
                AdventurerElement.Earth,
                dominantSpells,
                61,
                null));

            var preferred = AdventurerActions.PreferDominantElementFallbackChoices(
                    choices,
                    choice => choice.IsOffDominantElement)
                .ToArray();

            Assert.Single(preferred);
            Assert.Equal(13666, preferred[0].SpellId);
            Assert.Equal(3, preferred[0].MovementCost);
        }

        [Fact]
        public void DirectDamageFallback_DoesNotUseOffElementWhenDominantDamageIsUnavailable()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("if (!allowOffDominantElement)", actions);
            Assert.Contains("Where(choice => !IsOffDominantElementDamage", actions);
            Assert.DoesNotContain("lethalOnly: true", actions);
            Assert.DoesNotContain("last_resort_off_element", actions);
        }

        [Fact]
        public void DirectDamageFallback_NeverRetriesOffElementAfterDominantChoicesFail()
        {
            var choices = new[]
            {
                new FallbackChoice(13666, isOffDominantElement: false, movementCost: 3, score: 100d),
                new FallbackChoice(5843, isOffDominantElement: true, movementCost: 0, score: 500d)
            };

            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            Assert.DoesNotContain("direct fallback using lethal off-element", actions);
            Assert.DoesNotContain("reason + \" lethal_off_element\"", actions);
        }

        [Fact]
        public void ExecutionGate_RejectsOffElementEvenWhenNoDominantCastIsReachable()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var elementPolicy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "DominantElementOffensePolicy.cs");
            var gateStart = actions.IndexOf("private bool ShouldRejectOffDominantDamage", StringComparison.Ordinal);
            var gateEnd = actions.IndexOf("internal static bool IsOffDominantElementDamage", gateStart, StringComparison.Ordinal);
            var gate = actions.Substring(gateStart, gateEnd - gateStart);

            Assert.DoesNotContain("candidate.EstimatedDamage >= targetLife", gate);
            Assert.DoesNotContain("return HasReachableDominantDamage();", actions);
            Assert.Contains("candidate.IsHeal", elementPolicy);
            Assert.Contains("candidate.Priority == AdventurerCandidatePriority.Emergency", elementPolicy);
            Assert.Contains("context?.Breed != PlayableBreedEnum.Eniripsa", elementPolicy);
            Assert.DoesNotContain("candidate.MechanicPayoffEvaluated", elementPolicy);

            var planner = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");
            Assert.Contains("candidate.RejectionReason = \"off-element offense\"", planner);
            Assert.DoesNotContain("if (!hasDominantOffense)", planner);
        }

        [Fact]
        public void DirectDamageFallback_DominantDamageAlsoWinsForSpecialFallbackCallers()
        {
            var choices = new[]
            {
                new FallbackChoice(5843, isOffDominantElement: true, movementCost: 0, score: 500d),
                new FallbackChoice(13666, isOffDominantElement: false, movementCost: 3, score: 100d)
            };

            var preferred = AdventurerActions.PreferDominantElementFallbackChoices(
                    choices,
                    choice => choice.IsOffDominantElement)
                .ToArray();

            Assert.Single(preferred);
            Assert.Equal(13666, preferred[0].SpellId);
        }

        [Fact]
        public void Osamodas_RejectsOffElementDamageFallbackBeforePassing()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "OsamodasRotationBook.cs");
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");

            Assert.Contains("PlayStandardTurn", rotation);
            Assert.DoesNotContain("allowOffDominantFallback: true", rotation);
            Assert.Contains("osamodas off-element damage rejected", policy);
        }

        [Fact]
        public void Roublard_UsesTheActualWaterAndEarthBombSpells()
        {
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "RoublardAdventurerPolicy.cs");
            var priorities = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "BreedElementPriorityRegistry.cs");

            Assert.Contains("return 13436;", policy);
            Assert.Contains("return 13491;", policy);
            Assert.Contains("{ AdventurerElement.Water, new[] { 13436", priorities);
            Assert.Contains("{ AdventurerElement.Earth, new[] { 13491", priorities);
            Assert.Contains("13491, 13482", priorities);
        }

        [Fact]
        public void SadidaAir_UsesLearnedDamageEffectsInsteadOfASpellIdExclusion()
        {
            var semantic = new SpellSemantic { SpellId = 9759 };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Air,
                Min = 20,
                Max = 24
            });

            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = 150,
                    RequestedElement = AdventurerElement.Air,
                    LearnedSpells = new[] { semantic }
                });

            Assert.True(route.Available);
            Assert.Contains(9759, route.DominantDamageSpellIds);
        }

        [Fact]
        public void RankCandidates_OsamodasLetsAUsefulBoostBeatAWeakerLegalSummon()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Osamodas,
                AdventurerElement.Fire);
            var summon = new AdventurerCandidate
            {
                SpellId = 34,
                IsSummon = true,
                ApCost = 3,
                ExpectedPayoff = 10d,
                Semantic = new SpellSemantic()
            };
            var boostSemantic = new SpellSemantic();
            boostSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.DamagePercent,
                Value = 100,
                Duration = 2,
                IsPercent = true
            });
            var usefulBoost = new AdventurerCandidate
            {
                SpellId = 927,
                IsBuff = true,
                ApCost = 2,
                ExpectedPayoff = 150d,
                Semantic = boostSemantic
            };

            var ranked = new AdventurerPlanner().RankCandidates(
                    context,
                    AdventurerCombatRole.Summoner,
                    new[] { summon, usefulBoost },
                    breedPolicy: new RankingOnlyOsamodasPolicy())
                .ToArray();

            Assert.Equal(new[] { 927, 34 }, ranked.Select(candidate => candidate.SpellId));
        }

        [Fact]
        public void RankCandidates_OsamodasFire20LetsDragoniqueBeatAWeakerLegalTofu()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Osamodas,
                AdventurerElement.Fire);
            var tofu = new AdventurerCandidate
            {
                SpellId = 34,
                IsSummon = true,
                ApCost = 3,
                ExpectedPayoff = 10d,
                Semantic = new SpellSemantic()
            };
            var dragonique = new AdventurerCandidate
            {
                SpellId = 21,
                IsDamage = true,
                IsHeal = true,
                EstimatedDamage = 140,
                EstimatedHeal = 40,
                TargetId = 1,
                TargetLifePoints = 1000,
                TargetMaxLifePoints = 1200,
                ApCost = 3,
                Semantic = new SpellSemantic()
            };
            dragonique.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 140,
                Max = 140
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                    context,
                    AdventurerCombatRole.Summoner,
                    new[] { tofu, dragonique },
                    breedPolicy: new RankingOnlyOsamodasPolicy())
                .ToArray();

            Assert.Equal(new[] { 21, 34 }, ranked.Select(candidate => candidate.SpellId));
        }

        [Fact]
        public void RankCandidates_OsamodasStillLetsACertainKillBeatALegalSummon()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Osamodas,
                AdventurerElement.Earth);
            var summon = new AdventurerCandidate
            {
                SpellId = 35,
                IsSummon = true,
                ApCost = 3,
                ExpectedPayoff = 120d,
                Semantic = new SpellSemantic()
            };
            var lethalDamage = new AdventurerCandidate
            {
                SpellId = 28,
                IsDamage = true,
                EstimatedDamage = 200,
                TargetId = 1,
                TargetLifePoints = 100,
                TargetMaxLifePoints = 100,
                ApCost = 3,
                Semantic = new SpellSemantic()
            };
            lethalDamage.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Earth,
                Min = 200,
                Max = 200
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                    context,
                    AdventurerCombatRole.Summoner,
                    new[] { summon, lethalDamage },
                    breedPolicy: new RankingOnlyOsamodasPolicy())
                .ToArray();

            Assert.Equal(new[] { 28, 35 }, ranked.Select(candidate => candidate.SpellId));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void Osamodas_DirectDamageOnlyPreemptsASummonWhenItIsLethal(
            bool directDamageIsLethal,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldProtectDirectOpportunityBeforeSummon(
                    PlayableBreedEnum.Osamodas,
                    planContainsSummon: true,
                    directDamageIsLethal: directDamageIsLethal));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void Eniripsa_DirectDamageOnlyPreemptsLapinoWhenItIsLethal(
            bool directDamageIsLethal,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldProtectDirectOpportunityBeforeSummon(
                    PlayableBreedEnum.Eniripsa,
                    planContainsSummon: true,
                    directDamageIsLethal: directDamageIsLethal));
        }

        [Theory]
        [InlineData(true, true, false, true)]
        [InlineData(true, false, true, true)]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, true, false)]
        public void BuiltPlan_IsKeptWhenPlannerBudgetExpiresAfterBuild(
            bool plannerBudgetExpired,
            bool planHasActions,
            bool planHasMovement,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldExecuteBuiltPlanDespiteExpiredBudget(
                    plannerBudgetExpired,
                    planHasActions,
                    planHasMovement));
        }

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        [InlineData(false, false, true)]
        public void DirectDamageOnlyPreemptsAVerifiedStrategicSetupWhenItIsLethal(
            bool planContainsVerifiedStrategicSetup,
            bool directDamageIsLethal,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldProtectDirectOpportunityBeforeVerifiedSetup(
                    planContainsVerifiedStrategicSetup,
                    directDamageIsLethal));
        }

        [Fact]
        public void RankCandidates_OsamodasKeepsSeveralLegalSummonsForCommonScoring()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Osamodas,
                AdventurerElement.Air);
            var firstTofu = new AdventurerCandidate
            {
                SpellId = 34,
                IsSummon = true,
                ApCost = 3,
                ExpectedPayoff = 20d,
                Semantic = new SpellSemantic()
            };
            var secondTofu = new AdventurerCandidate
            {
                SpellId = 38,
                IsSummon = true,
                ApCost = 3,
                ExpectedPayoff = 30d,
                Semantic = new SpellSemantic()
            };

            var ranked = new AdventurerPlanner().RankCandidates(
                    context,
                    AdventurerCombatRole.Summoner,
                    new[] { firstTofu, secondTofu },
                    breedPolicy: new RankingOnlyOsamodasPolicy())
                .ToArray();

            Assert.Equal(new[] { 38, 34 }, ranked.Select(candidate => candidate.SpellId));
        }

        [Fact]
        public void OffensiveRotations_DoNotTreatFecaSramOrSteamerAsPassiveRoles()
        {
            Assert.Contains("AdventurerCombatRole.RangedDamage", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "FecaRotationBook.cs"));
            Assert.Contains("AdventurerCombatRole.RangedDamage", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "SramRotationBook.cs"));
            Assert.Contains("AdventurerCombatRole.RangedDamage", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "SteamerRotationBook.cs"));
        }

        [Fact]
        public void HuppermageFallsBackToAPlayableElementWhenDominantCastIsUnavailable()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Rotations",
                "HuppermageRotationBook.cs");

            Assert.Contains("PlayStandardTurn", source);
            Assert.DoesNotContain("allowOffDominantFallback: true", source);
        }

        [Fact]
        public void ZobalRotation_UsesItsMaskAwareControllerInsteadOfTheGenericPlanner()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "ZobalRotationBook.cs");

            Assert.Contains("ZobalAdventurerController", rotation);
            Assert.Contains("m_controller.PlayTurn(current, currentActions)", rotation);
            Assert.Contains("PlayPlannerTurn", rotation);

            var controller = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "ZobalAdventurerController.cs");
            Assert.Contains("zobal direct damage fallback", controller);
            Assert.Contains("TryCastFirstLegalDamage", controller);
        }

        [Fact]
        public void FecaRoublardAndSteamer_ScoreDirectDamageBeforePassiveControlOrSetup()
        {
            var feca = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "FecaAdventurerPolicy.cs");
            var roublard = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "RoublardAdventurerPolicy.cs");
            var steamer = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SteamerAdventurerPolicy.cs");

            Assert.True(feca.IndexOf("if (candidate.IsDamage && IsElementDamageSpell(candidate.SpellId))", StringComparison.Ordinal) < feca.IndexOf("var control = ControlPayoff", StringComparison.Ordinal));
            Assert.Contains("return \"dominant_damage\";", feca);
            Assert.Contains("return HasActiveBomb(ctx) ? 60d : 90d;", roublard);
            Assert.Contains("return 160d;", steamer);
            Assert.Contains("return HasAnyTurret(ctx) ? 70d : 130d;", steamer);
        }

        [Fact]
        public void RoublardBombSetup_RejectsAnEmptyFirstWall()
        {
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    new RoublardTacticalBombState
                    {
                        Id = 1,
                        FamilyId = 4,
                        CellId = 329
                    }
                },
                Enemies = new[]
                {
                    new RoublardTacticalActorState
                    {
                        Id = 30,
                        CellId = 500
                    }
                }
            };
            var proposal = new RoublardTacticalProposal
            {
                Kind = RoublardTacticalActionKind.BombPlacement,
                PlacementFamilyId = 4,
                PlacementCellId = 410,
                HasCurrentDirectDamage = true
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(snapshot, proposal);

            Assert.True(evaluation.CreatesWall, evaluation.Reason);
            Assert.False(evaluation.Accepted);
            Assert.Equal("wall has no immediate payoff", evaluation.Reason);
        }

        [Fact]
        public void RoublardBombSetup_KeepsAFirstUsefulWallAboveADirectHit()
        {
            var snapshot = new RoublardTacticalSnapshot
            {
                Bombs = new[]
                {
                    new RoublardTacticalBombState
                    {
                        Id = 1,
                        FamilyId = 4,
                        CellId = 329
                    }
                },
                Enemies = new[]
                {
                    new RoublardTacticalActorState
                    {
                        Id = 30,
                        CellId = 370
                    }
                }
            };
            var proposal = new RoublardTacticalProposal
            {
                Kind = RoublardTacticalActionKind.BombPlacement,
                PlacementFamilyId = 4,
                PlacementCellId = 410,
                HasCurrentDirectDamage = true
            };

            var evaluation = RoublardTacticalEvaluator.Evaluate(snapshot, proposal);

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.True(evaluation.CreatesWall);
            Assert.Equal("bomb creates first wall", evaluation.Reason);
            Assert.Contains((short)370, evaluation.ProjectedWallCellIds);
        }

        [Fact]
        public void FecaDebugReason_OnlyCallsDamageDominantWhenTheSpellMatchesTheElement()
        {
            var feca = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "FecaAdventurerPolicy.cs");

            Assert.Contains(
                "if (candidate.IsDamage && MatchesDominantElement(ctx, candidate.SpellId))",
                feca);
        }

        [Fact]
        public void MovementHistory_DoesNotCarryAnUnfinishedAttackMoveIntoTheNextTurn()
        {
            var history = new AdventurerMovementHistory();
            history.RecordTurnOutcome(hadMovement: true, hadAction: false, movementRequiresAction: true);

            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: -2d, tacticalTargetCellId: 430);

            Assert.True(history.CanRequestMovement("direct_approach", hasBoundAction: false));
        }

        [Fact]
        public void Roublard_ControlSpells_ChooseTheirCastCenterForWallPayoff()
        {
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "RoublardAdventurerPolicy.cs");
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "RoublardBombAdvisor.cs");

            Assert.Contains("return IsBombSpell(spellId) || spellId == 13434 || spellId == 13437 || spellId == 13429 || spellId == 13487;", policy);
            Assert.Contains("return SelectWallControlCells(ctx, spellId);", policy);
            Assert.Contains("IsExistingWallCell(ctx, candidate.CastCell)", policy);
            Assert.Contains("RoublardWallControlGeometry.FindEnemyEntry", advisor);
            Assert.Contains("Botte and Aimantation are not single-target moves", advisor);
            Assert.Contains("centerPoint.OrientationTo(enemyPoint, false)", advisor);
        }

        [Fact]
        public void Roublard_RoublabotUsesTheSharedSummonPath()
        {
            var planner = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");
            var bot = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Summons", "Roubland", "Tymobot.cs");

            Assert.Contains("IsSummon = semantic.IsSummon || facts.SpellId == 13429", planner);
            Assert.Contains("m_expiring = true;", bot);
            Assert.Contains("Fighter.TurnPassed -= OnTurnPassed;", bot);
        }

        [Fact]
        public void DamageFallback_SkipsSpellsExhaustedByHistoryAndPrefersRotationOrder()
        {
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("CanCastByHistory(spell, plan.CastCell)", actions);
            Assert.Contains("Fighter.SpellHistory.CanCastSpell(spell.CurrentSpellLevel", actions);
            Assert.DoesNotContain("BreedElementPriorityRegistry.GetBonus(Context, spell.Id) * 3d", actions);
            Assert.DoesNotContain("score += 70d;", actions);
        }

        [Fact]
        public void EndTurnMove_TriesRankedCandidatesAndAllowsDefensiveRetreat()
        {
            var movement = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("BuildEndCellChoices(ctx, actions)", movement);
            Assert.Contains("trying next candidate", movement);
            Assert.Contains("ctx.Fighter.AP <= 0 || current.FutureAttackOptions > 0", movement);
            Assert.Contains("IsDefensiveRetreat(moveDestination)", actions);
            Assert.Contains("path reverses the previous movement", actions);
        }

        [Fact]
        public void BreedMechanicAdvisors_ContributeOnceAtTurnStartBeforeThePlanner()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "BreedRotationBook.cs");

            Assert.Contains("AdventurerMechanicRegistry.Instance.Resolve(ctx.Breed)", rotation);
            Assert.Contains("!(mechanicAdvisor is IBreedMechanicCandidateAdvisor)", rotation);
            Assert.Contains("mechanicAdvisor.TryContribute(ctx, actions)", rotation);
        }

        [Fact]
        public void Cra_ConsumesAReadyChargedShotBeforeStartingANewCharge()
        {
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "CraBeaconAdvisor.cs");

            var readyCharge = advisor.IndexOf("if (TryReadyChargedShot(ctx, actions, target))", StringComparison.Ordinal);
            var rangeProtection = advisor.IndexOf("TryProtectRange(ctx, actions, target, distance)", StringComparison.Ordinal);
            Assert.True(readyCharge >= 0 && rangeProtection >= 0 && readyCharge < rangeProtection);
            Assert.Contains("if (TryReadyChargedShot(ctx, actions, target))", advisor);
            Assert.Contains("HasChargedShotReady(ctx.Fighter, spellId)", advisor);
            Assert.Contains("consume ready charge", advisor);
        }

        [Fact]
        public void CraPushUtility_AllowsOffElementCastWhenTheEnemyIsInMelee()
        {
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "CraBeaconAdvisor.cs");
            var compact = advisor
                .Replace("\r", string.Empty)
                .Replace("\n", string.Empty)
                .Replace(" ", string.Empty);

            Assert.Contains(
                "TryExecuteKnownDamage(ctx,actions,target,PushSpells,\"advisor:crareason=pushkeepmeleeaway\",true,true)",
                compact);
        }

        [Fact]
        public void Cra_HandlesTheNearestContactTargetBeforeTheGeneralDamageTarget()
        {
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "CraBeaconAdvisor.cs");
            var compact = new string(advisor.Where(character => !char.IsWhiteSpace(character)).ToArray());

            var contactTarget = advisor.IndexOf("var contactTarget = ctx?.Enemies?", StringComparison.Ordinal);
            var selectedTarget = advisor.IndexOf("var target = actions.SelectBestEnemy();", StringComparison.Ordinal);
            Assert.True(contactTarget >= 0 && selectedTarget >= 0 && contactTarget < selectedTarget);
            Assert.Contains("DistanceToTarget(ctx,contactTarget)<=2", compact);
            Assert.Contains("TryProtectRange(ctx,actions,contactTarget", compact);
        }

        [Fact]
        public void Eliotrope_OpeningPrefersPortalPositionMovementOverDirectDamage()
        {
            var controller = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "EliotropePortalController.cs");

            Assert.DoesNotContain("opening fallback=direct_damage", controller);
            Assert.DoesNotContain("eliotrope opening lethal damage fallback", controller);
            Assert.Contains("TryMoveToOpeningPortalPosition", controller);
        }

        [Fact]
        public void SpecializedPortalAndBombPathsStayOutsideGenericDamageFallback()
        {
            var eliotrope = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "EliotropeRotationBook.cs");
            var roublard = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "RoublardBombAdvisor.cs");
            var planner = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("new EliotropePortalController()", eliotrope);
            Assert.Contains("TryAct(current, currentActions)", eliotrope);
            Assert.Contains("IBreedMechanicCandidateAdvisor", roublard);
            Assert.Contains("EvaluateCandidate", roublard);
            Assert.Contains("AdventurerCandidatePriority.BombWall", roublard);
            Assert.Contains("candidate.Priority != AdventurerCandidatePriority.BombWall", planner);
        }

        [Fact]
        public void PlannerTurn_RespectsTheConfiguredTimeBudget()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "BreedRotationBook.cs");
            var settings = ReadWorldServerFile("Settings.cs");

            Assert.Contains("AdventurerPlannerBudgetMilliseconds", settings);
            Assert.Contains("plannerDeadline", rotation);
            Assert.Contains("planner time budget exhausted", rotation);
            Assert.Contains("fallback = \"positioning\"", rotation);
        }

        [Fact]
        public void ExplicitViableElementIsNotReplacedByAnotherRobustElement()
        {
            var selector = ReadWorldServerFile(
                "game", "Adventurers", "AdventurerEquipmentSelector.cs");

            Assert.DoesNotContain(
                "(!robustElements.Any() || robustElements.Contains(requestedElement.Value))",
                selector);
            Assert.Contains("&& IsViableElement(spells, requestedElement.Value)", selector);
        }

        [Fact]
        public void DominantElementCheckIncludesCriticalHitEffects()
        {
            var evaluator = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerContractOutcomeEvaluator.cs");

            Assert.Contains("contract.NormalEffects.Concat(contract.CriticalEffects)", evaluator);
        }

        [Fact]
        public void Eliotrope_RebuildsPortalRoutesBeforeAnyDirectFallback()
        {
            var controller = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "EliotropePortalController.cs");

            Assert.DoesNotContain(
                "eliotrope lethal damage before portal reposition",
                controller);
            Assert.Contains("FindProjectedDamageAfterReposition(", controller);
            // The bounded portal search must prove the snapshot has no safe
            // action before it releases the direct-damage lock, and that proof
            // authorises the fallback for any side of the duel: no
            // defender-only gate may reappear.
            Assert.Contains("EliotropeDirectFallbackAllowed", controller);
            Assert.DoesNotContain("isSyntheticDefender", controller);
            Assert.DoesNotContain("IsSyntheticDefenderRecovery", controller);
            Assert.DoesNotContain("portal_attack_unavailable recovery=direct_damage", controller);
        }

        /// <summary>
        /// The Eliotrope recovery path is split between a producer and a
        /// consumer: AdventurerActions labels the fallback cast while
        /// CombatRuntimeRules decides whether that cast is legal. If the
        /// produced label drifts out of the oracle's accepted set, every
        /// legitimate recovery cast is reported as
        /// ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL. Pin the contract between the
        /// two files instead of the implementation that happens to emit it.
        /// </summary>
        [Fact]
        public void EliotropeDirectFallbackLabel_StaysInsideTheOracleAcceptedSet()
        {
            const string fallbackLabel = "direct_non_lethal_fallback recovery=direct_damage";

            var actions = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var oracle = ReadWorldServerFile(
                "game", "Adventurers", "CombatRuntime", "CombatRuntimeCli.cs");

            Assert.Contains(fallbackLabel, actions);
            // The oracle matches on both halves separately, so each one has to
            // stay present for the producer label to be recognised.
            Assert.Contains("direct_non_lethal_fallback", oracle);
            Assert.Contains("recovery=direct_damage", oracle);
        }

        [Fact]
        public void CraEmergencyContactEscape_StillTriesAFartherVisitedCell()
        {
            var movement = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");
            var actions = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("emergency_contact_escape", movement);
            Assert.Contains("NearestEnemyDistance > currentDistance", movement);
            Assert.Contains("BlocksWalkWhileLockedWithRemainingAp", actions);
            Assert.DoesNotContain("accepted controlled progress despite tackle risk", actions);
        }

        [Fact]
        public void Zobal_PreparesAMaskBeforeNonLethalDamage()
        {
            var controller = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "ZobalAdventurerController.cs");

            Assert.DoesNotContain("zobal direct damage before mask", controller);
            Assert.Contains("zobal lethal damage before mask", controller);
            Assert.Contains("mask required by attack", controller);
            Assert.True(
                controller.IndexOf("zobal lethal damage before mask", StringComparison.Ordinal)
                < controller.IndexOf("mask required by attack", StringComparison.Ordinal));
        }


        [Fact]
        public void RuntimeMovementLoopCountsSummonsAsProgress()
        {
            var runtime = ReadWorldServerFile(
                "game", "Adventurers", "CombatRuntime", "CombatRuntimeCli.cs");

            Assert.Contains("IsAdventurerMechanicalProgress", runtime);
            Assert.Contains("action.Kind == \"summon\"", runtime);
            Assert.Contains("action.SummonCellIds.Any(cellId => cellId >= 0)", runtime);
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

        private sealed class FallbackChoice
        {
            public FallbackChoice(int spellId, bool isOffDominantElement, int movementCost, double score)
            {
                SpellId = spellId;
                IsOffDominantElement = isOffDominantElement;
                MovementCost = movementCost;
                Score = score;
            }

            public int SpellId { get; }
            public bool IsOffDominantElement { get; }
            public int MovementCost { get; }
            public double Score { get; }
        }

        private sealed class RankingOnlyOsamodasPolicy : AdventurerBreedPolicy
        {
            public RankingOnlyOsamodasPolicy()
                : base(
                    PlayableBreedEnum.Osamodas,
                    "Osamodas ranking test",
                    0,
                    8,
                    true,
                    0d,
                    0d,
                    0d)
            {
            }

            public override double ScoreCandidate(
                AdventurerContext ctx,
                AdventurerCandidate candidate)
            {
                return candidate?.ExpectedPayoff ?? 0d;
            }
        }
    }
}
