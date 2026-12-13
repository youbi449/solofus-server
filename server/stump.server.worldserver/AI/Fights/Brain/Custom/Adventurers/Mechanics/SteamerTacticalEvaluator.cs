using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum SteamerTacticalActionKind
    {
        None,
        SimpleDamage,
        SummonHarpooner,
        SummonGuardian,
        SummonTactirelle,
        Evolution,
        Embuscade,
        ActivateSpecial
    }

    public sealed class SteamerTacticalOption
    {
        public SteamerTacticalActionKind Kind { get; set; }

        public int SpellId { get; set; }

        public short CastCellId { get; set; }

        public int TargetId { get; set; }

        public int TurretId { get; set; }

        public int ApCost { get; set; }

        public int FollowUpApCost { get; set; }

        public int FollowUpSpellId { get; set; }

        public bool IsLegal { get; set; }

        public bool HasRealEffect { get; set; }

        public bool IsNonBlocking { get; set; }

        public bool RequiresState { get; set; }

        public bool RequiredStatePresent { get; set; }

        public bool DecisivePayoff { get; set; }

        public double ImmediateValue { get; set; }

        public double FollowUpValue { get; set; }

        public string StateSignature { get; set; }

        public double ProjectedValue => Math.Max(0d, ImmediateValue) + Math.Max(0d, FollowUpValue);
    }

    public sealed class SteamerTacticalSnapshot
    {
        public int AvailableAp { get; set; }

        public int TargetId { get; set; }

        public int TargetLife { get; set; }

        public double BestSimpleDamage { get; set; }

        public double BestSimpleValue { get; set; }

        public string BoardSignature { get; set; }

        public IReadOnlyList<SteamerTacticalOption> Options { get; set; }
    }

    public sealed class SteamerPlacementSnapshot
    {
        public bool IsLegal { get; set; }

        public bool BlocksAllyPath { get; set; }

        public bool BlocksAllySightline { get; set; }

        public double EffectiveDamage { get; set; }

        public double EffectiveHealing { get; set; }

        public double SafeDisplacementGain { get; set; }

        public bool DecisivePayoff { get; set; }
    }

    public sealed class SteamerTacticalEvaluation
    {
        public bool UseMechanic { get; set; }

        public SteamerTacticalActionKind Kind { get; set; }

        public int SpellId { get; set; }

        public short CastCellId { get; set; }

        public int TargetId { get; set; }

        public int TurretId { get; set; }

        public int FollowUpSpellId { get; set; }

        public int FollowUpApCost { get; set; }

        public double Advantage { get; set; }

        public double ProjectedValue { get; set; }

        public string Reason { get; set; }

        public string IntentSignature { get; set; }
    }

    /// <summary>
    /// Pure Steamer choice: every mechanic option carries the value measured
    /// by the runtime adapter. The evaluator only checks safety, affordability
    /// and whether that value beats the best simple action.
    /// </summary>
    public static class SteamerTacticalEvaluator
    {
        private const double DecisivePayoffMargin = 10d;

        public static SteamerTacticalOption BuildPlacementOption(
            SteamerTacticalActionKind kind,
            int spellId,
            short castCellId,
            SteamerPlacementSnapshot placement)
        {
            placement = placement ?? new SteamerPlacementSnapshot();
            var concreteValue = Math.Max(0d, placement.EffectiveDamage)
                + Math.Max(0d, placement.EffectiveHealing)
                + Math.Max(0d, placement.SafeDisplacementGain);

            return new SteamerTacticalOption
            {
                Kind = kind,
                SpellId = spellId,
                CastCellId = castCellId,
                IsLegal = placement.IsLegal,
                HasRealEffect = concreteValue > 0d,
                IsNonBlocking = !placement.BlocksAllyPath && !placement.BlocksAllySightline,
                DecisivePayoff = placement.DecisivePayoff && concreteValue > 0d,
                ImmediateValue = concreteValue
            };
        }

        public static SteamerTacticalEvaluation Evaluate(SteamerTacticalSnapshot snapshot)
        {
            if (snapshot == null)
                return Simple("steamer tactical input missing");

            if (snapshot.TargetLife > 0
                && snapshot.BestSimpleDamage >= snapshot.TargetLife)
            {
                return Simple("simple lethal damage wins");
            }

            var simpleValue = Math.Max(0d, snapshot.BestSimpleValue);
            var option = (snapshot.Options ?? new SteamerTacticalOption[0])
                .Where(IsUsable)
                .Where(entry => entry.ApCost + entry.FollowUpApCost <= Math.Max(0, snapshot.AvailableAp)
                    || entry.ApCost == 0 && entry.FollowUpApCost == 0)
                .OrderByDescending(entry => entry.ProjectedValue)
                .ThenBy(entry => entry.Kind)
                .ThenBy(entry => entry.SpellId)
                .ThenBy(entry => entry.CastCellId)
                .FirstOrDefault();

            if (option == null
                || !option.DecisivePayoff && option.ProjectedValue <= simpleValue)
            {
                return Simple("simple action has equal or better value");
            }

            var advantage = option.ProjectedValue - simpleValue;
            if (option.DecisivePayoff && advantage < DecisivePayoffMargin)
                advantage = DecisivePayoffMargin;

            return new SteamerTacticalEvaluation
            {
                UseMechanic = true,
                Kind = option.Kind,
                SpellId = option.SpellId,
                CastCellId = option.CastCellId,
                TargetId = option.TargetId,
                TurretId = option.TurretId,
                FollowUpSpellId = option.FollowUpSpellId,
                FollowUpApCost = option.FollowUpApCost,
                Advantage = advantage,
                ProjectedValue = option.ProjectedValue,
                Reason = BuildReason(option.Kind),
                IntentSignature = string.Format(
                    "{0}:{1}:{2}:{3}:{4}",
                    snapshot.BoardSignature ?? string.Empty,
                    option.Kind,
                    option.SpellId,
                    option.CastCellId,
                    option.StateSignature ?? string.Empty)
            };
        }

        private static bool IsUsable(SteamerTacticalOption option)
        {
            if (option == null
                || option.Kind == SteamerTacticalActionKind.None
                || option.Kind == SteamerTacticalActionKind.SimpleDamage
                || !option.IsLegal
                || !option.HasRealEffect
                || !option.IsNonBlocking
                || option.RequiresState && !option.RequiredStatePresent
                || option.ProjectedValue <= 0d)
            {
                return false;
            }

            if (option.Kind == SteamerTacticalActionKind.Evolution)
                return option.FollowUpSpellId > 0 && option.FollowUpValue > 0d;

            if (option.Kind == SteamerTacticalActionKind.Embuscade)
                return option.RequiresState && option.RequiredStatePresent;

            if (option.Kind == SteamerTacticalActionKind.ActivateSpecial)
                return option.TurretId != 0 && option.SpellId > 0;

            return true;
        }

        private static SteamerTacticalEvaluation Simple(string reason)
        {
            return new SteamerTacticalEvaluation
            {
                UseMechanic = false,
                Kind = SteamerTacticalActionKind.SimpleDamage,
                Reason = reason
            };
        }

        private static string BuildReason(SteamerTacticalActionKind kind)
        {
            switch (kind)
            {
                case SteamerTacticalActionKind.SummonHarpooner:
                    return "harpooner has the best concrete damage payoff";
                case SteamerTacticalActionKind.SummonGuardian:
                    return "guardian has the best concrete healing payoff";
                case SteamerTacticalActionKind.SummonTactirelle:
                    return "tactirelle has the best concrete placement payoff";
                case SteamerTacticalActionKind.Evolution:
                    return "evolution sequence beats the simple action";
                case SteamerTacticalActionKind.Embuscade:
                    return "embuscade sequence beats the simple action";
                case SteamerTacticalActionKind.ActivateSpecial:
                    return "tactical turret special activation beats the simple action";
                default:
                    return "steamer mechanic beats the simple action";
            }
        }
    }

    public static class SteamerTacticalCandidateAdapter
    {
        public static void Apply(
            AdventurerCandidate candidate,
            SteamerTacticalEvaluation evaluation)
        {
            if (candidate == null
                || evaluation == null
                || !evaluation.UseMechanic
                || evaluation.Advantage <= 0d)
            {
                return;
            }

            candidate.MechanicPayoffEvaluated = true;
            // The turret special is immediate damage fired by the turret
            // during the cast. The common planner ranks its plan by this
            // payoff, so score the real mortar damage instead of the delta
            // against one simple action the rest of the turn can still cast.
            candidate.MechanicPayoffScore = evaluation.Kind == SteamerTacticalActionKind.ActivateSpecial
                ? evaluation.ProjectedValue
                : evaluation.Advantage;
            candidate.MechanicPayoffReason = evaluation.Reason;
            candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
            candidate.ExpectedPayoff = evaluation.ProjectedValue;
            candidate.FollowUpScore = evaluation.ProjectedValue;
            candidate.PlannedFollowUpSpellId = evaluation.FollowUpSpellId;
            candidate.PlannedFollowUpApCost = evaluation.FollowUpApCost;
            candidate.ReservedAp = evaluation.FollowUpApCost;
            candidate.AbandonCondition = "steamer board state changed";
        }
    }
}
