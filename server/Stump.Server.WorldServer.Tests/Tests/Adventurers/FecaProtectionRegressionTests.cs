using System;
using System.IO;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class FecaProtectionRegressionTests
    {
        [Fact]
        public void Rempart_PreparesItsProtectionPositionBeforeGenericAttackMovement()
        {
            var planner = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerPlanner.cs");
            var actions = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerActions.cs");

            var protectionBlock = planner.IndexOf("ApplyPlannedPosition(ctx, actions, candidate)", StringComparison.Ordinal);
            var legalityCheck = planner.IndexOf("RejectInvalid(ctx, actions, candidate, breedPolicy)", protectionBlock, StringComparison.Ordinal);

            Assert.True(protectionBlock >= 0, "Feca protection positioning should be explicit.");
            Assert.True(legalityCheck > protectionBlock, "The complete plan must include Feca protection positioning before validation.");
            Assert.Contains("FindSelfCenteredProtectionPlan(candidate.SpellId)", planner);
            Assert.Contains("currentAllyCount = CountAlliesInSpellZone", actions);
            Assert.Contains("OrderByDescending(choice => choice.AllyCount)", actions);
            Assert.Contains("hold_position cell={Fighter.Cell.Id} allies={CountAlliesInSpellZone", actions);
        }

        [Fact]
        public void BastionUsesEmergencyHealthButFecaShieldCanAnticipateCloseBurst()
        {
            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");
            var advisor = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "FecaGlyphAdvisor.cs");
            Assert.Contains("EmergencyProtectionLifeThreshold = 0.60d", policy);
            Assert.Contains("IsEmergencyProtectionSpell(spellId)", policy);
            Assert.Contains("LifeRatio(ally) <= EmergencyProtectionLifeThreshold", advisor);
            Assert.Contains("LifeRatio(ctx.Fighter) <= EmergencyProtectionLifeThreshold", advisor);
            Assert.Contains("HasImminentMeleeThreat(ctx, ctx.Fighter)", advisor);
            Assert.Contains("shield anticipate close enemy burst", advisor);
            Assert.Contains("Math.Max(8, enemy.MP)", advisor);
            Assert.Contains("TryCastSelfBuff(FecaShield", advisor);
            Assert.Contains("Math.Max(8, enemy.MP)", policy);
            Assert.Contains("var enemyCanAct = IsThreatened(ctx, ally)", policy);
        }

        [Fact]
        public void FecaShieldAdvisorPaths_RequireTheBaseVariantToBeLearned()
        {
            var advisor = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "FecaGlyphAdvisor.cs");

            var firstGuard = advisor.IndexOf("actions.IsSpellKnown(FecaShield)", StringComparison.Ordinal);
            var secondGuard = advisor.IndexOf(
                "actions.IsSpellKnown(FecaShield)",
                firstGuard + 1,
                StringComparison.Ordinal);

            Assert.True(firstGuard >= 0, "Emergency Bouclier Féca must check the equipped variant.");
            Assert.True(secondGuard > firstGuard, "Anticipated Bouclier Féca must check the equipped variant.");
        }

        [Fact]
        public void CarriedFecaThrowsBeforeDeployingAProtectionSummon()
        {
            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");

            Assert.Contains("ctx.Fighter.IsCarried()", policy);
            Assert.Contains("carried Feca must throw before deploying a protection summon", policy);
        }

        [Fact]
        public void FecaRejectsAreaDamageThatLeavesTheCasterInsideItsOwnZone()
        {
            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");
            var actions = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerActions.cs");

            Assert.Contains("AreaDamageSelfRiskSpells", policy);
            Assert.Contains("Feca area damage would leave the caster in its own zone", policy);
            Assert.Contains("WouldDamageZoneHitCell", actions);
            Assert.Contains("Fight.GetOneFighter(cell) can return the owned summon", actions);
        }

        [Fact]
        public void Rempart_IsCastOnCooldownWhenEnemiesAreCloseAndAlliesAreInZone()
        {
            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");
            var planner = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerPlanner.cs");

            Assert.Contains("if (spellId == Rempart)", policy);
            Assert.Contains("RempartPayoff(ctx) > 0d", policy);
            Assert.Contains("rempart needs close enemies and allies in zone", policy);
            Assert.Contains("return 560d + RempartPayoff(ctx);", policy);
            Assert.Contains("nearestEnemy > 3", policy);
            Assert.Contains("ManhattanDistanceTo(origin) <= 3", policy);
            Assert.Contains("ctx.Breed == PlayableBreedEnum.Feca && candidate.SpellId == 6", planner);
        }

        [Fact]
        public void ElementalGlyphs_PrioritizeEnemyDamageOverAllyRisk()
        {
            var advisor = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "FecaGlyphAdvisor.cs");
            var actions = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerActions.cs");

            Assert.Contains("TriggeredGlyphTargetsEnemiesOnly(spellId)", advisor);
            Assert.Contains("FireGlyphs.Contains(spellId)", advisor);
            Assert.Contains("WaterGlyphs.Contains(spellId)", advisor);
            Assert.Contains("EarthGlyphs.Contains(spellId)", advisor);
            Assert.DoesNotContain("AirGlyphs.Contains(spellId)", advisor);
            Assert.Contains("actions.WouldHitAlly(spellId, cell)", advisor);
            Assert.Contains("AcceptsGlyphAllyRisk", advisor);
            Assert.Contains("enemyPayoff >= 2d", advisor);
            Assert.Contains("spellId == FulminantGlyph", advisor);
            Assert.Contains("AdventurerMechanicExecution.TryExecuteSpell", advisor);
            Assert.Contains("9526  // Glyphe Fulminant", actions);

            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");
            Assert.Contains("enemyPayoff >= 2d", policy);
            Assert.Contains("return 760d + enemyPayoff * 90d", policy);
        }

        [Theory]
        [InlineData(true, 1d, 4d, true)]
        [InlineData(false, 2d, 1d, true)]
        [InlineData(false, 1d, 1d, false)]
        public void GlyphAllyRisk_PrioritizesElementalDamageAndSeveralEnemies(
            bool targetsEnemiesOnly,
            double enemyPayoff,
            double allyRisk,
            bool expected)
        {
            Assert.Equal(
                expected,
                FecaGlyphAdvisor.AcceptsGlyphAllyRisk(enemyPayoff, allyRisk, targetsEnemiesOnly));
        }

        [Fact]
        public void TeleglyphRequiresSeveralEnemiesAndAFreeGlyphCell()
        {
            var advisor = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Mechanics",
                "FecaGlyphAdvisor.cs");

            Assert.Contains("entry.EnemyCount >= 2", advisor);
            Assert.Contains("entry.CanBeForced", advisor);
            Assert.Contains("FecaGlyphAdvisor : IReplanSafeMechanicAdvisor", advisor);
            Assert.Contains("IWholeTurnMechanicAdvisor", advisor);
            Assert.Contains("ShouldUseWholeTurnProposal", advisor);
            Assert.Contains("ctx.Fighter.Fight.IsCellFree(cell)", advisor);
            Assert.Contains("FindCastPlanOnCell(Teleglyph, cell)", advisor);
            Assert.Contains("feca teleglyph into glyph", advisor);
            Assert.Contains("candidate.RequiresImmediateReplan = true", advisor);
            Assert.Contains("candidate.MechanicPayoffScore = glyph.EnemyCount * 100d", advisor);

            var actions = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "AdventurerActions.cs");
            var policy = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Policies",
                "FecaAdventurerPolicy.cs");

            Assert.Contains("IsFecaTeleglyphTarget", actions);
            Assert.Contains("glyph.CanBeForced", actions);
            Assert.Contains("!IsFecaTeleglyphTarget(spellId, targetCell)", actions);
            Assert.Contains("!IsFecaTeleglyphTarget(spellId, cell)", actions);
            Assert.Contains("bypassed.Add(SpellCastResult.CELL_NOT_FREE)", actions);
            Assert.Contains("candidate.SpellId == Teleglyph", policy);
            Assert.Contains("HasTeleglyphPayoff(ctx, candidate.CastCell)", policy);
            Assert.Contains("TeleglyphEnemyCount(ctx, candidate.CastCell)", policy);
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
