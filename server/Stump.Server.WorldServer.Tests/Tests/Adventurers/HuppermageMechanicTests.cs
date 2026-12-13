using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class HuppermageMechanicTests
    {
        private static int s_actorId;

        [Fact]
        public void ProfitableLearnedCombinationStillAllowsDrainWhenStealPayoffWins()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            var enemy = CreateActor(1000, 1000, 8);
            AddRune(enemy, HuppermageRuneProfile.RuneAir);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);
            SetContextProperty(context, "Fighter", huppermage);
            SetContextProperty(context, "Allies", new List<FightActor> { huppermage });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            context.AnalysisCache.GetSpellFacts(() => new List<AdventurerSpellFacts>
            {
                new AdventurerSpellFacts(
                    13718,
                    null,
                    CreateDamageSemantic(13718, 2, ElementType.Fire, 60))
            });
            var drain = new AdventurerCandidate
            {
                SpellId = HuppermageRuneProfile.DrainElemental,
                Target = enemy,
                IsDamage = true,
                EstimatedDamage = 20
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, drain));
        }

        [Fact]
        public void NextTurnCombinationDoesNotBlockACastableDrainWithActiveRunes()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            huppermage.CompanionStats.AP.Used = 6;
            var enemy = CreateActor(1000, 1000, 8);
            AddRune(enemy, HuppermageRuneProfile.RuneAir);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);
            SetContextProperty(context, "Fighter", huppermage);
            SetContextProperty(context, "Allies", new List<FightActor> { huppermage });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            context.AnalysisCache.GetSpellFacts(() => new List<AdventurerSpellFacts>
            {
                new AdventurerSpellFacts(
                    13718,
                    null,
                    CreateDamageSemantic(13718, 3, ElementType.Fire, 60))
            });
            var drain = new AdventurerCandidate
            {
                SpellId = HuppermageRuneProfile.DrainElemental,
                Target = enemy,
                IsDamage = true,
                EstimatedDamage = 20
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, drain));
        }

        [Fact]
        public void WaterProfilePrefersLearnedAirCombinationWhenEarthDamageIsResisted()
        {
            var enemy = CreateActor(1000, 1000, 8);
            var earth = new HuppermageRuneProfile.CombinationOpportunity(
                enemy,
                AdventurerElement.Water,
                AdventurerElement.Earth,
                13725,
                HuppermageRuneProfile.CombinationTiming.CurrentTurn,
                damageAfterResistance: 4,
                pairEffectValue: HuppermageRuneProfile.EstimatePairEffectValue(
                    AdventurerElement.Water,
                    AdventurerElement.Earth,
                    enemy));
            var air = new HuppermageRuneProfile.CombinationOpportunity(
                enemy,
                AdventurerElement.Water,
                AdventurerElement.Air,
                13669,
                HuppermageRuneProfile.CombinationTiming.CurrentTurn,
                damageAfterResistance: 15,
                pairEffectValue: HuppermageRuneProfile.EstimatePairEffectValue(
                    AdventurerElement.Water,
                    AdventurerElement.Air,
                    enemy));

            var decision = HuppermageRuneProfile.Decide(
                new[] { earth, air },
                drainValue: 20d,
                drainIsLethal: false);

            Assert.Equal(AdventurerElement.Air, decision.BestCombination.Complement);
            Assert.Equal(13669, decision.BestCombination.SpellId);
            Assert.Equal(
                6423,
                HuppermageRuneProfile.GetCombinationEffect(
                    AdventurerElement.Water,
                    AdventurerElement.Air).EffectSpellId);
        }

        [Fact]
        public void AdvisorChoosesBestCombinationAcrossAllEnemies()
        {
            var routineTarget = CreateActor(1000, 1000, 8);
            AddRune(routineTarget, HuppermageRuneProfile.RuneWater);
            var tacticalTarget = CreateActor(1000, 1000, 8);
            AddRune(tacticalTarget, HuppermageRuneProfile.RuneFire);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Water);
            SetContextProperty(
                context,
                "Enemies",
                new List<FightActor> { routineTarget, tacticalTarget });
            var actions = new AdventurerActions(
                context,
                new[] { 13725, 13669 },
                new[] { 13725, 13669 },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(
                        13725,
                        null,
                        CreateDamageSemantic(13725, 2, ElementType.Earth, 10)),
                    new AdventurerSpellFacts(
                        13669,
                        null,
                        CreateDamageSemantic(13669, 3, ElementType.Air, 40))
                });

            using (actions.BeginIntentCollection())
            {
                Assert.True(new HuppermageRuneAdvisor().TryContribute(context, actions));
            }

            var proposal = Assert.Single(actions.ProposedCandidates);
            Assert.Same(tacticalTarget, proposal.Target);
            Assert.Equal(13669, proposal.SpellId);
            Assert.True(proposal.AllowOffDominantElement);
        }

        [Fact]
        public void DrainWithoutRuneOnItsTargetRemainsRejected()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            var enemy = CreateActor(1000, 1000, 8);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Fire);
            SetContextProperty(context, "Fighter", huppermage);
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });

            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(
                context,
                new AdventurerCandidate
                {
                    SpellId = HuppermageRuneProfile.DrainElemental,
                    Target = enemy,
                    IsDamage = true,
                    EstimatedDamage = 40
                }));
        }

        [Fact]
        public void LethalDrainRemainsAllowedEvenWhenABetterCombinationExists()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            var enemy = CreateActor(20, 1000, 8);
            AddRune(enemy, HuppermageRuneProfile.RuneAir);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);
            SetContextProperty(context, "Fighter", huppermage);
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            context.AnalysisCache.GetSpellFacts(() => new List<AdventurerSpellFacts>
            {
                new AdventurerSpellFacts(
                    13718,
                    null,
                    CreateDamageSemantic(13718, 2, ElementType.Fire, 60))
            });

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                context,
                new AdventurerCandidate
                {
                    SpellId = HuppermageRuneProfile.DrainElemental,
                    Target = enemy,
                    IsDamage = true,
                    EstimatedDamage = 20
                }));
        }

        [Fact]
        public void AdvisorProposesLethalDrainBeforeAHigherValueCombination()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            var enemy = CreateActor(20, 1000, 8);
            huppermage.Team = new FightPopulationTeam(TeamEnum.TEAM_CHALLENGER, new Cell[0]);
            enemy.Team = new FightPopulationTeam(TeamEnum.TEAM_DEFENDER, new Cell[0]);
            AddRune(enemy, HuppermageRuneProfile.RuneAir);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);
            SetContextProperty(context, "Fighter", huppermage);
            SetContextProperty(context, "Allies", new List<FightActor> { huppermage });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var actions = new AdventurerActions(
                context,
                new[] { HuppermageRuneProfile.DrainElemental, 13718 },
                new[] { HuppermageRuneProfile.DrainElemental, 13718 },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(
                        HuppermageRuneProfile.DrainElemental,
                        null,
                        CreateDamageSemantic(
                            HuppermageRuneProfile.DrainElemental,
                            2,
                            ElementType.Air,
                            20)),
                    new AdventurerSpellFacts(
                        13718,
                        null,
                        CreateDamageSemantic(13718, 2, ElementType.Fire, 60))
                });

            using (actions.BeginIntentCollection())
            {
                Assert.True(new HuppermageRuneAdvisor().TryContribute(context, actions));
            }

            Assert.Equal(
                HuppermageRuneProfile.DrainElemental,
                Assert.Single(actions.ProposedCandidates).SpellId);
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, AdventurerElement.Water, 6419, 50)]
        [InlineData(AdventurerElement.Fire, AdventurerElement.Air, 6420, 3)]
        [InlineData(AdventurerElement.Water, AdventurerElement.Earth, 6421, 2)]
        [InlineData(AdventurerElement.Earth, AdventurerElement.Air, 6422, 3)]
        [InlineData(AdventurerElement.Water, AdventurerElement.Air, 6423, 25)]
        [InlineData(AdventurerElement.Fire, AdventurerElement.Earth, 6424, 20)]
        public void RunePairsExposeTheirConcreteCombinationEffect(
            AdventurerElement first,
            AdventurerElement second,
            int effectSpellId,
            int magnitude)
        {
            var effect = HuppermageRuneProfile.GetCombinationEffect(first, second);

            Assert.NotNull(effect);
            Assert.Equal(effectSpellId, effect.EffectSpellId);
            Assert.Equal(magnitude, effect.Magnitude);
            Assert.True(HuppermageRuneProfile.EstimatePairEffectValue(
                first,
                second,
                CreateActor(1000, 1000, 8)) > 0d);
        }

        [Theory]
        [InlineData(0, 20, 0, true)]
        [InlineData(30, 30, 0, true)]
        [InlineData(31, 30, 0, false)]
        [InlineData(31, 30, 1, true)]
        public void DrainNeedsNoBetterCombination(
            int combinationValue,
            int drainValue,
            int drainRuneCount,
            bool expected)
        {
            var opportunities = combinationValue > 0
                ? new[]
                {
                    new HuppermageRuneProfile.CombinationOpportunity(
                        null,
                        AdventurerElement.Fire,
                        AdventurerElement.Air,
                        13669,
                        HuppermageRuneProfile.CombinationTiming.CurrentTurn,
                        combinationValue,
                        pairEffectValue: 0d)
                }
                : new HuppermageRuneProfile.CombinationOpportunity[0];

            Assert.Equal(
                expected,
                HuppermageRuneProfile.Decide(
                    opportunities,
                    drainValue,
                    drainIsLethal: false,
                    drainRuneCount: drainRuneCount).UseDrain);
        }

        [Fact]
        public void DrainStrategicValueIncludesStatStealPerRune()
        {
            Assert.Equal(0d, HuppermageRuneProfile.EstimateDrainStrategicValue(0d, 2));
            Assert.Equal(20d, HuppermageRuneProfile.EstimateDrainStrategicValue(20d, 0));
            Assert.Equal(140d, HuppermageRuneProfile.EstimateDrainStrategicValue(20d, 1));
            Assert.Equal(260d, HuppermageRuneProfile.EstimateDrainStrategicValue(20d, 2));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 13718, 13666)]
        [InlineData(AdventurerElement.Water, 13717, 13667)]
        [InlineData(AdventurerElement.Earth, 13725, 13668)]
        [InlineData(AdventurerElement.Air, 13712, 13669)]
        public void CombinationSetupIncludesLowLevelLearnedFallback(
            AdventurerElement element,
            int highLevelSpell,
            int baseSpell)
        {
            Assert.Equal(
                new[] { highLevelSpell, baseSpell },
                HuppermageRuneProfile.GetCombinationSetupSpells(element));
        }

        [Fact]
        public void ConditionalMechanicCandidate_CarriesSemanticAndEstimatedDamage()
        {
            var semantic = new SpellSemantic
            {
                SpellId = HuppermageRuneProfile.DrainElemental,
                ApCost = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 40,
                Max = 40
            });

            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Huppermage, AdventurerElement.Fire),
                new[] { HuppermageRuneProfile.DrainElemental },
                new[] { HuppermageRuneProfile.DrainElemental },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(HuppermageRuneProfile.DrainElemental, null, semantic)
                });

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                new AdventurerCastPlan { SpellId = HuppermageRuneProfile.DrainElemental },
                null,
                "test",
                isDamage: false);

            Assert.Same(semantic, candidate.Semantic);
            Assert.Equal(3, candidate.ApCost);
            Assert.True(candidate.EstimatedDamage > 0);
        }

        [Theory]
        [InlineData(AdventurerElement.Water)]
        [InlineData(AdventurerElement.Earth)]
        [InlineData(AdventurerElement.Air)]
        public void OffElementDamageSetup_IsRejectedBeforeWholeTurnPlanning(
            AdventurerElement dominantElement)
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                dominantElement);
            var candidate = CreateDamageCandidate(
                spellId: 5845,
                element: ElementType.Fire,
                isSetup: true);

            var rejected = new HuppermageAdventurerPolicy()
                .TryRejectCandidate(context, candidate, out var reason);

            Assert.True(rejected);
            Assert.Equal("huppermage off-element damage rejected", reason);
        }

        [Fact]
        public void FireDamageSetup_RemainsEligibleForFireProfile()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Fire);
            var candidate = CreateDamageCandidate(
                spellId: 5845,
                element: ElementType.Fire,
                isSetup: true);

            var rejected = new HuppermageAdventurerPolicy()
                .TryRejectCandidate(context, candidate, out var reason);

            Assert.False(rejected);
            Assert.Null(reason);
        }

        [Fact]
        public void ProvenRuneCombination_KeepsItsOffElementException()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);
            var candidate = CreateDamageCandidate(
                spellId: 13718,
                element: ElementType.Fire,
                isSetup: true);
            candidate.AllowOffDominantElement = true;

            var rejected = new HuppermageAdventurerPolicy()
                .TryRejectCandidate(context, candidate, out var reason);

            Assert.False(rejected);
            Assert.Null(reason);
        }

        [Fact]
        public void HuppermageAir_Level20DominantSpellsIncludeEther()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Air);

            Assert.Contains(
                13669,
                BreedElementPriorityRegistry.GetDominantElementSpells(context));
        }

        [Fact]
        public void EmpreinteTargetsCasterSoPlannerCanRecordRejection()
        {
            var huppermage = CreateActor(1000, 1000, 8);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Huppermage,
                AdventurerElement.Earth);
            SetContextProperty(context, "Fighter", huppermage);

            var policy = new HuppermageAdventurerPolicy();
            var targets = policy.SelectActorTargets(
                context,
                HuppermageRuneProfile.Imprint,
                new SpellSemantic());

            Assert.Same(huppermage, Assert.Single(targets));

            var rejected = policy.TryRejectCandidate(
                context,
                new AdventurerCandidate
                {
                    SpellId = HuppermageRuneProfile.Imprint,
                    Target = huppermage,
                    IsSetup = true
                },
                out var reason);

            Assert.True(rejected);
            Assert.Equal("huppermage imprint requires elemental state", reason);
        }

        [Fact]
        public void EmpreinteRejectsWhenMatchingRuneAlreadyExists()
        {
            var decision = HuppermageRuneProfile.DecideImprint(
                elementalStateTargetCount: 1,
                newRuneTargetCount: 0,
                imprintPlanValue: 100d,
                simpleActionValue: 50d);

            Assert.False(decision.UseImprint);
            Assert.Equal(0d, decision.Score);
            Assert.Equal("huppermage imprint would not create a new rune", decision.RejectionReason);
        }

        [Theory]
        [InlineData(0d, 0d, false, 0d, "huppermage imprint has no proven same-turn rune payoff")]
        [InlineData(90d, 100d, false, 0d, "huppermage imprint is weaker than simple action")]
        [InlineData(120d, 100d, true, 20d, null)]
        public void EmpreinteOnlyWinsWhenConcretePlanBeatsSimpleAction(
            double imprintPlanValue,
            double simpleActionValue,
            bool expectedUse,
            double expectedScore,
            string expectedReason)
        {
            var decision = HuppermageRuneProfile.DecideImprint(
                elementalStateTargetCount: 1,
                newRuneTargetCount: 1,
                imprintPlanValue: imprintPlanValue,
                simpleActionValue: simpleActionValue);

            Assert.Equal(expectedUse, decision.UseImprint);
            Assert.Equal(expectedScore, decision.Score);
            Assert.Equal(expectedReason, decision.RejectionReason);
        }

        private static AdventurerCandidate CreateDamageCandidate(
            int spellId,
            ElementType element,
            bool isSetup)
        {
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = 30,
                Max = 30
            });

            return new AdventurerCandidate
            {
                SpellId = spellId,
                Semantic = semantic,
                IsDamage = true,
                IsSetup = isSetup,
                EstimatedDamage = 30
            };
        }

        private static CompanionActor CreateActor(
            int lifePoints,
            int maxLifePoints,
            int actionPoints)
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
            actor.CompanionSpell = new List<Stump.Server.WorldServer.Game.Spells.Spell>();
            SetActorBuffs(actor, new List<Buff>());
            return actor;
        }

        private static void AddRune(FightActor actor, int stateId)
        {
            var stateBuff = (StateBuff)FormatterServices.GetUninitializedObject(typeof(StateBuff));
            typeof(StateBuff)
                .GetField("<State>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(stateBuff, new SpellState { Id = stateId });
            stateBuff.Delay = 0;
            var buffs = new List<Buff>(actor.GetBuffs()) { stateBuff };
            SetActorBuffs(actor, buffs);
        }

        private static void SetActorBuffs(FightActor actor, List<Buff> buffs)
        {
            typeof(FightActor)
                .GetField("m_buffList", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(actor, buffs);
        }

        private static SpellSemantic CreateDamageSemantic(
            int spellId,
            int apCost,
            ElementType element,
            int damage)
        {
            var semantic = new SpellSemantic
            {
                SpellId = spellId,
                ApCost = apCost,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = damage,
                Max = damage
            });
            return semantic;
        }

        private static void SetContextProperty(AdventurerContext context, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }
    }
}
