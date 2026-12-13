using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerSpellPathRulesTests
    {
        [Fact]
        public void SpellPath_RejectsTackleWhenItConsumesTheSpellBudget()
        {
            Assert.False(AdventurerActions.CanCompleteSpellAfterTackle(
                availableAp: 3,
                spellApCost: 3,
                tackledApLoss: 1));
        }

        [Fact]
        public void SpellPath_AllowsTackleWhenEnoughApRemainsForTheSpell()
        {
            Assert.True(AdventurerActions.CanCompleteSpellAfterTackle(
                availableAp: 5,
                spellApCost: 3,
                tackledApLoss: 1));
        }

        [Fact]
        public void SpellPath_AllowsAPathWithoutApLoss()
        {
            Assert.True(AdventurerActions.CanCompleteSpellAfterTackle(
                availableAp: 3,
                spellApCost: 3,
                tackledApLoss: 0));
        }

        [Theory]
        [InlineData(7, true, true)]
        [InlineData(1, true, true)]
        [InlineData(0, true, false)]
        [InlineData(7, false, false)]
        public void Walk_BlocksWhileLockedWithRemainingAp(
            int remainingAp,
            bool currentCellHasTackleRisk,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.BlocksWalkWhileLockedWithRemainingAp(
                    remainingAp,
                    currentCellHasTackleRisk));
        }

        [Fact]
        public void Planner_RejectsMoveBeforeCastWhileLockedWithApRemaining()
        {
            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("move rejected while locked with AP remaining", planner);
        }

        [Fact]
        public void Execute_RejectsMoveBeforeCastWhileLockedWithApRemaining()
        {
            var actions = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("locked with AP remaining", actions);
            Assert.Contains("allowTackleRiskWithRemainingAp: false", actions);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                System.Array.Copy(parts, 0, pathParts, 2, parts.Length);
                var path = System.IO.Path.Combine(directory.FullName, System.IO.Path.Combine(pathParts));
                if (System.IO.File.Exists(path))
                    return System.IO.File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new System.InvalidOperationException("Could not locate worldserver source file.");
        }

        [Theory]
        [InlineData(1, 2, false)]
        [InlineData(2, 2, true)]
        [InlineData(3, 2, true)]
        public void CastPlanning_RequiresEnoughApBeforeSearchingMovement(
            int availableAp,
            int spellApCost,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerActions.HasEnoughApForCastPlanning(availableAp, spellApCost));
        }

        [Theory]
        [InlineData(2, 3, false)]
        [InlineData(3, 3, true)]
        public void SramTrapGeometry_IsSkippedWhenNoTrapIsAffordable(
            int availableAp,
            int trapApCost,
            bool expected)
        {
            Assert.Equal(
                expected,
                SramTrapAdvisor.CanSearchTrapGeometry(availableAp, trapApCost));
        }

        [Fact]
        public void MovementPath_BlocksOnlyTheSramsOwnTrapHazard()
        {
            Assert.True(SramTrapAdvisor.IsOwnedTrapHazard(10, 10, distance: 2, safetyRadius: 2));
            Assert.False(SramTrapAdvisor.IsOwnedTrapHazard(10, 20, distance: 2, safetyRadius: 2));
        }

        [Fact]
        public void MovementPath_BlocksOnlyTheRoublardsOwnBombWall()
        {
            Assert.True(RoublardBombAdvisor.IsOwnedBombWallHazard(10, 10));
            Assert.False(RoublardBombAdvisor.IsOwnedBombWallHazard(10, 20));
        }

        [Fact]
        public void MovementPath_BlocksOnlyAnActiveAlliedPortalForEliotrope()
        {
            Assert.True(EliotropePortalAdvisor.IsTeamPortalHazard(
                fighterTeamId: 1, portalTeamId: 1, active: true));
            Assert.False(EliotropePortalAdvisor.IsTeamPortalHazard(
                fighterTeamId: 1, portalTeamId: 2, active: true));
            Assert.False(EliotropePortalAdvisor.IsTeamPortalHazard(
                fighterTeamId: 1, portalTeamId: 1, active: false));
        }

        [Fact]
        public void MovementPath_AllowsAnActiveAlliedPortalOnlyForExplicitTraversal()
        {
            var defaultForbidden = AdventurerFightCellsInformationProvider.ApplyTeamPortalTraversalPolicy(
                mechanicForbiddenCellIds: new short[] { 260, 400 },
                activeTeamPortalCellIds: new short[] { 260 },
                allowTeamPortalTraversal: false);
            var traversalForbidden = AdventurerFightCellsInformationProvider.ApplyTeamPortalTraversalPolicy(
                mechanicForbiddenCellIds: new short[] { 260, 400 },
                activeTeamPortalCellIds: new short[] { 260 },
                allowTeamPortalTraversal: true);

            Assert.Contains((short)260, defaultForbidden);
            Assert.DoesNotContain((short)260, traversalForbidden);
            Assert.Contains((short)400, traversalForbidden);
        }

        [Fact]
        public void AttackRoute_PrefersACastCellReachableThisTurn()
        {
            Assert.True(
                AdventurerMovementPolicy.AttackRoutePriority(pathCost: 5, availableMp: 6)
                < AdventurerMovementPolicy.AttackRoutePriority(pathCost: 7, availableMp: 6));
            Assert.Equal(0, AdventurerMovementPolicy.MultiTurnPathCost(pathCost: 5, availableMp: 6));
            Assert.Equal(7, AdventurerMovementPolicy.MultiTurnPathCost(pathCost: 7, availableMp: 6));
        }

        [Fact]
        public void ActorTargetCast_CannotMoveAwayWhenTheTargetIsTheCaster()
        {
            Assert.False(AdventurerActions.CanKeepActorTargetAfterMove(
                fighterId: 10, targetId: 10, hasMove: true));
            Assert.True(AdventurerActions.CanKeepActorTargetAfterMove(
                fighterId: 10, targetId: 20, hasMove: true));
            Assert.True(AdventurerActions.CanKeepActorTargetAfterMove(
                fighterId: 10, targetId: 10, hasMove: false));
        }

        [Fact]
        public void EndMove_PrefersFinishingASafeReengageIntoTheDesiredRange()
        {
            Assert.True(AdventurerMovementPolicy.IsSafeCompletedReengage(
                currentDistance: 8, preferredMin: 3, preferredMax: 6,
                candidateDistance: 6, unsafeCell: false));
            Assert.False(AdventurerMovementPolicy.IsSafeCompletedReengage(
                currentDistance: 8, preferredMin: 3, preferredMax: 6,
                candidateDistance: 7, unsafeCell: false));
            Assert.False(AdventurerMovementPolicy.IsSafeCompletedReengage(
                currentDistance: 8, preferredMin: 3, preferredMax: 6,
                candidateDistance: 6, unsafeCell: true));
        }

        [Fact]
        public void EndMove_ContinuesASafeReengageWhenTheDesiredRangeIsNotReachableYet()
        {
            Assert.True(AdventurerMovementPolicy.IsSafeReengageProgress(
                currentDistance: 12, preferredMin: 3, preferredMax: 6,
                candidateDistance: 8, unsafeCell: false));
            Assert.False(AdventurerMovementPolicy.IsSafeReengageProgress(
                currentDistance: 12, preferredMin: 3, preferredMax: 6,
                candidateDistance: 12, unsafeCell: false));
            Assert.False(AdventurerMovementPolicy.IsSafeReengageProgress(
                currentDistance: 12, preferredMin: 3, preferredMax: 6,
                candidateDistance: 8, unsafeCell: true));
        }

        [Theory]
        [InlineData(2, 3, 6, 1)]
        [InlineData(4, 3, 6, 0)]
        [InlineData(8, 3, 6, 2)]
        public void StayInRange_RanksCellsByDistanceFromTheRequestedBand(
            int distance,
            int minRange,
            int maxRange,
            int expected)
        {
            Assert.Equal(
                expected,
                AdventurerFightCellsInformationProvider.DistanceOutsideRange(
                    distance,
                    minRange,
                    maxRange));
        }
    }
}
