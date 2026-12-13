using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class ForgelanceRotationRulesTests
    {
        [Fact]
        public void FireLancePayoffs_TryFerRougeBeforeMoulinRouge()
        {
            var payoffs = ForgelanceMechanicAdvisor
                .GetLancePayoffs(AdventurerElement.Fire)
                .ToArray();

            // Alternate profile first, then the base-profile loop spells. The
            // alternate-only list was a dead reference: BotCharacter never
            // learns 23756/23755, so Fire could never cash out a live Lance.
            Assert.Equal(new[] { 23756, 23755, 23754, 23747 }, payoffs);
        }

        [Theory]
        [InlineData(23756, false, 0, true)]
        [InlineData(23756, false, 2, true)]
        [InlineData(23756, false, 3, false)]
        [InlineData(23755, true, 6, true)]
        [InlineData(23755, false, 2, false)]
        [InlineData(23755, true, 8, false)]
        public void FireLanceFollowUp_RequiresTheRealZone(
            int spellId,
            bool sameDiagonal,
            int distance,
            bool expected)
        {
            Assert.Equal(
                expected,
                ForgelanceMechanicAdvisor.IsFireLanceFollowUpMeaningful(
                    spellId,
                    sameDiagonal,
                    distance));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 1, false, true)]
        [InlineData(AdventurerElement.Fire, 0, true, true)]
        [InlineData(AdventurerElement.Fire, 0, false, false)]
        [InlineData(AdventurerElement.Air, 1, true, false)]
        public void MuspelRecall_CountsPlantedLances(
            AdventurerElement element,
            int plantedLances,
            bool enemyWithinRecallZone,
            bool expected)
        {
            Assert.Equal(
                expected,
                ForgelanceMechanicAdvisor.ShouldTryMuspelRecall(
                    element,
                    plantedLances,
                    enemyWithinRecallZone));
        }

        [Fact]
        public void ForgelanceMovementPolicy_AllowsRangeOneEarthAlternateToPrepareContact()
        {
            var policy = new ForgelanceAdventurerPolicy();

            Assert.Equal(1, policy.MovementPolicy.PreferredMinDistance);
            Assert.True(policy.MovementPolicy.AllowsEnemyContact);
        }

        [Fact]
        public void BaseFireAir_DirectLanceEstablishersDoNotDependOnAlternatePayoffs()
        {
            Assert.Equal(
                new[] { 23263, 23747 },
                ForgelanceMechanicAdvisor.GetDirectLanceEstablishers(AdventurerElement.Fire).ToArray());
            Assert.Equal(
                new[] { 23734, 23729 },
                ForgelanceMechanicAdvisor.GetDirectLanceEstablishers(AdventurerElement.Air).ToArray());

            // Preserve the alternate Lance-centered route: direct establishers
            // complement it; they do not rewrite the existing payoff ordering.
            Assert.Equal(
                new[] { 23756, 23755, 23754, 23747 },
                ForgelanceMechanicAdvisor.GetLancePayoffs(AdventurerElement.Fire).ToArray());
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 23754)]
        [InlineData(AdventurerElement.Fire, 23747)]
        [InlineData(AdventurerElement.Air, 23741)]
        [InlineData(AdventurerElement.Air, 23729)]
        public void BaseProfileLancePayoff_IsReachableWithoutTheAlternateLoadout(
            AdventurerElement element,
            int baseSpellId)
        {
            // Regression guard: a payoff list made only of alternate variants
            // left the companion unable to cash out its Lance. Every element
            // must keep at least one payoff the base profile actually learns.
            Assert.Contains(baseSpellId, ForgelanceMechanicAdvisor.GetLancePayoffs(element));
        }

        [Fact]
        public void Earth_DirectLanceEstablisherUsesEpieuSismique()
        {
            Assert.Equal(
                new[] { 23720 },
                ForgelanceMechanicAdvisor.GetDirectLanceEstablishers(AdventurerElement.Earth).ToArray());
        }

        [Fact]
        public void MaelstromWithoutEnemyInDamageZone_IsSummonSetupOnly()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 23747,
                IsDamage = true,
                EstimatedDamage = 500
            };

            ForgelanceMechanicAdvisor.ApplyMaelstromObservedPayoff(candidate, 0);

            Assert.True(candidate.IsSummon);
            Assert.True(candidate.IsSetup);
            Assert.True(candidate.RequiresImmediateReplan);
            Assert.False(candidate.IsDamage);
            Assert.Equal(0, candidate.EstimatedDamage);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(24d, candidate.MechanicPayoffScore);
            Assert.Contains("without immediate damage", candidate.MechanicPayoffReason);
            Assert.Null(candidate.ContractOutcome);
        }

        [Fact]
        public void MaelstromWithEnemyInDamageZone_KeepsVerifiedDamagePayoff()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 23747,
                EstimatedDamage = 500
            };

            ForgelanceMechanicAdvisor.ApplyMaelstromObservedPayoff(candidate, 2);

            Assert.True(candidate.IsDamage);
            Assert.Equal(500, candidate.EstimatedDamage);
            Assert.Equal(50d, candidate.MechanicPayoffScore);
            Assert.NotNull(candidate.ContractOutcome);
            Assert.True(candidate.ContractOutcome.HasMeaningfulOutcome);
        }

        [Theory]
        [InlineData(false, true, 0, true)]
        [InlineData(false, true, 1, false)]
        [InlineData(true, true, 0, false)]
        [InlineData(false, false, 0, false)]
        public void Planner_TargetlessDamageRequiresARealEnemyInTheDamageZone(
            bool hasActorTarget,
            bool isDamage,
            int damageZoneEnemyCount,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerPlanner.ShouldRejectTargetlessDamageWithoutEnemy(
                    hasActorTarget,
                    isDamage,
                    damageZoneEnemyCount));
        }

        [Fact]
        public void HolmgangStyleZeroRangeSelfGlyphRiderStaysActorTargeted()
        {
            var semantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF,
                Capabilities = SpellCapability.PlacesGlyph
            };

            Assert.True(AdventurerPlanner.ShouldKeepZeroRangeSelfSpellActorTargeted(
                semantic,
                minRange: 0,
                maxRange: 0));
            Assert.False(AdventurerPlanner.ShouldKeepZeroRangeSelfSpellActorTargeted(
                semantic,
                minRange: 0,
                maxRange: 1));
        }

        [Theory]
        [InlineData(true, true, false, true)]
        [InlineData(true, true, true, false)]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, false, false)]
        public void OccupiedSummonCellIsOnlyRejectedWhenTheSpellActuallyRequiresAFreeCell(
            bool isSummon,
            bool spellRequiresFreeCell,
            bool castCellIsFree,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.ShouldRejectOccupiedSummonCell(
                    isSummon,
                    spellRequiresFreeCell,
                    castCellIsFree));
        }

        [Fact]
        public void Water_DirectLanceEstablishersUseElementalSetupSpells()
        {
            Assert.Equal(
                new[] { 23432, 23392 },
                ForgelanceMechanicAdvisor.GetDirectLanceEstablishers(AdventurerElement.Water).ToArray());
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Forgelance, false, false, false, 23385)]
        [InlineData(PlayableBreedEnum.Forgelance, true, false, false, 0)]
        [InlineData(PlayableBreedEnum.Forgelance, false, true, false, 0)]
        [InlineData(PlayableBreedEnum.Forgelance, false, false, true, 0)]
        [InlineData(PlayableBreedEnum.Cra, false, false, false, 0)]
        public void FightStartBootstrap_UsesCanonicalArmedSpellOnlyWhenForgelanceHasNoLanceState(
            PlayableBreedEnum breed,
            bool hasArmed,
            bool hasDisarmed,
            bool hasAlternateArmed,
            int expectedSpellId)
        {
            Assert.Equal(
                expectedSpellId,
                CompanionActor.ResolveAdventurerFightStartSpellId(
                    breed,
                    hasArmed,
                    hasDisarmed,
                    hasAlternateArmed));
        }

        [Theory]
        [InlineData(24729, true, false, 23286)]
        [InlineData(24734, true, false, 23286)]
        [InlineData(25449, true, false, 23286)]
        [InlineData(24297, false, true, 23385)]
        [InlineData(24349, false, true, 23385)]
        [InlineData(24729, false, true, 0)]
        [InlineData(24297, true, false, 0)]
        [InlineData(13000, true, false, 0)]
        public void Effect666_ResolvesCanonicalWaterLanceStateTransitions(
            int resourceSpellId,
            bool isArmed,
            bool isDisarmed,
            int expectedStateSpellId)
        {
            Assert.Equal(
                expectedStateSpellId,
                OsamodasSummonCharges.ResolveForgelanceStateSpell(
                    resourceSpellId,
                    isArmed,
                    isDisarmed));
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, true)]
        [InlineData(true, true, false)]
        public void OffElementFallback_IsRejectedOnlyWhileDominantDamageIsReallyLegal(
            bool isLethal,
            bool dominantLegalThisTurn,
            bool expectedVeto)
        {
            Assert.Equal(
                expectedVeto,
                ForgelanceAdventurerPolicy.ShouldVetoNonLethalOffElement(
                    isLethal,
                    dominantLegalThisTurn));
        }

        [Fact]
        public void ParadeTargetsCasterAndIsAcceptedOnlyForImmediateMeleePressure()
        {
            var caster = CreateActor(10, 4, 4);
            var enemy = CreateActor(20, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Forgelance,
                AdventurerElement.Earth);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });

            var policy = new ForgelanceAdventurerPolicy();
            var targets = policy.SelectActorTargets(
                context,
                ForgelanceAdventurerPolicy.Parade,
                new SpellSemantic()).ToArray();

            Assert.Same(caster, Assert.Single(targets));

            var candidate = new AdventurerCandidate
            {
                SpellId = ForgelanceAdventurerPolicy.Parade,
                Target = caster,
                CastCell = caster.Cell
            };
            Assert.False(policy.TryRejectCandidate(context, candidate, out var closeReason));
            Assert.Null(closeReason);

            SetActorPosition(enemy, 12, 10);
            Assert.True(policy.TryRejectCandidate(context, candidate, out var farReason));
            Assert.Equal("parade reserved for immediate melee pressure", farReason);
        }

        [Fact]
        public void ParadeMechanicalCandidateCarriesProvenDefensiveOutcome()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = ForgelanceAdventurerPolicy.Parade
            };

            ForgelanceMechanicAdvisor.ApplyParadeDefensivePayoff(candidate);

            Assert.True(candidate.IsBuff);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.True(candidate.MechanicPayoffScore > 0d);
            Assert.Equal(AdventurerCandidatePriority.StrongImmediate, candidate.MechanicPriority);
            Assert.NotNull(candidate.ContractOutcome);
            Assert.True(candidate.ContractOutcome.HasMeaningfulOutcome);
            Assert.Contains("self defense verified", candidate.ContractOutcome.Reason);
        }

        private static CompanionActor CreateActor(int id, int x, int y)
        {
            var actor = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            actor.FighterId = id;
            actor.CompanionStats = new StatsFields(actor);
            actor.CompanionStats.Fields.Add(
                PlayerFields.Vitality,
                new StatsData(actor, PlayerFields.Vitality, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.Health,
                new StatsHealth(actor, 1000, 0));
            SetActorPosition(actor, x, y);
            return actor;
        }

        private static void SetActorPosition(CompanionActor actor, int x, int y)
        {
            typeof(CompanionActor)
                .GetProperty("Position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(
                    actor,
                    new ObjectPosition(null, new Cell(9) { Id = new MapPoint(x, y).CellId }),
                    null);
        }

        private static void SetContextProperty(AdventurerContext context, string property, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }
    }
}
