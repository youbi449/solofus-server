using System;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class SteamerTurretRegressionTests
    {
        [Fact]
        public void EvolutionCandidate_OnlyGetsTheMeasuredSequencePayoff()
        {
            var evolution = SteamerTurretAdvisor.BuildEvolutionCandidate(
                null,
                new AdventurerCastPlan { SpellId = 3215 },
                null,
                "advisor: reason=evolve turret");
            Assert.False(evolution.MechanicPayoffEvaluated);
            Assert.Equal(0d, evolution.MechanicPayoffScore);
            Assert.Equal(0d, evolution.FollowUpScore);

            SteamerTacticalCandidateAdapter.Apply(
                evolution,
                new SteamerTacticalEvaluation
                {
                    UseMechanic = true,
                    Kind = SteamerTacticalActionKind.Evolution,
                    SpellId = 3215,
                    FollowUpSpellId = 3218,
                    FollowUpApCost = 5,
                    Advantage = 40d,
                    ProjectedValue = 140d,
                    Reason = "evolution sequence beats the simple action"
                });

            Assert.True(evolution.MechanicPayoffEvaluated);
            Assert.Equal(40d, evolution.MechanicPayoffScore);
            Assert.Equal(140d, evolution.FollowUpScore);
            Assert.Equal(3218, evolution.PlannedFollowUpSpellId);
            Assert.Equal(5, evolution.ReservedAp);
            Assert.Equal(AdventurerCandidatePriority.StrategicSetup, evolution.MechanicPriority);
        }

        [Fact]
        public void MeasuredEvolutionDoesNotOverrideSimpleLethalDamage()
        {
            var evolution = new AdventurerCandidate
            {
                SpellId = 3215,
                IsBuff = true,
                IsSetup = true,
                ApCost = 2,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 40d,
                FollowUpScore = 140d
            };
            var lethal = new AdventurerCandidate
            {
                SpellId = 3218,
                IsDamage = true,
                EstimatedDamage = 1000,
                TargetLifePoints = 1000,
                TargetMaxLifePoints = 1000,
                ApCost = 3,
                Priority = AdventurerCandidatePriority.Kill
            };
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Steamer,
                AdventurerElement.Fire);

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.RangedDamage,
                new[] { evolution, lethal });

            Assert.Same(lethal, ranked.First());
        }

        [Fact]
        public void Harpooner_UsesEmbuscadeAsBonusTriggerOnly()
        {
            var source = ReadWorldServerFile("game", "actors", "Fight", "SummonedTurret.cs");
            var fightActor = ReadWorldServerFile("game", "actors", "Fight", "FightActor.cs");
            var harpoonerTurn = source.IndexOf("private void PlayHarpoonerTurn", StringComparison.Ordinal);
            var embuscadeTrigger = source.IndexOf("public static void TriggerHarpoonerEmbuscadeSpecials", StringComparison.Ordinal);
            var normalHarpooner = source.IndexOf("case MonsterIdEnum.HARPONNEUSE:", StringComparison.Ordinal);

            Assert.True(harpoonerTurn >= 0, "Harpooner turn path should exist.");
            Assert.True(embuscadeTrigger > harpoonerTurn, "Embuscade trigger path should follow the Harpooner turn path.");
            var harpoonerTurnBody = source.Substring(harpoonerTurn, embuscadeTrigger - harpoonerTurn);
            Assert.Contains("TryCastHarpoonerNaturalShotsOnEnemies();", harpoonerTurnBody);
            Assert.DoesNotContain("GetHarpoonerDamageSpell()", harpoonerTurnBody);
            Assert.DoesNotContain("SpellStatesEnum.EMBUSCADE_130", harpoonerTurnBody);
            Assert.DoesNotContain("ApplyAdventurerTurretTargetState(target, SpellStatesEnum.EMBUSCADE_130", source);

            Assert.True(normalHarpooner >= 0, "Normal Harpooner path should exist.");
            Assert.Contains("PlayHarpoonerTurn(fight);", source.Substring(normalHarpooner));
            Assert.Contains("TriggerHarpoonerEmbuscadeSpecials(FightActor caster, FightActor target)", source);
            Assert.Contains("caster.Summons", source);
            Assert.Contains("HasState((int)SpellStatesEnum.EVOLUTION_III_135)", source);
            Assert.Contains("target.HasState((int)SpellStatesEnum.EMBUSCADE_130)", source);
            Assert.Contains("TryCastHarpoonerEmbuscadeSpecial(target, caster);", source);
            Assert.Contains("cast.Spell.Id == (int)SpellIdEnum.AMBUSH_3218", fightActor);
            Assert.Contains("SummonedTurret.TriggerHarpoonerEmbuscadeSpecials(this, Fight.GetOneFighter(cast.TargetedCell));", fightActor);
        }

        [Fact]
        public void Harpooner_NaturalShotsTargetEnemiesOnly()
        {
            var source = ReadWorldServerFile("game", "actors", "Fight", "SummonedTurret.cs");
            var naturalShots = source.IndexOf("private bool TryCastHarpoonerNaturalShotsOnEnemies", StringComparison.Ordinal);

            Assert.True(naturalShots >= 0, "Harpooner natural enemy-only path should exist.");
            Assert.Contains("foreach (var target in OpposedTeam.Fighters", source.Substring(naturalShots));
            Assert.Contains("ApFree = true", source.Substring(naturalShots));
            Assert.Contains("SpellCastResult.NOT_ENOUGH_AP", source.Substring(naturalShots));
            Assert.Contains("SpellCastResult.STATE_FORBIDDEN", source.Substring(naturalShots));
            Assert.DoesNotContain("base.OnTurnStarted(fight, this);", source);
        }

        [Fact]
        public void Harpooner_UsesSummonerBestElementForNaturalShots()
        {
            var source = ReadWorldServerFile("game", "actors", "Fight", "SummonedTurret.cs");

            Assert.Contains("ConfigureHarpoonerElement();", source);
            Assert.Contains("var element = ResolveHarpoonerElement(Summoner);", source);
            Assert.Contains("var earth = summoner.Stats[PlayerFields.Strength].TotalSafe;", source);
            Assert.Contains("var water = summoner.Stats[PlayerFields.Chance].TotalSafe;", source);
            Assert.Contains("var air = summoner.Stats[PlayerFields.Agility].TotalSafe;", source);
            Assert.Contains("var fire = summoner.Stats[PlayerFields.Intelligence].TotalSafe;", source);
            Assert.Contains("var best = Math.Max(Math.Max(earth, water), Math.Max(air, fire));", source);
            Assert.Contains("return ElementType.Earth;", source);
            Assert.Contains("return ElementType.Air;", source);
            Assert.Contains("private static readonly int[] s_harpoonerEarthSpells = { 3224, 3227, 3230 };", source);
            Assert.Contains("private static readonly int[] s_harpoonerFireSpells = { 3222, 3225, 3228 };", source);
            Assert.Contains("private static readonly int[] s_harpoonerWaterSpells = { 3223, 3226, 3229 };", source);
            Assert.Contains("private static readonly int[] s_harpoonerAirSpells = { 10082 };", source);
            Assert.Contains("return new Spell(10083, 1);", source);
            Assert.DoesNotContain("ForcedElement", source);
            Assert.DoesNotContain("Spells.Remove(spellId);", source);
        }

        [Fact]
        public void Steamer_RotationPrioritizesTurretSetupAndDelegatesMovement()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "BreedRotationBook.cs");
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SteamerAdventurerPolicy.cs");
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "SteamerTurretAdvisor.cs");
            var brain = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerBrain.cs");
            var actions = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");
            var movementPolicy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerMovementPolicy.cs");

            Assert.Contains("planner.BuildTurnPlan(", rotation);
            Assert.Contains("IsPlannerBudgetExpired", rotation);
            Assert.Contains("proposalsOnly ? (System.Func<bool>)null", rotation);
            Assert.Contains("SelectCellTargets", policy);
            Assert.Contains("ScoreCandidate", policy);
            Assert.Contains("IsSteamerTurret(candidate.SpellId)", policy);
            Assert.Contains("SteamerTacticalEvaluator.Evaluate(tactical)", advisor);
            Assert.Contains("AddTurretPlacementOptions(", advisor);
            Assert.Contains("AddEvolutionOptions(", advisor);
            Assert.Contains("AddEmbuscadeOption(", advisor);
            Assert.Contains("FindBestLegalDirectDamageOpportunity", advisor);
            Assert.Contains("IReplanSafeMechanicAdvisor", advisor);
            Assert.Contains("RememberIntent(runtime.BoardSignature, evaluation)", advisor);
            Assert.DoesNotContain("for (var i = 0; i < 8", advisor);
            Assert.Contains("movementPolicy.ApplyEndTurn(", rotation);
            Assert.Contains("forceActionOpening: !plan.HasActions", rotation);
            Assert.DoesNotContain(
                "ctx.Breed == PlayableBreedEnum.Eliotrope\n                    || ctx.Breed == PlayableBreedEnum.Steamer",
                rotation);
            Assert.DoesNotContain("var steamerMovedAtEnd", rotation);
            Assert.Contains("IsOffDominantElementDamage(entry.SpellId, entry.Semantic)", actions);
            Assert.Contains("DominantElementOffensePolicy.IsOffDominantElementDamage(", movementPolicy);
            Assert.Contains("if (enemy != null && hostileSpell != null)", actions);
            Assert.Contains("IsSteamerTurretSetupSpell(entry.SpellId)", actions);
            Assert.Contains("Context?.Breed == PlayableBreedEnum.Steamer", actions);
            Assert.True(actions.IndexOf("if (enemy != null && hostileSpell != null)", StringComparison.Ordinal)
                < actions.IndexOf("if (ally != null && supportSpell != null)", StringComparison.Ordinal),
                "Movement should prefer an offensive enemy opening before support movement.");
            Assert.DoesNotContain("|| semantic.IsBuff);", actions.Substring(
                actions.IndexOf("private static bool IsMovementHostileSpell", StringComparison.Ordinal),
                actions.IndexOf("private static bool IsMovementSupportSpell", StringComparison.Ordinal)
                    - actions.IndexOf("private static bool IsMovementHostileSpell", StringComparison.Ordinal)));

            Assert.Contains("FindPlacementCell(", advisor);
            Assert.Contains("SelectWoundedAlly(ctx)", advisor);
            Assert.Contains("EVOLUTION_III_135", advisor);
            Assert.Contains("SteamerTurretSnapshot.Snapshot.CanEvolve(entry)", advisor);
            Assert.Contains("ThreatMapBuilder", advisor);
            Assert.Contains("Payoff = payoff(cell)", advisor);
            Assert.Contains("actions.CanCastOnCellFromCurrentCell(", advisor);
            Assert.Contains("SteamerTurretSnapshot.Evolution,", advisor);
            Assert.Contains("CountBlockedAllySightlines(ctx, cell) == 0", advisor);
            Assert.DoesNotContain("TryRepositionForNextTurn", advisor);
            Assert.DoesNotContain("replacement for next turn", advisor);
            Assert.DoesNotContain("TryAspirationKite", advisor);
            Assert.DoesNotContain("TryPushCombo", advisor);

            Assert.DoesNotContain("TryRunNoIdleFallback", brain);
            Assert.DoesNotContain("TryApplySharedMovement", brain);
            Assert.Contains("new AdventurerTurnPlanExecutor()", rotation);
            Assert.Contains("GetEvolutionLevel(turret) < 3", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "SteamerTurretSnapshot.cs"));
            Assert.Contains("IsTactirelle(turret)", ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "SteamerTurretSnapshot.cs"));
        }

        [Fact]
        public void Steamer_UsesAnAtomicAttackPlanBeforeTurretRotation()
        {
            var rotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "BreedRotationBook.cs");
            var steamerRotation = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "SteamerRotationBook.cs");

            Assert.Contains("BuildTurnPlan", rotation);
            Assert.Contains("executor.Execute", rotation);
            Assert.Contains("PlayStandardTurn", steamerRotation);
            Assert.DoesNotContain("TryContribute", steamerRotation);
            Assert.DoesNotContain("TryCast", steamerRotation);
        }

        [Fact]
        public void Steamer_CourantIsScoredAsDamageBeforeItsPullEffect()
        {
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "SteamerAdventurerPolicy.cs");
            var pushStart = policy.IndexOf("PushComboSpells", StringComparison.Ordinal);
            var pushEnd = policy.IndexOf(";", pushStart, StringComparison.Ordinal);

            Assert.True(pushStart >= 0, "Steamer push-combo spell set should exist.");
            Assert.True(pushEnd > pushStart, "Steamer push-combo spell set should be readable.");
            Assert.DoesNotContain("3205", policy.Substring(pushStart, pushEnd - pushStart));
            Assert.Contains("SteamerDamageSpells", policy);
            Assert.Contains("13822", policy.Substring(policy.IndexOf("SteamerDamageSpells", StringComparison.Ordinal)));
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
