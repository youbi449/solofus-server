using System.Collections.Generic;
using System;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SramRotationRulesTests
    {
        [Theory]
        [InlineData(12907)] // Arsenic, base poison
        public void BaseProfilePoison_IsRecognizedByThePolicy(int baseSpellId)
        {
            // Regression guard: the poison list once held only the alternate
            // variants (Toxines 12933, Injection Toxique 12940), which a
            // companion never learns, so IsPoisonSpell was always false and
            // every poison preparation branch was dead.
            Assert.True(SramAdventurerPolicy.IsPoisonSpell(baseSpellId));
        }

        [Theory]
        [InlineData(12933)] // Toxines, alternate variant
        [InlineData(12940)] // Injection Toxique, alternate variant
        public void AlternateVariantPoison_IsNotRequiredByThePolicy(int variantSpellId)
        {
            Assert.False(SramAdventurerPolicy.IsPoisonSpell(variantSpellId));
        }

        [Theory]
        [InlineData(12904)] // Sournoiserie, immediate Fire damage
        [InlineData(12905)] // Fourberie, immediate Fire damage plus intelligence steal
        public void ImmediateFireDamage_IsNotTreatedAsAirPoison(int spellId)
        {
            // inspect-spell: 12904 and 12905 carry Effect_DamageFire with no
            // Effect_CastSpell_1160 payload. Listing 12905 as an Air poison
            // vetoed the only usable Fire route entry, so a Fire Sram cast
            // Sournoiserie alone for the whole fight.
            Assert.False(SramAdventurerPolicy.IsPoisonSpell(spellId));
        }

        [Fact]
        public void FireProfile_PolicyDoesNotVetoFourberieAsPreparationTool()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sram,
                AdventurerElement.Fire);
            var candidate = CreateDamageCandidate(12905, ElementType.Fire);
            var policy = new SramAdventurerPolicy();

            var rejected = policy.TryRejectCandidate(context, candidate, out var reason);

            Assert.False(rejected);
            Assert.Null(reason);
        }

        private static AdventurerCandidate CreateDamageCandidate(
            int spellId,
            ElementType element)
        {
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = 36,
                Max = 40
            });

            return new AdventurerCandidate
            {
                SpellId = spellId,
                Semantic = semantic,
                IsDamage = true,
                EstimatedDamage = 38
            };
        }

        [Fact]
        public void Phase_InvisibleWithMoreThanOneTurnRemaining_Prepares()
        {
            var phase = SramPhaseController.Decide(null, Snapshot(
                round: 1,
                isInvisible: true,
                invisibilityRemainingTurns: 2));

            Assert.Equal(SramCombatPhase.Preparation, phase.Phase);
            Assert.Equal("invisible_preparation", phase.Reason);
        }

        [Fact]
        public void Phase_LastInvisibleTurn_SwitchesToDirect()
        {
            var phase = SramPhaseController.Decide(null, Snapshot(
                round: 1,
                isInvisible: true,
                invisibilityRemainingTurns: 1));

            Assert.Equal(SramCombatPhase.Direct, phase.Phase);
            Assert.Equal("last_invisible_turn", phase.Reason);
        }

        [Fact]
        public void Phase_VisibleWithInvisibilityAvailable_StartsPreparation()
        {
            var phase = SramPhaseController.Decide(null, Snapshot(
                round: 1,
                invisibilityAvailable: true));

            Assert.Equal(SramCombatPhase.Preparation, phase.Phase);
            Assert.Equal("start_invisibility_cycle", phase.Reason);
        }

        [Fact]
        public void Phase_VisibleWithInvisibilityOnCooldown_RemainsDirect()
        {
            var phase = SramPhaseController.Decide(null, Snapshot(
                round: 1,
                invisibilityAvailable: false));

            Assert.Equal(SramCombatPhase.Direct, phase.Phase);
            Assert.Equal("invisibility_cooldown", phase.Reason);
        }

        [Fact]
        public void Phase_DirectLethalBreaksPreparationEarly()
        {
            var phase = SramPhaseController.Decide(null, Snapshot(
                round: 1,
                targetLife: 180,
                directOneTurnDamage: 180,
                directTwoTurnDamage: 360,
                setupTwoTurnDamage: 500));

            Assert.Equal(SramCombatPhase.Direct, phase.Phase);
            Assert.Equal("direct_lethal", phase.Reason);
        }

        [Fact]
        public void Poison_IsOnlyAllowedForAirDuringPreparation()
        {
            Assert.True(SramAdventurerPolicy.IsPoisonAllowed(
                AdventurerElement.Air,
                SramCombatPhase.Preparation));
            Assert.False(SramAdventurerPolicy.IsPoisonAllowed(
                AdventurerElement.Earth,
                SramCombatPhase.Preparation));
            Assert.False(SramAdventurerPolicy.IsPoisonAllowed(
                AdventurerElement.Air,
                SramCombatPhase.Direct));
        }

        [Fact]
        public void PreparationTools_WaitUntilInvisibilityIsActive()
        {
            Assert.False(SramAdventurerPolicy.CanUsePreparationTool(
                SramCombatPhase.Preparation,
                isInvisible: false));
            Assert.True(SramAdventurerPolicy.CanUsePreparationTool(
                SramCombatPhase.Preparation,
                isInvisible: true));
            Assert.False(SramAdventurerPolicy.CanUsePreparationTool(
                SramCombatPhase.Direct,
                isInvisible: true));
        }

        [Fact]
        public void Preparation_DoesNotUseGenericDirectOpportunityBeforeSetup()
        {
            Assert.False(BreedRotationBook.CanProtectDirectOpportunityBeforeSetup(
                PlayableBreedEnum.Sram,
                SramCombatPhase.Preparation));
            Assert.False(BreedRotationBook.CanProtectDirectOpportunityBeforeSetup(
                PlayableBreedEnum.Eniripsa,
                SramCombatPhase.Direct));
            Assert.True(BreedRotationBook.CanProtectDirectOpportunityBeforeSetup(
                PlayableBreedEnum.Iop,
                SramCombatPhase.Direct));
        }

        [Fact]
        public void TriggeredPassive_DoesNotBreakInvisibility()
        {
            Assert.False(FightActor.ShouldBreakInvisibility(
                preservesInvisibility: false,
                isDofusPassive: false,
                isTriggeredByEffect: true));
            Assert.True(FightActor.ShouldBreakInvisibility(
                preservesInvisibility: false,
                isDofusPassive: false,
                isTriggeredByEffect: false));
        }

        [Fact]
        public void TrapPassiveSpells_PreserveInvisibility()
        {
            Assert.True(FightActor.IsSramTrapPassiveSpell(9846));
            Assert.True(FightActor.IsSramTrapPassiveSpell(9847));
            Assert.True(FightActor.IsSramTrapPassiveSpell(10178));
            Assert.True(FightActor.IsSramTrapPassiveSpell(10181));
            Assert.False(FightActor.IsSramTrapPassiveSpell(63));
        }

        [Fact]
        public void AirPoisonSpells_PreserveInvisibility()
        {
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(66));
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(9796));
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(9803));
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(9844));
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(9952));
            Assert.True(FightActor.IsSramInvisiblePoisonSpell(10717));
            Assert.False(FightActor.IsSramInvisiblePoisonSpell(70));
        }

        [Fact]
        public void Preparation_RejectsNonLethalDirectDamageEvenBeforeInvisibilityCast()
        {
            Assert.False(SramPhaseController.AllowsDirectDamage(
                SramCombatPhase.Preparation,
                targetLife: 1000,
                estimatedDamage: 200));
            Assert.True(SramPhaseController.AllowsDirectDamage(
                SramCombatPhase.Preparation,
                targetLife: 200,
                estimatedDamage: 200));
            Assert.True(SramPhaseController.AllowsDirectDamage(
                SramCombatPhase.Direct,
                targetLife: 1000,
                estimatedDamage: 200));
        }

        [Fact]
        public void TrapSetupDamage_UsesTheTriggeredSpellInsteadOfThePlacementSpell()
        {
            var placement = new SpellSemantic();
            placement.Specials.Add(new SpecialEffectSemantic
            {
                Type = SpecialType.Trap,
                TriggerSpellId = 7001,
                TriggerSpellLevel = 2
            });

            var damage = SramPhaseController.ResolveSetupDamage(
                placement,
                (spellId, spellLevel) =>
                    spellId == 7001 && spellLevel == 2 ? 48 : 0);

            Assert.Equal(48, damage);
        }

        [Fact]
        public void TrapSemantic_KeepsTheTriggeredSpellIdAndLevel()
        {
            var semantic = new SpellSemantic();
            var effect = new EffectDice(
                EffectsEnum.Effect_Trap,
                value: 0,
                dicenum: 7001,
                diceface: 2);

            SpellSemanticBuilder.ParseEffect(effect, semantic, depth: 0);

            var trap = Assert.Single(semantic.Specials);
            Assert.Equal(SpecialType.Trap, trap.Type);
            Assert.Equal(7001, trap.TriggerSpellId);
            Assert.Equal(2, trap.TriggerSpellLevel);
        }

        [Fact]
        public void MovementPathCrossingOwnTrapZoneIsRejected()
        {
            var path = new[]
            {
                new Cell(0) { Id = 100 },
                new Cell(0) { Id = 101 },
                new Cell(0) { Id = 102 }
            };

            Assert.True(AdventurerActions.PathCrossesHazard(path, new HashSet<short> { 101 }));
            Assert.False(AdventurerActions.PathCrossesHazard(path, new HashSet<short> { 110 }));
        }

        [Theory]
        [InlineData(0, 2)]
        [InlineData(1, 2)]
        [InlineData(3, 4)]
        public void TrapSafetyRadius_KeepsOneCellOutsideTheTrigger(
            int triggerRadius,
            int expectedSafetyRadius)
        {
            Assert.Equal(expectedSafetyRadius, SramAdventurerPolicy.GetTrapSafetyRadius(triggerRadius));
        }

        [Fact]
        public void ChausseTrappePayoff_GrowsWithTriggeredTrapStacksUpToFive()
        {
            Assert.Equal(0, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(0, 0));
            Assert.Equal(1, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(8, 0));
            Assert.Equal(1, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(0, 1));
            Assert.Equal(2, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(0, 2));
            Assert.Equal(3, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(8, 2));
            Assert.Equal(5, SramAdventurerPolicy.GetEffectiveChausseTrappeStacks(400, 10));
        }

        [Fact]
        public void ChausseTrappePayoff_ReadsTheCasterSpellBoost()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "SramAdventurerPolicy.cs");

            Assert.Contains("GetChausseTrappeBoost", source);
            Assert.Contains("GetChausseTrappeTrapStacks", source);
            Assert.Contains("CountTriggerableOwnedTraps", source);
            Assert.Contains("chausse_trappe_payoff", source);
            Assert.Contains("armed_traps", source);
            Assert.Contains("SpellBuff", source);
            Assert.Contains("BoostedSpell.Id == ChausseTrappe", source);
        }

        [Fact]
        public void AirRoute_DoesNotBypassSemanticTrapAdvisor()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "SramTrapAdvisor.cs");

            Assert.DoesNotContain("ctx.DominantElement == AdventurerElement.Air", source);
            Assert.DoesNotContain("ctx?.DominantElement == AdventurerElement.Air", source);
        }

        [Fact]
        public void VisibleSramChecksDirectDamageBeforeTrapSetup()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "SramTrapAdvisor.cs");

            Assert.Contains("direct_damage_before_trap", source);
            Assert.Contains("HasCurrentCellDirectDamage()", source);
            Assert.Contains("VisibleState != GameActionFightInvisibilityStateEnum.INVISIBLE", source);
        }

        [Fact]
        public void StartingInvisibility_ReplansBeforeAnyTrapOrPoison()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "SramTrapAdvisor.cs")
                .Replace("\r\n", "\n");

            Assert.Contains("ShouldProposeInvisibility(", source);
            Assert.Contains("invisibility_before_trap_setup", source);
            Assert.Contains("invisibility_escape_tackle", source);
            Assert.Contains("CanFollowInvisibilityWithTrap(", source);
            Assert.Contains("ctx.Refresh();\n                return true;", source);
        }

        [Fact]
        public void Preparation_CanRestartInvisibilityAtMeleeRange()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "SramAdventurerPolicy.cs");

            Assert.DoesNotContain("sram keeps pressure instead of hiding in melee", source);
            Assert.Contains("if (candidate.SpellId == Invisibility)", source);
        }

        private static SramPhaseSnapshot Snapshot(
            int round,
            bool isInvisible = false,
            int invisibilityRemainingTurns = 0,
            bool invisibilityAvailable = true,
            int targetLife = 1000,
            int directOneTurnDamage = 0,
            int directTwoTurnDamage = 0,
            int setupTwoTurnDamage = 0)
        {
            return new SramPhaseSnapshot
            {
                Round = round,
                TargetId = 42,
                TargetLife = targetLife,
                IsInvisible = isInvisible,
                InvisibilityRemainingTurns = invisibilityRemainingTurns,
                InvisibilityAvailable = invisibilityAvailable,
                EnemyAdjacent = false,
                HasConcreteSetup = true,
                DirectOneTurnDamage = directOneTurnDamage,
                DirectTwoTurnDamage = directTwoTurnDamage,
                SetupTwoTurnDamage = setupTwoTurnDamage
            };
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
    }
}
