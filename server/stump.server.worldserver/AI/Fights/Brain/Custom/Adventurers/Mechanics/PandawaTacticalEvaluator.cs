using System;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum PandawaTacticalIntentKind
    {
        None,
        SimpleDamage,
        Carry,
        Throw,
        Bombance,
        Pandanlku
    }

    public sealed class PandawaCarryPlan
    {
        public int CarrySpellId { get; set; } = PandawaMechanicAdvisor.Karcham;

        public double TargetId { get; set; }

        public short ThrowCellId { get; set; }

        public int CarryApCost { get; set; }

        public int ThrowApCost { get; set; }

        public int FollowUpSpellId { get; set; }

        public short FollowUpCellId { get; set; }

        public int FollowUpApCost { get; set; }

        public double FollowUpDamage { get; set; }

        public bool IsCarryLegal { get; set; }

        public bool IsThrowLegal { get; set; }

        public bool IsThrowCellFree { get; set; }

        public bool IsThrowCellSafe { get; set; }

        public double TeamTurnValue { get; set; }

        public string BoardSignature { get; set; }

        public bool IsCasterSafe { get; set; }

        public bool AreAlliesSafe { get; set; }

        public bool IsAllyTarget { get; set; }

        public bool PreventsLethalDamage { get; set; }
    }

    public sealed class PandawaTeamCarrySnapshot
    {
        public string BoardSignature { get; set; }

        public double BestTeamTurnValue { get; set; }

        public PandawaCarryPlan[] CarryPlans { get; set; } = new PandawaCarryPlan[0];
    }

    public sealed class PandawaTacticalSnapshot
    {
        public int AvailableAp { get; set; }

        public int TargetLife { get; set; }

        public int BestSimpleSpellId { get; set; }

        public double BestSimpleDamage { get; set; }

        public PandawaCarryPlan[] CarryPlans { get; set; } = new PandawaCarryPlan[0];

        public PandawaSetupPlan[] SetupPlans { get; set; } = new PandawaSetupPlan[0];
    }

    public sealed class PandawaSetupPlan
    {
        public PandawaTacticalIntentKind Kind { get; set; }

        public int SpellId { get; set; }

        public int ApCost { get; set; }

        public int EffectDuration { get; set; }

        public int GrantedAp { get; set; }

        public int GrantedMp { get; set; }

        public int PowerBonus { get; set; }

        public bool ChangesState { get; set; }

        public bool OpensSafeMovement { get; set; }

        public int FollowUpSpellId { get; set; }

        public int FollowUpApCost { get; set; }

        public double ProjectedDamage { get; set; }

        public bool IsCastable { get; set; }
    }

    public sealed class PandawaTurnIntent
    {
        public int CarrySpellId { get; set; } = PandawaMechanicAdvisor.Karcham;

        public double TargetId { get; set; }

        public short ThrowCellId { get; set; }

        public int ThrowApCost { get; set; }

        public int FollowUpSpellId { get; set; }

        public short FollowUpCellId { get; set; }

        public int FollowUpApCost { get; set; }

        public double SelectedDamage { get; set; }

        public double Advantage { get; set; }

        public bool Active { get; set; }

        public string BoardSignature { get; set; }
    }

    public sealed class PandawaPendingThrowSnapshot
    {
        public PandawaTurnIntent Intent { get; set; }

        public int AvailableAp { get; set; }

        public bool IsCarrying { get; set; }

        public double CarriedTargetId { get; set; }

        public bool IsThrowLegal { get; set; }

        public bool IsThrowCellFree { get; set; }

        public bool IsThrowCellSafe { get; set; }

        public string BoardSignature { get; set; }
    }

    public sealed class PandawaTacticalEvaluation
    {
        public bool Accepted { get; set; }

        public PandawaTacticalIntentKind Kind { get; set; }

        public double TargetId { get; set; }

        public short ThrowCellId { get; set; }

        public int FollowUpSpellId { get; set; }

        public int SetupSpellId { get; set; }

        public double BestSimpleDamage { get; set; }

        public double SelectedDamage { get; set; }

        public double Advantage { get; set; }

        public bool ShouldInvalidateIntent { get; set; }

        public string Reason { get; set; }

        public string BoardSignature { get; set; }
    }

    /// <summary>
    /// Pure Pandawa decision rules. Runtime objects are converted to this small
    /// snapshot by the local advisor before the common planner sees a proposal.
    /// </summary>
    public static class PandawaTacticalEvaluator
    {
        public static PandawaTacticalEvaluation Evaluate(PandawaTacticalSnapshot snapshot)
        {
            if (snapshot == null)
                return Reject(0d, 0, "pandawa tactical input missing");

            var simpleDamage = CapDamage(snapshot.BestSimpleDamage, snapshot.TargetLife);
            if (snapshot.TargetLife > 0 && simpleDamage >= snapshot.TargetLife)
                return Reject(simpleDamage, snapshot.BestSimpleSpellId, "simple damage is lethal");

            var carryEvaluation = EvaluateCarry(snapshot);
            if (!carryEvaluation.Accepted)
                carryEvaluation = null;
            var setupPlan = (snapshot.SetupPlans ?? new PandawaSetupPlan[0])
                .Where(plan => IsUsable(plan, snapshot.AvailableAp))
                .Select(plan => new
                {
                    Plan = plan,
                    Damage = CapDamage(plan.ProjectedDamage, snapshot.TargetLife)
                })
                .Where(entry => entry.Damage > simpleDamage)
                .OrderByDescending(entry => entry.Damage - simpleDamage)
                .ThenBy(entry => entry.Plan.SpellId)
                .FirstOrDefault();
            var setupEvaluation = setupPlan == null
                ? null
                : new PandawaTacticalEvaluation
                {
                    Accepted = true,
                    Kind = setupPlan.Plan.Kind,
                    SetupSpellId = setupPlan.Plan.SpellId,
                    FollowUpSpellId = setupPlan.Plan.FollowUpSpellId,
                    BestSimpleDamage = simpleDamage,
                    SelectedDamage = setupPlan.Damage,
                    Advantage = setupPlan.Damage - simpleDamage,
                    Reason = SetupReason(setupPlan.Plan.Kind)
                };
            var selected = new[] { carryEvaluation, setupEvaluation }
                .Where(evaluation => evaluation != null)
                .OrderByDescending(evaluation => evaluation.Advantage)
                .ThenBy(evaluation => evaluation.Kind)
                .FirstOrDefault();
            if (selected != null)
                return selected;

            return Reject(simpleDamage, snapshot.BestSimpleSpellId, "no Pandawa mechanic beats simple damage");
        }

        public static PandawaTacticalEvaluation EvaluateCarry(PandawaTacticalSnapshot snapshot)
        {
            if (snapshot == null)
                return RejectCarry(0d, "pandawa tactical input missing");

            var simpleDamage = CapDamage(snapshot.BestSimpleDamage, snapshot.TargetLife);
            if (snapshot.TargetLife > 0 && simpleDamage >= snapshot.TargetLife)
                return RejectCarry(simpleDamage, "simple damage is lethal");

            var carryPlan = (snapshot.CarryPlans ?? new PandawaCarryPlan[0])
                .Where(plan => IsUsable(plan, snapshot.AvailableAp))
                .Select(plan => new
                {
                    Plan = plan,
                    Damage = CapDamage(plan.FollowUpDamage, snapshot.TargetLife)
                })
                .OrderByDescending(entry => entry.Damage - simpleDamage)
                .ThenBy(entry => entry.Plan.ThrowCellId)
                .FirstOrDefault();
            if (carryPlan == null)
                return RejectCarry(simpleDamage, "no legal safe carry and throw plan");
            if (carryPlan.Damage <= simpleDamage)
            {
                return RejectCarry(
                    simpleDamage,
                    "carry and throw do not improve damage",
                    carryPlan.Plan,
                    carryPlan.Damage);
            }

            return new PandawaTacticalEvaluation
            {
                Accepted = true,
                Kind = PandawaTacticalIntentKind.Carry,
                TargetId = carryPlan.Plan.TargetId,
                ThrowCellId = carryPlan.Plan.ThrowCellId,
                FollowUpSpellId = carryPlan.Plan.FollowUpSpellId,
                BestSimpleDamage = simpleDamage,
                SelectedDamage = carryPlan.Damage,
                Advantage = carryPlan.Damage - simpleDamage,
                Reason = "carry and safe throw open stronger dominant damage"
            };
        }

        public static PandawaTacticalEvaluation EvaluateTeamCarry(
            PandawaTeamCarrySnapshot snapshot)
        {
            if (snapshot == null)
                return RejectCarry(0d, "pandawa team carry input missing");

            var baseline = Math.Max(0d, snapshot.BestTeamTurnValue);
            var improving = (snapshot.CarryPlans ?? new PandawaCarryPlan[0])
                .Where(plan => IsUsable(plan, int.MaxValue)
                    && (!plan.IsAllyTarget || plan.PreventsLethalDamage)
                    && plan.TeamTurnValue > baseline)
                .ToArray();
            var selected = improving
                .Where(plan => plan.IsCasterSafe && plan.AreAlliesSafe)
                .OrderByDescending(plan => plan.TeamTurnValue - baseline)
                .ThenBy(plan => plan.ThrowCellId)
                .FirstOrDefault();
            if (selected == null)
            {
                if (improving.Any(plan => !plan.IsCasterSafe || !plan.AreAlliesSafe))
                {
                    return RejectCarry(
                        baseline,
                        "carry destination endangers caster or ally");
                }

                return RejectCarry(baseline, "carry and throw do not improve the proven team turn");
            }

            return new PandawaTacticalEvaluation
            {
                Accepted = true,
                Kind = PandawaTacticalIntentKind.Carry,
                TargetId = selected.TargetId,
                ThrowCellId = selected.ThrowCellId,
                FollowUpSpellId = selected.FollowUpSpellId,
                BestSimpleDamage = baseline,
                SelectedDamage = selected.TeamTurnValue,
                Advantage = selected.TeamTurnValue - baseline,
                BoardSignature = selected.BoardSignature ?? snapshot.BoardSignature,
                Reason = "carry and safe throw improve the proven team turn"
            };
        }

        public static PandawaTacticalEvaluation EvaluatePendingThrow(
            PandawaPendingThrowSnapshot snapshot)
        {
            var intent = snapshot?.Intent;
            if (intent == null || !intent.Active)
                return RejectPendingThrow("pending carry plan is missing");
            if (!string.IsNullOrWhiteSpace(intent.BoardSignature)
                && !string.Equals(
                    intent.BoardSignature,
                    snapshot.BoardSignature,
                    StringComparison.Ordinal))
            {
                return RejectPendingThrow("team carry board changed");
            }
            if (!snapshot.IsCarrying || snapshot.CarriedTargetId != intent.TargetId)
                return RejectPendingThrow("carried target changed");
            if (!snapshot.IsThrowLegal)
                return RejectPendingThrow("planned throw is no longer legal");
            if (!snapshot.IsThrowCellFree)
                return RejectPendingThrow("planned throw cell is no longer free");
            if (!snapshot.IsThrowCellSafe)
                return RejectPendingThrow("planned throw cell is no longer safe");
            if (intent.ThrowApCost <= 0
                || intent.FollowUpApCost <= 0
                || intent.ThrowApCost + intent.FollowUpApCost > snapshot.AvailableAp)
            {
                return RejectPendingThrow("planned throw no longer leaves the promised follow-up");
            }

            return new PandawaTacticalEvaluation
            {
                Accepted = true,
                Kind = PandawaTacticalIntentKind.Throw,
                TargetId = intent.TargetId,
                ThrowCellId = intent.ThrowCellId,
                FollowUpSpellId = intent.FollowUpSpellId,
                SelectedDamage = intent.SelectedDamage,
                Advantage = intent.Advantage,
                Reason = "keep exact safe throw after carry"
            };
        }

        private static bool IsUsable(PandawaCarryPlan plan, int availableAp)
        {
            return plan != null
                && plan.TargetId != 0d
                && plan.ThrowCellId >= 0
                && plan.CarryApCost > 0
                && plan.ThrowApCost > 0
                && plan.FollowUpSpellId > 0
                && plan.FollowUpApCost > 0
                && plan.CarryApCost + plan.ThrowApCost + plan.FollowUpApCost <= availableAp
                && plan.FollowUpDamage > 0d
                && plan.IsCarryLegal
                && plan.IsThrowLegal
                && plan.IsThrowCellFree
                && plan.IsThrowCellSafe;
        }

        private static bool IsUsable(PandawaSetupPlan plan, int availableAp)
        {
            if (plan == null
                || !plan.IsCastable
                || plan.SpellId <= 0
                || plan.ApCost <= 0
                || plan.EffectDuration <= 0
                || plan.FollowUpSpellId <= 0
                || plan.FollowUpApCost <= 0
                || plan.ProjectedDamage <= 0d
                || plan.ApCost + plan.FollowUpApCost > availableAp + Math.Max(0, plan.GrantedAp))
            {
                return false;
            }

            switch (plan.Kind)
            {
                case PandawaTacticalIntentKind.Bombance:
                    return plan.ChangesState;
                case PandawaTacticalIntentKind.Pandanlku:
                    return plan.GrantedMp > 0 && plan.OpensSafeMovement;
                default:
                    return false;
            }
        }

        private static string SetupReason(PandawaTacticalIntentKind kind)
        {
            switch (kind)
            {
                case PandawaTacticalIntentKind.Bombance:
                    return "bombance setup beats simple damage";
                case PandawaTacticalIntentKind.Pandanlku:
                    return "pandanlku setup beats simple damage";
                default:
                    return "Pandawa setup beats simple damage";
            }
        }

        private static double CapDamage(double damage, int targetLife)
        {
            var nonNegative = Math.Max(0d, damage);
            return targetLife > 0 ? Math.Min(targetLife, nonNegative) : nonNegative;
        }

        private static PandawaTacticalEvaluation Reject(
            double simpleDamage,
            int simpleSpellId,
            string reason)
        {
            return new PandawaTacticalEvaluation
            {
                Accepted = false,
                Kind = PandawaTacticalIntentKind.SimpleDamage,
                FollowUpSpellId = simpleSpellId,
                BestSimpleDamage = simpleDamage,
                SelectedDamage = simpleDamage,
                Reason = reason
            };
        }

        private static PandawaTacticalEvaluation RejectPendingThrow(string reason)
        {
            return new PandawaTacticalEvaluation
            {
                Accepted = false,
                Kind = PandawaTacticalIntentKind.Throw,
                ShouldInvalidateIntent = true,
                Reason = reason
            };
        }

        private static PandawaTacticalEvaluation RejectCarry(
            double simpleDamage,
            string reason,
            PandawaCarryPlan plan = null,
            double selectedDamage = 0d)
        {
            return new PandawaTacticalEvaluation
            {
                Accepted = false,
                Kind = PandawaTacticalIntentKind.Carry,
                TargetId = plan?.TargetId ?? 0d,
                ThrowCellId = plan?.ThrowCellId ?? 0,
                FollowUpSpellId = plan?.FollowUpSpellId ?? 0,
                BestSimpleDamage = simpleDamage,
                SelectedDamage = plan != null ? selectedDamage : simpleDamage,
                Reason = reason
            };
        }
    }
}
