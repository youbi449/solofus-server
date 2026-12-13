using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class SacrieurMechanicTests
    {
        private static int s_actorId;

        [Fact]
        public void SacrieurHasAClassMechanicAdvisor()
        {
            Assert.IsType<SacrieurMechanicAdvisor>(
                AdventurerMechanicRegistry.Instance.Resolve(PlayableBreedEnum.Sacrieur));
        }

        [Fact]
        public void DecimationIsNoLongerGloballyRejected()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Earth);

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                ctx,
                new AdventurerCandidate { SpellId = 12731, IsDamage = true }));
        }

        [Fact]
        public void ChatimentIsNoLongerGloballyRejected()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Fire);

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                ctx,
                new AdventurerCandidate { SpellId = SacrieurTacticalRules.ChatimentSpellId, IsDamage = true }));
        }

        [Theory]
        [InlineData(500, 1000, 20, 1, 100d, true)]
        [InlineData(400, 1000, 20, 1, 80d, false)]
        [InlineData(800, 1000, 20, 0, 160d, false)]
        [InlineData(800, 1000, 20, 1, 0d, false)]
        public void ChatimentRequiresSafeProjectedLifeAndMeasuredEnemyPayoff(
            int lifePoints,
            int maxLifePoints,
            int vitalityCostPercent,
            int enemyCount,
            double estimatedEnemyDamage,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldUseChatiment(
                    lifePoints,
                    maxLifePoints,
                    vitalityCostPercent,
                    enemyCount,
                    estimatedEnemyDamage));
        }

        [Theory]
        [InlineData(0.95d, 0)]
        [InlineData(0.85d, 1)]
        [InlineData(0.75d, 2)]
        [InlineData(0.65d, 3)]
        [InlineData(0.55d, 4)]
        [InlineData(0.45d, 5)]
        [InlineData(0.35d, 6)]
        [InlineData(0.25d, 7)]
        [InlineData(0.15d, 8)]
        [InlineData(0.05d, 9)]
        public void ChatimentUsesTheLiveSufferingLifeTier(
            double projectedLifeRatio,
            int expectedTier)
        {
            Assert.Equal(
                expectedTier,
                SacrieurTacticalRules.GetChatimentSufferingTierIndex(projectedLifeRatio));
        }

        [Theory]
        [InlineData(800, 1000, 30, 19, 900, 1000, true)]
        [InlineData(800, 1000, 30, 19, 700, 1000, false)]
        [InlineData(400, 1000, 30, 30, 900, 1000, false)]
        public void ChatimentSetupRequiresSafeLifeAndARealBoostedFollowUp(
            int lifePoints,
            int maxLifePoints,
            int vitalityCostPercent,
            int damageBonusPercent,
            int followUpDamage,
            double bestSimpleActionScore,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldUseChatimentSetup(
                    lifePoints,
                    maxLifePoints,
                    vitalityCostPercent,
                    damageBonusPercent,
                    followUpDamage,
                    bestSimpleActionScore));
        }

        [Fact]
        public void ChatimentDamageBonusReadsTheSelectedLiveSufferingSubspell()
        {
            var suffering = new SpellSemantic { SpellId = 14087 };
            var tier = new SpellSemantic { SpellId = 13986 };
            tier.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.DamagePercent,
                Value = 19
            });
            suffering.SubSpells.Add(new SubSpellSemantic
            {
                SubSpellId = 13986,
                Spell = tier
            });
            var semantic = new SpellSemantic();
            semantic.SubSpells.Add(new SubSpellSemantic
            {
                SubSpellId = 14087,
                Spell = suffering
            });

            Assert.Equal(
                19,
                SacrieurMechanicAdvisor.GetChatimentDamageBonusPercent(semantic, 0.42d));
        }

        [Theory]
        [InlineData(615, false)]
        [InlineData(616, true)]
        [InlineData(625, true)]
        [InlineData(626, false)]
        public void ChatimentSufferingStateRangeMatchesTheLiveStateChain(
            int stateId,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.IsChatimentSufferingState(stateId));
        }

        [Fact]
        public void ChatimentCandidateUsesLivePercentDamageWhenTheLifeCostIsSafe()
        {
            var sacrieur = CreateActor(800, 1000);
            var enemy = CreateActor(1000, 1000);
            var ctx = CreateContext(sacrieur, sacrieur, enemy, AdventurerElement.Fire);
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Neutral,
                Min = 20,
                Max = 20,
                IsPercent = true
            });
            semantic.Debuffs.Add(new DebuffEffectSemantic
            {
                Type = DebuffType.Vitality,
                Value = 20
            });
            var damage = AdventurerDamageEstimator.Estimate(semantic, sacrieur, enemy);
            var candidate = new AdventurerCandidate
            {
                SpellId = SacrieurTacticalRules.ChatimentSpellId,
                IsDamage = true,
                Semantic = semantic,
                AreaDamageEnemyCount = 1,
                AffectedTargets = new[]
                {
                    new AdventurerSimulatedTarget(
                        enemy.Id,
                        enemy.LifePoints,
                        enemy.MaxLifePoints,
                        damage)
                }
            };

            var evaluation = new SacrieurMechanicAdvisor().EvaluateCandidate(ctx, candidate);

            Assert.True(evaluation.Accepted, evaluation.Reason);
            Assert.Equal(160, candidate.EstimatedDamage);
        }

        [Fact]
        public void ChatimentCandidateRejectsAProjectedCriticalLifeCost()
        {
            var sacrieur = CreateActor(400, 1000);
            var enemy = CreateActor(1000, 1000);
            var ctx = CreateContext(sacrieur, sacrieur, enemy, AdventurerElement.Fire);
            var semantic = new SpellSemantic();
            semantic.Debuffs.Add(new DebuffEffectSemantic
            {
                Type = DebuffType.Vitality,
                Value = 20
            });
            var candidate = new AdventurerCandidate
            {
                SpellId = SacrieurTacticalRules.ChatimentSpellId,
                IsDamage = true,
                Semantic = semantic,
                AreaDamageEnemyCount = 1,
                AffectedTargets = new[]
                {
                    new AdventurerSimulatedTarget(enemy.Id, 1000, 1000, 80)
                }
            };

            var evaluation = new SacrieurMechanicAdvisor().EvaluateCandidate(ctx, candidate);

            Assert.False(evaluation.Accepted);
            Assert.Contains("safe measured enemy payoff", evaluation.Reason);
        }

        [Theory]
        [InlineData(800, 300, true)]
        [InlineData(440, 300, false)]
        [InlineData(800, 351, false)]
        public void SacrificeUsesTheSafeCriticalAllyRule(
            int sacrieurLife,
            int allyLife,
            bool expected)
        {
            var sacrieur = CreateActor(sacrieurLife, 1000);
            var ally = CreateActor(allyLife, 1000);
            var enemy = CreateActor(1000, 1000);
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Earth);
            SetContextProperty(ctx, "Fighter", sacrieur);
            SetContextProperty(ctx, "Allies", new List<FightActor> { sacrieur, ally });
            SetContextProperty(ctx, "Enemies", new List<FightActor> { enemy });

            Assert.Equal(
                expected,
                SpecialSpellRuleRegistry.Instance.Allows(
                    ctx,
                    new AdventurerCandidate { SpellId = 12739, Target = ally }));
        }

        [Fact]
        public void PunishmentCandidateUsesTheRuntimeFormulaAndDetectsAKill()
        {
            var sacrieur = CreateActor(500, 1000);
            var enemy = CreateActor(250, 1000);
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Water);
            SetContextProperty(ctx, "Fighter", sacrieur);
            SetContextProperty(ctx, "Allies", new List<FightActor> { sacrieur });
            SetContextProperty(ctx, "Enemies", new List<FightActor> { enemy });
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic { Min = 30, Max = 30 });
            var candidate = new AdventurerCandidate
            {
                SpellId = 12741,
                Target = enemy,
                IsDamage = true,
                Semantic = semantic
            };

            var evaluation = new SacrieurMechanicAdvisor().EvaluateCandidate(ctx, candidate);

            Assert.True(evaluation.Accepted);
            Assert.Equal(300, candidate.EstimatedDamage);
            Assert.True(evaluation.IsLethal);
            Assert.Equal(AdventurerCandidatePriority.Kill, evaluation.Priority);
        }

        [Fact]
        public void PunishmentEffect672BecomesADamageCandidateAndKeepsItsDiceValue()
        {
            var semantic = new SpellSemantic
            {
                SpellId = 12741,
                ApCost = 4,
                TargetTypes = SpellTargetType.ALLY_ALL | SpellTargetType.ENEMY_ALL
            };
            SpellSemanticBuilder.ParseEffect(
                new EffectDice(EffectsEnum.Effect_Punishment_Damage, 0, 37, 0),
                semantic,
                0);
            var damage = Assert.Single(semantic.Damages);
            Assert.Equal(37, damage.Min);
            Assert.True(AdventurerActions.IsDirectOffensiveSpell(12741, semantic));

            var sacrieur = CreateActor(500, 1000);
            var enemy = CreateActor(500, 1000);
            var ctx = CreateContext(sacrieur, sacrieur, enemy, AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 12741,
                Target = enemy,
                IsDamage = true,
                Semantic = semantic
            };

            var evaluation = new SacrieurMechanicAdvisor().EvaluateCandidate(ctx, candidate);

            Assert.True(evaluation.Accepted);
            Assert.Equal(370, candidate.EstimatedDamage);
        }

        [Fact]
        public void MutilationCandidateRequiresAnImmediateDominantSpellWithRemainingAp()
        {
            var sacrieur = CreateActor(800, 1000, 6);
            var enemy = CreateActor(1000, 1000);
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Fire);
            SetContextProperty(ctx, "Fighter", sacrieur);
            SetContextProperty(ctx, "Allies", new List<FightActor> { sacrieur });
            SetContextProperty(ctx, "Enemies", new List<FightActor> { enemy });

            var damageSemantic = new SpellSemantic
            {
                ApCost = 4,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            damageSemantic.Damages.Add(new DamageEffectSemantic { Min = 100, Max = 100 });
            var facts = new AdventurerSpellFacts(12730, null, damageSemantic);
            var candidateSemantic = new SpellSemantic { ApCost = 2 };
            candidateSemantic.Buffs.Add(new BuffEffectSemantic { Type = BuffType.Damage, Value = 50 });
            var candidate = new AdventurerCandidate
            {
                SpellId = 12737,
                ApCost = 2,
                IsSetup = true,
                Semantic = candidateSemantic
            };
            var advisor = new SacrieurMechanicAdvisor();
            var legalActions = new AdventurerActions(
                ctx,
                new[] { 12730 },
                new[] { 12730 },
                spellFacts: new[] { facts });
            var blockedActions = new AdventurerActions(
                ctx,
                new[] { 12730 },
                new int[0],
                spellFacts: new[] { facts });
            var reachableAfterMoveActions = new AdventurerActions(
                ctx,
                new[] { 12730 },
                new int[0],
                reachableAfterMoveSpells: new[] { 12730 },
                spellFacts: new[] { facts });

            var accepted = advisor.EvaluateCandidate(ctx, candidate, legalActions, hasActiveMutilation: false);
            var rejected = advisor.EvaluateCandidate(ctx, candidate, blockedActions, hasActiveMutilation: false);
            var acceptedAfterMove = advisor.EvaluateCandidate(
                ctx,
                candidate,
                reachableAfterMoveActions,
                hasActiveMutilation: false);

            Assert.True(accepted.Accepted);
            Assert.Equal(AdventurerCandidatePriority.StrategicSetup, accepted.Priority);
            Assert.False(rejected.Accepted);
            Assert.True(acceptedAfterMove.Accepted);
        }

        [Fact]
        public void MutilationReadsTheLiveRawDamageBonusWhenSemanticBuffsAreEmpty()
        {
            var semantic = new SpellSemantic { SpellId = 12737 };
            var rawEffects = new[]
            {
                new EffectDice(EffectsEnum.Effect_IncreaseDamage_138, 0, 150, 0)
            };

            Assert.Equal(
                150,
                SacrieurMechanicAdvisor.GetDamageBuffValue(semantic, rawEffects));
        }

        [Fact]
        public void MutilationContractProofRequiresASelfTargetAndLiveDamageEffect()
        {
            var sacrieur = CreateActor(800, 1000);
            var enemy = CreateActor(1000, 1000);
            var rawEffects = new[]
            {
                new EffectDice(EffectsEnum.Effect_IncreaseDamage_138, 0, 150, 0)
            };

            Assert.True(SacrieurMechanicAdvisor.HasVerifiedMutilationOutcome(
                12737,
                sacrieur,
                sacrieur,
                rawEffects));
            Assert.False(SacrieurMechanicAdvisor.HasVerifiedMutilationOutcome(
                12737,
                sacrieur,
                enemy,
                rawEffects));
            Assert.False(SacrieurMechanicAdvisor.HasVerifiedMutilationOutcome(
                12737,
                sacrieur,
                sacrieur,
                new EffectDice[0]));
        }

        [Theory]
        [InlineData(12737)]
        [InlineData(12743)]
        [InlineData(12759)]
        public void SelfOnlySacrieurSpellsTargetTheSacrieur(int spellId)
        {
            var sacrieur = CreateActor(800, 1000, 7);
            var owner = CreateActor(1000, 1000, 7);
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, AdventurerElement.Fire);
            SetContextProperty(ctx, "Fighter", sacrieur);
            SetContextProperty(ctx, "Allies", new List<FightActor> { owner });
            var semantic = new SpellSemantic
            {
                SpellId = spellId,
                TargetTypes = SpellTargetType.SELF
            };

            var targets = new SacrieurAdventurerPolicy()
                .SelectActorTargets(ctx, spellId, semantic);

            Assert.Same(sacrieur, Assert.Single(targets));
        }

        [Fact]
        public void AttractionRequiresAReachableDominantHitThatItCanOpen()
        {
            var sacrieur = CreateActor(800, 1000, 7);
            var enemy = CreateActor(1000, 1000);
            var ctx = CreateContext(sacrieur, sacrieur, enemy, AdventurerElement.Fire);
            var damageSemantic = new SpellSemantic
            {
                ApCost = 4,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            damageSemantic.Damages.Add(new DamageEffectSemantic { Min = 100, Max = 100 });
            var facts = new AdventurerSpellFacts(12730, null, damageSemantic);
            var attractionSemantic = new SpellSemantic { ApCost = 3 };
            attractionSemantic.Movements.Add(new MovementEffectSemantic
            {
                Type = MovementType.Pull,
                Distance = 3
            });
            var candidate = new AdventurerCandidate
            {
                SpellId = 12735,
                Target = enemy,
                ApCost = 3,
                Semantic = attractionSemantic
            };
            var advisor = new SacrieurMechanicAdvisor();
            var opensHit = new AdventurerActions(
                ctx,
                new[] { 12730 },
                new int[0],
                reachableAfterMoveSpells: new[] { 12730 },
                spellFacts: new[] { facts });
            var opensNothing = new AdventurerActions(
                ctx,
                new[] { 12730 },
                new int[0],
                spellFacts: new[] { facts });

            var opened = advisor.EvaluateCandidate(ctx, candidate, opensHit, false);
            Assert.True(opened.Accepted, opened.Reason);
            Assert.False(advisor.EvaluateCandidate(ctx, candidate, opensNothing, false).Accepted);
        }

        [Theory]
        [InlineData(true, true, 0.80d, true, true)]
        [InlineData(true, true, 0.80d, false, false)]
        [InlineData(true, true, 0.35d, true, false)]
        [InlineData(false, true, 0.80d, true, false)]
        public void SacrieurKeepsOnlyAPositionThatPreservesDominantDamage(
            bool actionSucceeded,
            bool hasLivingEnemy,
            double lifeRatio,
            bool hasDominantCastGeometry,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurAdventurerPolicy.ShouldHoldMeleeContact(
                    actionSucceeded,
                    hasLivingEnemy,
                    lifeRatio,
                    hasDominantCastGeometry));
        }

        [Theory]
        [InlineData(0.70d, false, true, 260d, 200d, true)]
        [InlineData(0.70d, false, false, 260d, 200d, false)]
        [InlineData(0.70d, true, true, 260d, 200d, false)]
        [InlineData(0.35d, false, true, 260d, 200d, false)]
        [InlineData(0.70d, false, true, 200d, 200d, false)]
        public void MutilationNeedsASafeImmediateDominantFollowUpThatBeatsTheSimpleAction(
            double lifeRatio,
            bool hasActiveMutilation,
            bool hasImmediateDominantFollowUp,
            double setupSequenceScore,
            double bestSimpleActionScore,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldUseMutilation(
                    lifeRatio,
                    hasActiveMutilation,
                    hasImmediateDominantFollowUp,
                    setupSequenceScore,
                    bestSimpleActionScore));
        }

        [Theory]
        [InlineData(0.80d, true, true, false)]
        [InlineData(0.80d, true, false, true)]
        [InlineData(0.50d, true, true, true)]
        [InlineData(0.60d, true, true, false)]
        [InlineData(0.50d, false, true, false)]
        [InlineData(0.30d, true, false, false)]
        public void MutilationRecastOnlyPaysForAShield(
            double lifeRatio,
            bool hasActiveMutilation,
            bool hasCoagulationState,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldRecastMutilationForShield(
                    lifeRatio,
                    hasActiveMutilation,
                    hasCoagulationState));
        }

        [Theory]
        [InlineData(12739, 0.35d, 0.45d, true, true)]
        [InlineData(12736, 0.20d, 0.80d, true, true)]
        [InlineData(99999, 0.35d, 0.449d, true, false)]
        [InlineData(12739, 0.351d, 0.80d, true, false)]
        [InlineData(99999, 0.20d, 0.80d, false, false)]
        [InlineData(12735, 0.20d, 0.80d, true, false)]
        public void RescueSpellsNeedACriticalAllyARealPayoffAndSafeProjectedLife(
            int spellId,
            double allyLifeRatio,
            double projectedSacrieurLifeRatio,
            bool hasRealRescuePayoff,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldUseRescue(
                    spellId,
                    allyLifeRatio,
                    projectedSacrieurLifeRatio,
                    hasRealRescuePayoff));
        }

        [Theory]
        [InlineData(12735, 0.20d, true, false, true)]
        [InlineData(12735, 0.80d, false, true, false)]
        [InlineData(12736, 0.45d, true, false, true)]
        [InlineData(12736, 0.80d, false, true, true)]
        [InlineData(12736, 0.449d, true, false, false)]
        [InlineData(99999, 0.80d, true, true, false)]
        public void PlacementNeedsAnImmediateDominantHitOrASafeRescue(
            int spellId,
            double projectedSacrieurLifeRatio,
            bool opensImmediateDominantHit,
            bool performsSafeRescue,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldUsePlacement(
                    spellId,
                    projectedSacrieurLifeRatio,
                    opensImmediateDominantHit,
                    performsSafeRescue));
        }

        [Theory]
        [InlineData(30, 500, 1000, 1000, 300)]
        [InlineData(30, 499, 1000, 1000, 299)]
        [InlineData(30, 500, 1000, 800, 240)]
        [InlineData(30, 0, 1000, 1000, 0)]
        [InlineData(30, 1000, 1000, 1000, 0)]
        [InlineData(30, 500, 0, 1000, 0)]
        public void PunishmentEstimateUsesTheRuntimeCurve(
            int effectPercent,
            int lifePoints,
            int maxLifePoints,
            int maxLifeWithoutPermanentDamages,
            int expected)
        {
            Assert.Equal(
                expected,
                PunishmentDamageFormula.Calculate(
                    effectPercent,
                    lifePoints,
                    maxLifePoints,
                    maxLifeWithoutPermanentDamages));
        }

        [Theory]
        [InlineData(0.70d, 250, true)]
        [InlineData(0.70d, 0, false)]
        [InlineData(0.30d, 500, false)]
        public void PunitionChainsOnlyWithSafeLifeAndRealErosion(
            double lifeRatio,
            int permanentDamages,
            bool expected)
        {
            Assert.Equal(
                expected,
                SacrieurTacticalRules.ShouldChainPunition(lifeRatio, permanentDamages));
        }

        [Fact]
        public void PunitionEstimateAddsTheLiveErodedLifeDamage()
        {
            var sacrieur = CreateActor(400, 1000);
            var enemy = CreateActor(1000, 1000);
            var ctx = CreateContext(sacrieur, sacrieur, enemy, AdventurerElement.Water);
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic { Min = 30, Max = 30 });
            var candidate = new AdventurerCandidate
            {
                SpellId = 12741,
                Target = enemy,
                IsDamage = true,
                Semantic = semantic
            };
            var advisor = new SacrieurMechanicAdvisor();

            advisor.EvaluateCandidate(ctx, candidate);
            var withoutErosion = candidate.EstimatedDamage;

            sacrieur.CompanionStats.Health.PermanentDamages = 200;
            candidate.EstimatedDamage = 0;
            var evaluation = advisor.EvaluateCandidate(ctx, candidate);

            Assert.True(evaluation.Accepted);
            Assert.True(candidate.EstimatedDamage > withoutErosion);
            Assert.Equal(360, candidate.EstimatedDamage);
        }

        private static CompanionActor CreateActor(int lifePoints, int maxLifePoints, int actionPoints = 6)
        {
            var actor = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            actor.FighterId = Interlocked.Increment(ref s_actorId);
            actor.CompanionStats = new StatsFields(actor);
            actor.CompanionStats.Fields.Add(
                PlayerFields.Vitality,
                new StatsData(actor, PlayerFields.Vitality, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.Health,
                new StatsHealth(actor, maxLifePoints, maxLifePoints - lifePoints));
            actor.CompanionStats.Fields.Add(
                PlayerFields.AP,
                new StatsAP(actor, actionPoints));
            actor.CompanionStats.Fields.Add(
                PlayerFields.MP,
                new StatsMP(actor, 3));
            return actor;
        }

        private static AdventurerContext CreateContext(
            CompanionActor sacrieur,
            FightActor ally,
            FightActor enemy,
            AdventurerElement element = AdventurerElement.Earth)
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sacrieur, element);
            SetContextProperty(ctx, "Fighter", sacrieur);
            SetContextProperty(ctx, "Allies", new List<FightActor> { sacrieur, ally });
            SetContextProperty(ctx, "Enemies", new List<FightActor> { enemy });
            return ctx;
        }

        private static void SetContextProperty(AdventurerContext ctx, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(ctx, value, null);
        }
    }
}
