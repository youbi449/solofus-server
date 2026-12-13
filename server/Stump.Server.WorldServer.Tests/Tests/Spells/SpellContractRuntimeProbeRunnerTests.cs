using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class SpellContractRuntimeProbeRunnerTests
    {
        [Fact]
        [Trait("Category", "SpellContractRuntime")]
        public void RepresentativeMechanicalRequirements_AreExecutedAndCovered()
        {
            var registry = new SpellContractRegistry();
            var spell = new SpellMechanicalContract
            {
                SpellId = 990001,
                SpellName = "Runtime probe representative"
            };
            var level = new SpellLevelMechanicalContract
            {
                SpellId = spell.SpellId,
                SpellName = spell.SpellName,
                SpellLevel = 1,
                SpellLevelRowId = 990001,
                Breed = PlayableBreedEnum.Iop,
                Fingerprint = "runtime-probe-representative"
            };
            level.Constraints.ApCost = 3;
            level.Constraints.MinRange = 1;
            level.Constraints.MaxRange = 3;
            level.Constraints.LineOfSight = true;
            level.Constraints.NeedFreeCell = true;
            level.Constraints.MaxCastPerTurn = 1;
            level.Constraints.MinCastInterval = 2;
            level.Constraints.StatesCriterion = "HS=41&HS!42";

            var damage = new SpellEffectContract
            {
                RawEffectId = 100,
                EffectHandlerType = "DirectDamage",
                TargetPredicate = new TargetPredicateNode
                {
                    Kind = TargetPredicateKind.TargetType,
                    Value = SpellTargetType.ENEMY_ALL.ToString()
                }
            };
            damage.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Damage });
            level.NormalEffects.Add(damage);

            var buff = new SpellEffectContract
            {
                RawEffectId = 950,
                EffectHandlerType = "AddState",
                StateId = 99,
                TargetPredicate = new TargetPredicateNode { Kind = TargetPredicateKind.AppliesToCaster }
            };
            buff.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.EffectiveBuff });
            buff.StateTransitions.Add(new StateTransitionContract
            {
                Operation = "Add",
                StateId = 99,
                Duration = 1
            });
            level.NormalEffects.Add(buff);

            var setup = new SpellEffectContract
            {
                RawEffectId = 1160,
                EffectHandlerType = "CastSpellEffect",
                TargetPredicate = new TargetPredicateNode { Kind = TargetPredicateKind.AppliesToCaster }
            };
            setup.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SetupCreated });
            level.NormalEffects.Add(setup);

            spell.Levels.Add(level);
            registry.Add(spell);

            var report = new AdventurerSpellProbeRuntimeRunner().Run(registry);

            Assert.Equal("pass", report.Status);
            Assert.Equal(1, report.TotalFingerprintCount);
            Assert.Equal(1, report.FullyCoveredFingerprintCount);
            Assert.Equal(0, report.UnsupportedRequiredProbeCount);
            Assert.Equal(0, report.MissingRequiredProbeCount);
            Assert.Equal(report.RequiredProbeCount, report.SatisfiedRequiredProbeCount);
        }

        [Fact]
        [Trait("Category", "SpellContractRuntime")]
        public void SummonCapacityAndOwnership_AreExecutedForSpecializedSummonHandler()
        {
            var registry = new SpellContractRegistry();
            var spell = new SpellMechanicalContract
            {
                SpellId = 990002,
                SpellName = "Runtime probe bomb"
            };
            var level = new SpellLevelMechanicalContract
            {
                SpellId = spell.SpellId,
                SpellName = spell.SpellName,
                SpellLevel = 1,
                SpellLevelRowId = 990002,
                Breed = PlayableBreedEnum.Roublard,
                Fingerprint = "runtime-probe-bomb"
            };
            level.Constraints.ApCost = 3;
            level.Constraints.MinRange = 1;
            level.Constraints.MaxRange = 2;
            level.Constraints.NeedFreeCell = true;

            var summon = new SpellEffectContract
            {
                RawEffectId = 1008,
                EffectHandlerType = "Bomb",
                ExpectedOwnership = "caster",
                TargetPredicate = new TargetPredicateNode { Kind = TargetPredicateKind.AllTargets }
            };
            summon.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SummonCreated });
            summon.EntityTransitions.Add(new EntityTransitionContract
            {
                Operation = "Create",
                EntityId = 42,
                Ownership = "caster"
            });
            level.NormalEffects.Add(summon);

            spell.Levels.Add(level);
            registry.Add(spell);

            var report = new AdventurerSpellProbeRuntimeRunner().Run(registry);

            Assert.Equal("pass", report.Status);
            var entry = Assert.Single(report.Entries);
            Assert.Contains("SummonSlotAvailable", entry.SatisfiedRequiredProbeKinds);
            Assert.Contains("SummonSlotFull", entry.SatisfiedRequiredProbeKinds);
            Assert.Contains("Ownership", entry.SatisfiedRequiredProbeKinds);
            Assert.Empty(entry.MissingRequiredProbeKinds);
        }
    }
}
