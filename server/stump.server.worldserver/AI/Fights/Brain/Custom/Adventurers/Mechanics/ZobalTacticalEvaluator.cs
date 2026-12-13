using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum ZobalProtectionKind
    {
        Transe,
        Diffraction
    }

    public sealed class ZobalProtectionIntent
    {
        public ZobalProtectionKind Kind { get; set; }

        public bool HasActorTarget { get; set; }

        public bool TargetIsCaster { get; set; }

        public bool TargetIsAlly { get; set; }

        public bool TargetThreatened { get; set; }

        public bool CasterLifeCostDangerous { get; set; }

        public bool HasActuallyCastableAlternative { get; set; }

        public double AlliedProtectionValue { get; set; }

        public double EnemyProtectionValue { get; set; }

        public double BestSimpleActionValue { get; set; }
    }

    public sealed class ZobalProtectionEvaluation
    {
        public bool Accepted { get; set; }

        public ZobalProtectionKind Kind { get; set; }

        public double NetProtectionValue { get; set; }

        public double Advantage { get; set; }

        public string Reason { get; set; }
    }

    /// <summary>
    /// Pure Zobal protection rules. Runtime objects and spell effects are
    /// converted to the small intent above by the local controller or policy.
    /// </summary>
    public static class ZobalTacticalEvaluator
    {
        public static bool IsTranseLifeCostDangerous(
            int casterLife,
            int casterMaxLife,
            int vitalityCostPercent,
            int nearbyEnemyCount)
        {
            if (casterLife <= 0 || casterMaxLife <= 0)
                return true;

            var remainingPercent = 1d
                - System.Math.Min(100, System.Math.Max(0, vitalityCostPercent)) / 100d;
            var projectedLifeRatio = casterLife * remainingPercent
                / casterMaxLife;
            return projectedLifeRatio <= 0.15d
                || nearbyEnemyCount > 0 && projectedLifeRatio <= 0.35d;
        }

        public static ZobalProtectionEvaluation Evaluate(
            ZobalProtectionIntent intent)
        {
            if (intent == null)
                return Reject(ZobalProtectionKind.Transe, "zobal protection input missing");

            if (intent.Kind == ZobalProtectionKind.Diffraction)
            {
                var netProtection = intent.AlliedProtectionValue
                    - intent.EnemyProtectionValue;
                var advantage = netProtection - intent.BestSimpleActionValue;
                if (advantage <= 0d)
                {
                    return Reject(
                        intent.Kind,
                        "diffraction net protection does not beat the best simple action");
                }

                return Accept(
                    intent.Kind,
                    netProtection,
                    advantage,
                    "diffraction net protection beats the best simple action");
            }

            if (intent.Kind != ZobalProtectionKind.Transe)
                return Reject(intent.Kind, "zobal protection kind unsupported");

            if (intent.TargetIsCaster)
            {
                return Reject(intent.Kind, "transe cannot target the caster");
            }

            if (!intent.HasActorTarget
                || !intent.TargetIsAlly
                || !intent.TargetThreatened)
            {
                return Reject(
                    intent.Kind,
                    "transe needs a threatened allied target");
            }

            if (intent.CasterLifeCostDangerous)
            {
                return Reject(
                    intent.Kind,
                    "transe life cost leaves the caster in danger");
            }

            if (intent.HasActuallyCastableAlternative)
            {
                return Reject(
                    intent.Kind,
                    "transe has an actually castable safer shield");
            }

            return Accept(
                intent.Kind,
                intent.AlliedProtectionValue,
                intent.AlliedProtectionValue,
                "transe is the safe last-resort ally shield");
        }

        private static ZobalProtectionEvaluation Accept(
            ZobalProtectionKind kind,
            double netProtectionValue,
            double advantage,
            string reason)
        {
            return new ZobalProtectionEvaluation
            {
                Accepted = true,
                Kind = kind,
                NetProtectionValue = netProtectionValue,
                Advantage = advantage,
                Reason = reason
            };
        }

        private static ZobalProtectionEvaluation Reject(
            ZobalProtectionKind kind,
            string reason)
        {
            return new ZobalProtectionEvaluation
            {
                Accepted = false,
                Kind = kind,
                Reason = reason
            };
        }
    }

    public static class ZobalProtectionCandidateAdapter
    {
        public static void Apply(
            AdventurerCandidate candidate,
            ZobalProtectionEvaluation evaluation)
        {
            if (candidate == null
                || evaluation == null
                || !evaluation.Accepted
                || evaluation.NetProtectionValue <= 0d)
            {
                return;
            }

            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = evaluation.NetProtectionValue;
            candidate.MechanicPayoffReason = evaluation.Reason;
            candidate.ExpectedPayoff = evaluation.NetProtectionValue;
            candidate.IntentPurpose = "zobal protection proof";
        }
    }
}
