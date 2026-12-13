using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum FecaTacticalIntentKind
    {
        DirectArmor,
        ProtectionSummon
    }

    public sealed class FecaTacticalIntent
    {
        public FecaTacticalIntentKind Kind { get; set; }

        public bool HasActorTarget { get; set; }

        public bool IsActorTargetThreatened { get; set; }

        public bool HasCastCell { get; set; }

        public bool IsCastCellFree { get; set; }

        public bool HasSummonSlot { get; set; }

        public double ProtectionPayoffScore { get; set; }
    }

    public sealed class FecaTacticalEvaluation
    {
        public bool Accepted { get; set; }

        public string Reason { get; set; }

        public FecaTacticalIntentKind Kind { get; set; }

        public double Score { get; set; }
    }

    /// <summary>
    /// Pure Feca protection rules. Runtime objects are converted to the small
    /// intent above by the Feca policy or advisor before evaluation.
    /// </summary>
    public static class FecaTacticalEvaluator
    {
        public static FecaTacticalEvaluation Evaluate(FecaTacticalIntent intent)
        {
            if (intent == null)
                return Reject("feca tactical input missing");

            switch (intent.Kind)
            {
                case FecaTacticalIntentKind.DirectArmor:
                    return EvaluateDirectArmor(intent);
                case FecaTacticalIntentKind.ProtectionSummon:
                    return EvaluateProtectionSummon(intent);
                default:
                    return Reject("feca tactical intent unsupported");
            }
        }

        private static FecaTacticalEvaluation EvaluateDirectArmor(FecaTacticalIntent intent)
        {
            if (!intent.HasActorTarget || !intent.IsActorTargetThreatened)
                return Reject("direct armor needs threatened actor target");

            return Accept(intent.Kind, 0d, "direct armor protects threatened actor target");
        }

        private static FecaTacticalEvaluation EvaluateProtectionSummon(FecaTacticalIntent intent)
        {
            if (!intent.HasCastCell)
                return Reject("protection summon needs cast cell");
            if (!intent.IsCastCellFree)
                return Reject("protection summon cell is not free");
            if (!intent.HasSummonSlot)
                return Reject("protection summon slot unavailable");
            if (intent.ProtectionPayoffScore <= 0d)
                return Reject("protection summon has no payoff");

            return Accept(
                intent.Kind,
                intent.ProtectionPayoffScore,
                "protection summon has valid cell and payoff");
        }

        private static FecaTacticalEvaluation Accept(
            FecaTacticalIntentKind kind,
            double score,
            string reason)
        {
            return new FecaTacticalEvaluation
            {
                Accepted = true,
                Reason = reason,
                Kind = kind,
                Score = score
            };
        }

        private static FecaTacticalEvaluation Reject(string reason)
        {
            return new FecaTacticalEvaluation
            {
                Accepted = false,
                Reason = reason
            };
        }
    }

    public static class FecaProtectionSummonCandidateAdapter
    {
        public static void Apply(
            AdventurerCandidate candidate,
            FecaTacticalEvaluation evaluation)
        {
            if (candidate == null
                || evaluation == null
                || !evaluation.Accepted
                || evaluation.Kind != FecaTacticalIntentKind.ProtectionSummon
                || evaluation.Score <= 0d)
            {
                return;
            }

            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = evaluation.Score;
            candidate.MechanicPayoffReason = evaluation.Reason;
        }
    }
}
