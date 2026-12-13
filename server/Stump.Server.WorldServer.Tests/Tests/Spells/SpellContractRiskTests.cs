using System.IO;
using System.Linq;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class SpellContractRiskTests
    {
        [Fact]
        public void UnsupportedEffect_OnOffensiveContract_IsBlockedAndReported()
        {
            var level = BuildLevel(9001, "Future hit");
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = 9999,
                EffectEnumName = "Effect_FutureDamage",
                TargetMask = "A,E",
                Status = ContractVerificationStatus.Unsupported
            });

            var report = SpellContractRiskAnalyzer.Analyze(level, true);

            Assert.False(report.IsSafeForOffense);
            var suspect = Assert.Single(report.Suspects);
            Assert.Equal(SpellContractSuspectKind.UnknownEffect, suspect.Kind);
            Assert.Equal(9999, suspect.EffectId);
        }

        [Fact]
        public void KnownCustomHandler_WithDeclaredEffects_IsNotMarkedUnknown()
        {
            var level = BuildLevel(9002, "Known handler");
            level.HasCustomCastHandler = true;
            level.CustomCastHandlerType = "KnownHandler";
            level.CustomHandlerStatus = ContractVerificationStatus.HandlerProvided;
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = 100,
                EffectEnumName = "Effect_DamageFire",
                TargetMask = "A,E",
                Status = ContractVerificationStatus.AutoDerived,
                ExpectedOutcomes = { new OutcomeContract { Kind = OutcomeContractKind.Damage } }
            });

            var report = SpellContractRiskAnalyzer.Analyze(level, true);

            Assert.True(report.IsSafeForOffense);
            Assert.Empty(report.Suspects);
        }

        [Fact]
        public void UnresolvedCustomHandler_IsBlockedOnlyForOffense()
        {
            var level = BuildLevel(9003, "Unknown handler");
            level.HasCustomCastHandler = true;
            level.CustomCastHandlerType = "UnknownHandler";
            level.CustomHandlerStatus = ContractVerificationStatus.Unresolved;

            var offensive = SpellContractRiskAnalyzer.Analyze(level, true);
            var support = SpellContractRiskAnalyzer.Analyze(level, false);

            Assert.False(offensive.IsSafeForOffense);
            Assert.Contains(offensive.Suspects, entry => entry.Kind == SpellContractSuspectKind.UnresolvedHandler);
            Assert.True(support.IsSafeForOffense);
            Assert.False(support.HasDangerousUnknownEffect);
        }

        [Fact]
        public void UnknownSupportEffectWithEnemyMaskIsDangerous()
        {
            var level = BuildLevel(9008, "Unknown support damage");
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = 778,
                EffectEnumName = "Effect_FuturePayload",
                TargetMask = "A,E",
                Status = ContractVerificationStatus.Unsupported
            });

            var report = SpellContractRiskAnalyzer.Analyze(level, false);

            Assert.True(report.HasDangerousUnknownEffect);
        }

        [Fact]
        public void SuspectJournal_AppendsOneJsonLine()
        {
            var path = Path.Combine(Path.GetTempPath(), "solofus-spell-suspects-" + System.Guid.NewGuid() + ".jsonl");
            var journal = new SpellContractSuspectJournal(path);
            var level = BuildLevel(9004, "Unknown effect");
            var suspect = new SpellContractSuspect
            {
                Kind = SpellContractSuspectKind.UnknownEffect,
                SpellId = level.SpellId,
                SpellName = level.SpellName,
                EffectId = 777,
                Reason = "test"
            };

            journal.Append(suspect);

            Assert.True(File.Exists(path));
            Assert.Single(File.ReadAllLines(path).Where(line => !string.IsNullOrWhiteSpace(line)));
            File.Delete(path);
        }

        [Fact]
        public void EffectWithoutOutcome_IsBlockedForOffense()
        {
            var level = BuildLevel(9005, "Unclassified effect");
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = 778,
                EffectEnumName = "Effect_FuturePayload",
                Status = ContractVerificationStatus.AutoDerived
            });

            var report = SpellContractRiskAnalyzer.Analyze(level, true);

            Assert.False(report.IsSafeForOffense);
            Assert.Contains(report.Suspects, entry => entry.Reason == "effect_without_classified_outcome");
        }

        [Fact]
        public void SuspectJournal_PreservesRuntimeContext()
        {
            var path = Path.Combine(Path.GetTempPath(), "solofus-spell-suspects-context-" + System.Guid.NewGuid() + ".jsonl");
            var level = BuildLevel(9006, "Context effect");
            level.IsVariant = true;
            level.VariantPairSpellId = 9016;
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = 779,
                EffectEnumName = "Effect_FuturePayload",
                Status = ContractVerificationStatus.Unsupported
            });

            var context = new SpellContractEvaluationContext
            {
                Breed = "IOP",
                IsVariant = true,
                VariantPairSpellId = 9016,
                CasterId = 12,
                TargetId = 34,
                CellId = 56,
                Context = "test-fight"
            };
            var report = SpellContractRiskAnalyzer.Analyze(level, true, context);
            var journal = new SpellContractSuspectJournal(path);
            journal.Append(report.Suspects);

            var line = File.ReadAllLines(path).Single(entry => !string.IsNullOrWhiteSpace(entry));
            Assert.Contains("\"CasterId\":12", line);
            Assert.Contains("\"TargetId\":34", line);
            Assert.Contains("\"CellId\":56", line);
            Assert.Contains("\"Context\":\"test-fight\"", line);
            Assert.Contains("\"IsVariant\":true", line);
            File.Delete(path);
        }

        [Fact]
        public void StructuredActorOutcome_RetainsElementAndAmountRange()
        {
            var outcome = new SpellActorOutcome
            {
                ActorId = 42,
                IsEnemy = true,
                EffectId = 1001,
                Kind = OutcomeContractKind.Damage,
                EffectElement = 3,
                AmountMin = 12,
                AmountMax = 24
            };

            Assert.Equal(42, outcome.ActorId);
            Assert.Equal(OutcomeContractKind.Damage, outcome.Kind);
            Assert.Equal(3, outcome.EffectElement);
            Assert.Equal(12, outcome.AmountMin);
            Assert.Equal(24, outcome.AmountMax);
        }

        [Fact]
        public void RawContractFields_AreAvailableForEvaluation()
        {
            var constraints = new SpellCastConstraintContract
            {
                CriticalHitProbability = 15,
                CriticalFailureProbability = 2,
                MaxStack = 3,
                MinPlayerLevel = 80,
                CriticalFailureEndsTurn = true,
                HideEffects = true,
                Hidden = false
            };
            constraints.AdditionalEffectsZones.Add("C1");

            var effect = new SpellEffectContract
            {
                Uid = 77,
                Modificator = 4,
                Hidden = true,
                SpellId = 9007,
                Order = 2,
                EffectFix = new SpellEffectFixContract { Id = 88, ClientEffectId = 9008 }
            };

            Assert.Equal(15u, constraints.CriticalHitProbability);
            Assert.Equal(3, constraints.MaxStack);
            Assert.Contains("C1", constraints.AdditionalEffectsZones);
            Assert.Equal(77, effect.Uid);
            Assert.Equal(4, effect.Modificator);
            Assert.True(effect.Hidden);
            Assert.Equal(88, effect.EffectFix.Id);
        }

        private static SpellLevelMechanicalContract BuildLevel(int spellId, string name)
        {
            return new SpellLevelMechanicalContract
            {
                SpellId = spellId,
                SpellName = name,
                SpellLevel = 1,
                Source = "synthetic-test"
            };
        }
    }
}
