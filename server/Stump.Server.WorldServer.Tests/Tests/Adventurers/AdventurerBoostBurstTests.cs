using System;
using System.IO;
using System.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Boost/anti-spam regression suite for the Adventurer self-buff work:
    /// anti-spam vetos (point 2), awakened two-turn evaluations (point 3),
    /// the generic burst gate (point 1) and defensive scoring (point 4).
    /// Pure decision helpers are tested directly; runtime wiring is pinned by
    /// source assertions, following the existing repo test style.
    /// </summary>
    public sealed class AdventurerBoostBurstTests
    {
        // ────────────────────────────────────────────────────────────────
        // Point 2 — anti-spam self-buffs
        // ────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(12737, true, 0.70d, true, "sacrieur mutilation is already active")]
        [InlineData(12743, true, 0.70d, true, "sacrieur berserk is already active")]
        [InlineData(12737, true, 0.30d, false, "sacrieur critical life forbids self-damage setup")]
        [InlineData(12743, true, 0.30d, false, "sacrieur critical life forbids self-damage setup")]
        [InlineData(12737, false, 0.70d, false, null)]
        [InlineData(12743, false, 0.70d, false, null)]
        [InlineData(12734, false, 0.70d, true, null)]
        public void SacrieurSelfDamageBoostsRespectCriticalLifeAndActiveBuff(
            int spellId,
            bool isSelfDamageBoostSpellId,
            double lifeRatio,
            bool hasSelfBuff,
            string expectedReason)
        {
            var rejected = SacrieurAdventurerPolicy.RejectSelfDamageBoost(
                spellId,
                lifeRatio,
                hasSelfBuff,
                out var reason);

            Assert.Equal(isSelfDamageBoostSpellId, rejected);
            Assert.Equal(expectedReason, reason);
        }

        [Fact]
        public void SacrieurPolicyWiresTheSelfDamageBoostVeto()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SacrieurAdventurerPolicy.cs");

            Assert.Contains("RejectSelfDamageBoost(", source);
            Assert.Contains("HasSelfBuff(ctx, candidate.SpellId)", source);
        }

        [Fact]
        public void OsamodasMotivatingShotVetoesAnAlreadyActiveSummonBuff()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");

            Assert.Contains("osamodas motivating shot is already active", source);
            Assert.Contains("HasSpellBuff(ctx, candidate.Target, MotivatingShot)", source);
        }

        [Fact]
        public void SadidaPuissanceSylvestreVetoesAnAlreadyActiveTreeBuff()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SadidaAdventurerPolicy.cs");

            Assert.Contains("puissance sylvestre is already active on this tree", source);
            Assert.Contains("HasSpellBuff(ctx, candidate.Target, 13530)", source);
        }

        [Fact]
        public void OuginakApaisementDoesNotRecastWhileItsBuffIsLive()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "OuginakAdventurerController.cs");

            Assert.Contains("HasBuffFromSpell(ctx.Fighter, Apaisement)", source);
            Assert.Contains("ouginak survival below 35 percent", source);
        }

        // ────────────────────────────────────────────────────────────────
        // Point 3a — Sram invisibility cycle becomes a value decision
        // ────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(0, 0, "start_invisibility_cycle")]      // unknown kit → legacy cycle
        [InlineData(500, 0, "start_invisibility_cycle")]    // setup 2T beats direct 2T
        [InlineData(150, 200, "setup_not_worth_two_direct_turns")] // setup weaker
        [InlineData(400, 200, "start_invisibility_cycle")]  // equality keeps the cycle
        public void SramInvisibilityCycleRequiresSetupValueToJustifyIt(
            int setupTwoTurnDamage,
            int directTwoTurnDamage,
            string expectedReason)
        {
            var phase = SramPhaseController.Decide(
                new SramPhaseState(),
                Snapshot(setupTwoTurnDamage, directTwoTurnDamage));

            Assert.Equal(expectedReason, phase.Reason);
        }

        [Fact]
        public void SramDirectLethalStillBreaksPreparationBeforeValueCheck()
        {
            var snapshot = Snapshot(setupTwoTurnDamage: 5000, directTwoTurnDamage: 0);
            snapshot.TargetLife = 180;
            snapshot.DirectOneTurnDamage = 180;

            var phase = SramPhaseController.Decide(new SramPhaseState(), snapshot);

            Assert.Equal("direct_lethal", phase.Reason);
        }

        [Fact]
        public void SramSetupTwoTurnDamageIsNowFedByTheEstimator()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SramPhaseController.cs");

            Assert.Contains("SetupTwoTurnDamage = EstimateBestSetupTwoTurn(ctx, actions, target)", source);
            Assert.DoesNotContain("SetupTwoTurnDamage = 0", source);
        }

        // ────────────────────────────────────────────────────────────────
        // Point 3b — Huppermage Imprint awakens
        // ────────────────────────────────────────────────────────────────

        [Fact]
        public void HuppermageImprintPassesARealPlanValueInsteadOfHardZero()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "HuppermageAdventurerPolicy.cs");

            Assert.DoesNotContain("imprintPlanValue: 0d", source);
            Assert.Contains("EstimateImprintPlanValue", source);
            Assert.Contains("EstimateSimpleActionValue", source);
        }

        [Fact]
        public void HuppermageImprintCannotSpamWithinTheSameRound()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "HuppermageAdventurerPolicy.cs");

            Assert.Contains("HasCastImprintThisRound", source);
            Assert.Contains("huppermage imprint already cast this round", source);
        }

        // ────────────────────────────────────────────────────────────────
        // Point 1 — generic burst gate for self damage boosts
        // ────────────────────────────────────────────────────────────────

        [Fact]
        public void GenericBurstGateKeepsProvenBreedsOutsideItsScope()
        {
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Cra));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Sram));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Xelor));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Enutrof));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Ouginak));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Eniripsa));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Feca));
            Assert.False(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Huppermage));

            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Iop));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Ecaflip));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Pandawa));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Zobal));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Sacrieur));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Steamer));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Sadida));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Osamodas));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Roublard));
            Assert.True(InvokeBreedHasProvenBoostModule(PlayableBreedEnum.Eliotrope));
        }

        [Fact]
        public void GenericBurstGateRejectsUnprovenSelfDamageBoosts()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("self boost has no proven burst advantage", source);
            Assert.Contains("BoostBeatsSimpleHit(ctx, actions, candidate)", source);
            Assert.Contains("BreedHasProvenBoostModule(ctx.Breed)", source);
        }

        // ────────────────────────────────────────────────────────────────
        // Point 4 — defensive self-buff scoring for Xelor / Enutrof / Osamodas
        // ────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(false, false, false, false)]
        [InlineData(true, false, false, true)]
        [InlineData(false, true, false, true)]
        [InlineData(true, true, false, true)]
        [InlineData(true, true, true, false)]
        public void XelorSelfDefenseNeedsThreatOrLowHealthAndNoShieldYet(
            bool hasThreat,
            bool lifeRatioAtOrBelowGuard,
            bool hasShieldAlready,
            bool expected)
        {
            Assert.Equal(expected, XelorAdventurerPolicy.ShouldUseSelfDefense(
                hasThreat, lifeRatioAtOrBelowGuard, hasShieldAlready));
        }

        [Fact]
        public void XelorSelfDefenseWiringIsPresent()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "XelorAdventurerPolicy.cs");

            Assert.Contains("xelor self-defense has no threat or missing health payoff", source);
            Assert.Contains("IsSelfDefenseSpell(candidate)", source);
        }

        [Fact]
        public void EnutrofDefensiveSpellsGetPressureAwareScoring()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EnutrofAdventurerPolicy.cs");

            Assert.Contains("ScoreDefensiveSpell", source);
            Assert.Contains("SpellCapability.BuffsShield", source);
        }

        [Fact]
        public void OsamodasCompanionHealScoresInsteadOfIgnoringSupport()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");

            Assert.Contains("ScoreCompanionHeal", source);
        }

        // ────────────────────────────────────────────────────────────────
        // Point 5 — deferred buff credit in the common turn planner
        // ────────────────────────────────────────────────────────────────

        [Fact]
        public void DeferredBuffsEarnTacticalCreditAndKillsStayAuthoritative()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerTurnPlanner.cs");

            Assert.Contains("DeferredBuffCredit(candidate)", source);
            Assert.Contains("A verified kill outranks everything but an emergency save", source);
        }

        // ────────────────────────────────────────────────────────────────
        // helpers
        // ────────────────────────────────────────────────────────────────

        private static bool InvokeBreedHasProvenBoostModule(PlayableBreedEnum breed)
        {
            var method = typeof(AdventurerPlanner).GetMethod(
                "BreedHasProvenBoostModule",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            return (bool)method.Invoke(null, new object[] { breed });
        }

        private static SramPhaseSnapshot Snapshot(
            int setupTwoTurnDamage,
            int directTwoTurnDamage)
        {
            return new SramPhaseSnapshot
            {
                Round = 1,
                TargetId = 42,
                TargetLife = 1000,
                IsInvisible = false,
                InvisibilityRemainingTurns = 0,
                InvisibilityAvailable = true,
                EnemyAdjacent = false,
                HasConcreteSetup = true,
                DirectOneTurnDamage = directTwoTurnDamage / 2,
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
