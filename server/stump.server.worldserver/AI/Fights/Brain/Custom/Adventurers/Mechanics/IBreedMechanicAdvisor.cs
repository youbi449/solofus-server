using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public interface IBreedMechanicAdvisor
    {
        PlayableBreedEnum Breed { get; }

        bool TryContribute(AdventurerContext ctx, AdventurerActions actions);
    }

    /// <summary>
    /// Marker for stateless advisors that can safely read the board again
    /// after the planner has executed one action.
    /// </summary>
    public interface IReplanSafeMechanicAdvisor : IBreedMechanicAdvisor
    {
    }

    public interface IWholeTurnMechanicAdvisor : IBreedMechanicAdvisor
    {
        bool ShouldUseWholeTurnProposal(
            AdventurerCandidate proposal,
            AdventurerTurnPlan bestSimplePlan);
    }

    /// <summary>
    /// Allows an advisor to opt only specific verified macro proposals into the
    /// whole-turn comparator while leaving its ordinary intentions in the
    /// common candidate pool.
    /// </summary>
    public interface ISelectiveWholeTurnMechanicAdvisor : IWholeTurnMechanicAdvisor
    {
        bool IsWholeTurnProposal(AdventurerCandidate proposal);
    }

    public interface IBreedMechanicCandidateAdvisor : IBreedMechanicAdvisor
    {
        BreedMechanicCandidateEvaluation EvaluateCandidate(AdventurerContext ctx, AdventurerCandidate candidate);
    }

    public interface IBreedMechanicMovementAdvisor : IBreedMechanicAdvisor
    {
        BreedMechanicMovementEvaluation EvaluateMovementCell(
            AdventurerContext ctx,
            Cell cell,
            FightActor target,
            bool postActionFlee);
    }

    public interface IBreedMechanicPathAdvisor : IBreedMechanicAdvisor
    {
        IEnumerable<short> GetForbiddenPathCells(IFight fight, CompanionActor fighter);
    }

    public sealed class BreedMechanicCandidateEvaluation
    {
        private BreedMechanicCandidateEvaluation(
            bool accepted,
            double score,
            string reason,
            bool isLethal,
            AdventurerCandidatePriority priority)
        {
            Accepted = accepted;
            Score = score;
            Reason = reason;
            IsLethal = isLethal;
            Priority = priority;
        }

        public bool Accepted { get; }
        public double Score { get; }
        public string Reason { get; }
        public bool IsLethal { get; }
        public AdventurerCandidatePriority Priority { get; }

        public static BreedMechanicCandidateEvaluation Accept(
            double score,
            string reason,
            bool isLethal = false,
            AdventurerCandidatePriority priority = AdventurerCandidatePriority.None)
        {
            return new BreedMechanicCandidateEvaluation(true, score, reason, isLethal, priority);
        }

        public static BreedMechanicCandidateEvaluation Reject(string reason)
        {
            return new BreedMechanicCandidateEvaluation(false, 0d, reason, false, AdventurerCandidatePriority.None);
        }
    }

    public sealed class BreedMechanicMovementEvaluation
    {
        private BreedMechanicMovementEvaluation(bool accepted, double score, string reason)
        {
            Accepted = accepted;
            Score = score;
            Reason = reason;
        }

        public bool Accepted { get; }
        public double Score { get; }
        public string Reason { get; }

        public static BreedMechanicMovementEvaluation Accept(double score, string reason)
        {
            return new BreedMechanicMovementEvaluation(true, score, reason);
        }

        public static BreedMechanicMovementEvaluation Reject(string reason)
        {
            return new BreedMechanicMovementEvaluation(false, 0d, reason);
        }
    }
}
