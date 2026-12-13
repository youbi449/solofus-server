using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTurnSimulationTests
    {
        [Fact]
        public void RankCandidates_AirCraRejectsWaterChargedShotWhenAirDamageIsReachable()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Cra,
                AdventurerElement.Air);
            var airDamage = DamageCandidate(161, 1, 100, 55, 1d);
            airDamage.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Air,
                Min = 55,
                Max = 55
            });
            var waterChargedShot = DamageCandidate(167, 1, 500, 120, 1d);
            waterChargedShot.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 120,
                Max = 120
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.RangedDamage,
                new[] { airDamage, waterChargedShot });

            Assert.Contains(ranked, candidate => candidate.SpellId == 161);
            Assert.DoesNotContain(ranked, candidate => candidate.SpellId == 167);
        }

        [Fact]
        public void RankCandidates_UsesOffElementDamageOnlyWhenNoDominantHitExists()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Sadida,
                AdventurerElement.Fire);
            var airDamage = DamageCandidate(99001, 1, 1000, 100, 1d);
            airDamage.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Air,
                Min = 100,
                Max = 100
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.DamageDealer,
                new[] { airDamage });

            Assert.Contains(airDamage, ranked);
            Assert.True(airDamage.AllowOffDominantElement);
            Assert.Contains("last-resort", airDamage.Reason);
        }

        [Fact]
        public void RankCandidates_WaterEniripsaRejectsFireHybridOutsideEmergencyWhenWaterDamageIsReachable()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Water);
            var waterDamage = DamageCandidate(125, 1, 500, 40, 1d);
            waterDamage.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 40,
                Max = 40
            });
            var fireHybrid = new AdventurerCandidate
            {
                SpellId = 130,
                TargetId = 2,
                TargetLifePoints = 150,
                TargetMaxLifePoints = 300,
                EstimatedHeal = 150,
                ApCost = 3,
                IsHeal = true,
                Semantic = new SpellSemantic { MaxCastPerTurn = 2 }
            };
            fireHybrid.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 30,
                Max = 30
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.Healer,
                new[] { fireHybrid, waterDamage });

            Assert.Contains(ranked, candidate => candidate.SpellId == 125);
            Assert.DoesNotContain(ranked, candidate => candidate.SpellId == 130);
        }

        [Fact]
        public void RankCandidates_WaterEniripsaRejectsFireHybridEvenForEmergencyHealing()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Water);
            var waterDamage = DamageCandidate(125, 1, 500, 40, 1d);
            waterDamage.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 40,
                Max = 40
            });
            var emergencyHeal = new AdventurerCandidate
            {
                SpellId = 130,
                TargetId = 2,
                TargetLifePoints = 1,
                TargetMaxLifePoints = 300,
                EstimatedHeal = 150,
                ApCost = 3,
                IsHeal = true,
                Semantic = new SpellSemantic { MaxCastPerTurn = 2 }
            };
            emergencyHeal.Semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 30,
                Max = 30
            });

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.Healer,
                new[] { emergencyHeal, waterDamage });

            Assert.DoesNotContain(ranked, candidate => candidate.SpellId == 130);
        }

        [Fact]
        public void BuildPlan_HuppermageChoosesTheBestExpectedDamagePlanWithoutFixedElementPriority()
        {
            var fire = DamageCandidate(
                spellId: 5829,
                targetId: 1,
                targetLife: 500,
                damage: 40,
                score: 1000d);
            fire.Semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Fire, Min = 40, Max = 40 });

            var air = DamageCandidate(
                spellId: 5843,
                targetId: 1,
                targetLife: 500,
                damage: 80,
                score: 1d);
            air.Semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Air, Min = 80, Max = 80 });

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { fire, air },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 5843, 5843 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_FecaFireChoosesTheBestCompletePlanInsteadOfTheElementName()
        {
            var naturalAttack = DamageCandidate(3, 1, 500, 55, 1d);
            naturalAttack.Semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Fire, Min = 55, Max = 55 });

            var waterBubble = DamageCandidate(19, 1, 500, 100, 1d);
            waterBubble.Semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Water, Min = 100, Max = 100 });

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { naturalAttack, waterBubble },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(19, plan.Actions.Single().SpellId);
        }

        [Fact]
        public void BuildPlan_AddsUsefulDamageFromEveryLivingAreaTarget()
        {
            var area = DamageCandidate(200, 1, 100, 100, 1d);
            area.Semantic.MaxCastPerTurn = 1;
            area.AffectedTargets = new[]
            {
                new AdventurerSimulatedTarget(1, 100, 100, 100),
                new AdventurerSimulatedTarget(2, 100, 100, 80)
            };
            area.AreaDamageEnemyCount = 2;

            var single = DamageCandidate(201, 3, 100, 100, 30d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { area, single },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(200, plan.Actions.Single().SpellId);
            Assert.Equal(180d, plan.EstimatedDamage);
        }

        [Fact]
        public void BuildPlan_UsesDangerousTargetEliminationAsASecondaryTieBreaker()
        {
            var safeTarget = DamageCandidate(201, 1, 100, 100, 50d);
            var dangerousTarget = DamageCandidate(202, 2, 100, 100, 50d);
            dangerousTarget.TargetAP = 10;
            dangerousTarget.TargetMP = 5;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { safeTarget, dangerousTarget },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(202, plan.Actions.Single().SpellId);
        }

        [Fact]
        public void BuildPlan_UsesUsefulTacticalEffectsWhenDamageIsEqual()
        {
            var plainDamage = DamageCandidate(301, 1, 100, 100, 50d);
            var controlDamage = DamageCandidate(302, 2, 100, 100, 50d);
            controlDamage.IsControl = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { plainDamage, controlDamage },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(302, plan.Actions.Single().SpellId);
        }

        [Fact]
        public void BuildPlan_PrefersThePlanThatKeepsActionPointsWhenDamageIsEqual()
        {
            var expensive = DamageCandidate(401, 1, 100, 100, 50d);
            expensive.ApCost = 3;
            var cheap = DamageCandidate(402, 2, 100, 100, 50d);
            cheap.ApCost = 2;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { expensive, cheap },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(402, plan.Actions.Single().SpellId);
        }

        [Fact]
        public void BuildPlan_KeepsRoublardBombWallSetupAheadOfRawDamage()
        {
            var bombWall = new AdventurerCandidate
            {
                SpellId = 2801,
                ApCost = 3,
                Score = 1d,
                Priority = AdventurerCandidatePriority.BombWall,
                IsSetup = true,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 700d,
                MechanicPayoffReason = "bomb wall creates a follow-up",
                FollowUpScore = 60d,
                Semantic = new SpellSemantic { MaxCastPerTurn = 1 }
            };
            var rawDamage = DamageCandidate(403, 1, 500, 300, 1000d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { rawDamage, bombWall },
                availableAp: 3,
                availableMp: 0);

            Assert.Equal(2801, plan.Actions.Single().SpellId);
        }

        [Fact]
        public void BuildPlan_SwitchesTargetAfterTheFirstAttackKills()
        {
            var lethal = DamageCandidate(
                spellId: 10,
                targetId: 1,
                targetLife: 100,
                damage: 100,
                score: 180d);
            var secondEnemy = DamageCandidate(
                spellId: 20,
                targetId: 2,
                targetLife: 500,
                damage: 70,
                score: 90d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { lethal, secondEnemy },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 10, 20 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_DoesNotCountHealingAlreadyRestoredByAnEarlierCast()
        {
            var heal = new AdventurerCandidate
            {
                SpellId = 30,
                TargetId = 3,
                TargetLifePoints = 50,
                TargetMaxLifePoints = 150,
                EstimatedHeal = 100,
                ApCost = 3,
                Score = 160d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsHeal = true,
                Semantic = new SpellSemantic { MaxCastPerTurn = 2 }
            };
            var damage = DamageCandidate(
                spellId: 40,
                targetId: 4,
                targetLife: 500,
                damage: 60,
                score: 90d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { heal, damage },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 30, 40 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_AppliesSelfDamageBuffBeforeScoringLaterAttacks()
        {
            var buffSemantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF
            };
            buffSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.DamagePercent,
                Value = 100,
                Duration = 2,
                IsPercent = true
            });
            var buff = new AdventurerCandidate
            {
                SpellId = 50,
                ApCost = 3,
                Score = 20d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsBuff = true,
                IsSetup = true,
                TargetsCaster = true,
                Semantic = buffSemantic
            };
            var attack = DamageCandidate(
                spellId: 60,
                targetId: 5,
                targetLife: 500,
                damage: 100,
                score: 100d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { buff, attack },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 50, 60 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_SpendsActionPointsGrantedByAnEarlierSelfBuff()
        {
            var apBuffSemantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF
            };
            apBuffSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.ActionPoints,
                Value = 2,
                Duration = 2
            });
            var apBuff = new AdventurerCandidate
            {
                SpellId = 70,
                ApCost = 2,
                Score = 80d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsBuff = true,
                IsSetup = true,
                TargetsCaster = true,
                Semantic = apBuffSemantic
            };
            var attack = DamageCandidate(
                spellId: 80,
                targetId: 6,
                targetLife: 500,
                damage: 80,
                score: 100d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { apBuff, attack },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 70, 80, 80 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(8, plan.PlannedApCost);
        }

        [Fact]
        public void BuildPlan_UnlocksASpellThatWasTooExpensiveBeforeTheApBuff()
        {
            var apBuffSemantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF
            };
            apBuffSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.ActionPoints,
                Value = 4,
                Duration = 2
            });
            var apBuff = new AdventurerCandidate
            {
                SpellId = 90,
                ApCost = 2,
                Score = 80d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsBuff = true,
                IsSetup = true,
                TargetsCaster = true,
                Semantic = apBuffSemantic
            };
            var expensiveAttack = DamageCandidate(
                spellId: 100,
                targetId: 7,
                targetLife: 500,
                damage: 300,
                score: 300d);
            expensiveAttack.ApCost = 8;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { apBuff, expensiveAttack },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 90, 100 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_CountsPerTargetLimitAcrossDifferentCastCells()
        {
            var first = DamageCandidate(110, 8, 500, 50, 100d);
            first.CastCell = new Cell(9) { Id = 120 };
            first.Semantic.MaxCastPerTarget = 1;
            var second = DamageCandidate(110, 8, 500, 50, 90d);
            second.CastCell = new Cell(9) { Id = 121 };
            second.Semantic.MaxCastPerTarget = 1;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { first, second },
                availableAp: 6,
                availableMp: 0);

            Assert.Single(plan.Actions);
        }

        [Fact]
        public void BuildPlan_DoesNotGiveCasterActionPointsFromABuffCastOnAnAlly()
        {
            var apBuffSemantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF | SpellTargetType.ALLY_ALL
            };
            apBuffSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.ActionPoints,
                Value = 4,
                Duration = 2
            });
            var allyBuff = new AdventurerCandidate
            {
                SpellId = 120,
                ApCost = 2,
                Score = 10d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsBuff = true,
                IsSetup = true,
                TargetsCaster = false,
                Semantic = apBuffSemantic
            };
            var attack = DamageCandidate(130, 9, 500, 70, 100d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { allyBuff, attack },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 130, 130 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_SimulatesCurrentCellBuffBeforeMoveBoundAttack()
        {
            var buffSemantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF
            };
            buffSemantic.Buffs.Add(new BuffEffectSemantic
            {
                Type = BuffType.DamagePercent,
                Value = 100,
                Duration = 2,
                IsPercent = true
            });
            var buff = new AdventurerCandidate
            {
                SpellId = 140,
                ApCost = 3,
                Score = 20d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsBuff = true,
                IsSetup = true,
                TargetsCaster = true,
                Semantic = buffSemantic
            };
            var movedAttack = DamageCandidate(150, 10, 500, 100, 100d);
            movedAttack.MoveCell = new Cell(9) { Id = 200 };
            movedAttack.MovementCost = 2;
            movedAttack.Priority = AdventurerCandidatePriority.Kill;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { buff, movedAttack },
                availableAp: 6,
                availableMp: 3);

            Assert.Equal(new[] { 140, 150 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_KnowsThatACellTargetedAreaSpellKilledTheNextTarget()
        {
            var area = new AdventurerCandidate
            {
                SpellId = 160,
                CastCell = new Cell(9) { Id = 220 },
                ApCost = 3,
                Score = 250d,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsDamage = true,
                EstimatedDamage = 100,
                Semantic = new SpellSemantic { MaxCastPerTurn = 1 },
                AffectedTargets = new[]
                {
                    new AdventurerSimulatedTarget(11, 50, 50, 100)
                }
            };
            var deadTargetFollowUp = DamageCandidate(170, 11, 50, 50, 200d);
            var livingTargetFollowUp = DamageCandidate(180, 12, 500, 50, 100d);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { area, deadTargetFollowUp, livingTargetFollowUp },
                availableAp: 6,
                availableMp: 0);

            Assert.Equal(new[] { 160, 180 }, plan.Actions.Select(action => action.SpellId));
        }

        private static AdventurerCandidate DamageCandidate(
            int spellId,
            double targetId,
            int targetLife,
            int damage,
            double score)
        {
            return new AdventurerCandidate
            {
                SpellId = spellId,
                TargetId = targetId,
                TargetLifePoints = targetLife,
                TargetMaxLifePoints = targetLife,
                EstimatedDamage = damage,
                ApCost = 3,
                Score = score,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsDamage = true,
                Semantic = new SpellSemantic { MaxCastPerTurn = 2 }
            };
        }
    }
}
