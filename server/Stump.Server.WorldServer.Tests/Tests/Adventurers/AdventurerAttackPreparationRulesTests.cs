using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class AdventurerAttackPreparationRulesTests
    {
        [Fact]
        public void AttackPreparation_AllowsAUsefulNonDangerousApproach()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: false,
                allowsEnemyContact: false,
                hasRetreatMovement: true));
        }

        [Fact]
        public void AttackPreparation_AllowsRangedAttackWhenNoSafeAlternativeExists()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: false,
                allowsEnemyContact: false,
                hasRetreatMovement: false));
        }

        [Fact]
        public void AttackPreparationRejectsAUnrelatedMove()
        {
            Assert.False(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: false,
                cellIsSafe: true,
                hardMeleeDanger: false,
                allowsEnemyContact: true));
        }

        [Fact]
        public void AttackPreparationAllowsContactForAMeleeRole()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: true,
                allowsEnemyContact: true));
        }

        [Fact]
        public void AttackPreparationRejectsHardDangerForARangedRole()
        {
            Assert.False(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: true,
                allowsEnemyContact: false));
        }

        [Fact]
        public void HuppermagePolicyCommitsToTheKitRange()
        {
            var policy = AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Huppermage)
                .MovementPolicy;

            Assert.True(policy.AllowsEnemyContact);
            Assert.Equal(1, policy.PreferredMinDistance);
            Assert.Equal(1, policy.PreferredMaxDistance);
        }

        [Fact]
        public void EniripsaHybridAttackTargetsEnemyEvenThoughItAlsoHeals()
        {
            var semantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.ALLY_ALL | SpellTargetType.ENEMY_ALL
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = Stump.Server.WorldServer.Game.Spells.Semantics.ElementType.Fire,
                Min = 10,
                Max = 10
            });

            Assert.True(EniripsaAdventurerPolicy.IsEnemyDamageSpell(25858, semantic));
            Assert.False(EniripsaAdventurerPolicy.IsEnemyDamageSpell(25870, semantic));
        }
    }
}
