using System.Collections.Generic;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerCandidate
    {
        public Spell Spell { get; set; }

        public int SpellId { get; set; }

        public SpellSemantic Semantic { get; set; }

        public FightActor Target { get; set; }

        public double TargetId { get; set; }

        public bool TargetsCaster { get; set; }

        public IReadOnlyList<AdventurerSimulatedTarget> AffectedTargets { get; set; }

        public Cell CastCell { get; set; }

        public Cell MoveCell { get; set; }

        public int ApCost { get; set; }

        public int MovementCost { get; set; }

        public double FollowUpScore { get; set; }

        public double UtilityPayoffScore { get; set; }

        public string UtilityPayoffReason { get; set; }

        public bool MechanicPayoffEvaluated { get; set; }

        public double MechanicPayoffScore { get; set; }

        public string MechanicPayoffReason { get; set; }

        public bool MechanicLethal { get; set; }

        public AdventurerCandidatePriority MechanicPriority { get; set; }

        public double MovementScore { get; set; }

        public double TeamSynergyScore { get; set; }

        public string TeamSynergyReason { get; set; }

        public string MovementReason { get; set; }

        public bool IsDamage { get; set; }

        public bool AllowOffDominantElement { get; set; }

        public bool IsHeal { get; set; }

        public bool IsBuff { get; set; }

        public bool IsDebuff { get; set; }

        public bool IsControl { get; set; }

        public bool IsSummon { get; set; }

        /// <summary>
        /// Charge cast that must resolve before any invocation of the same
        /// atomic plan, so the summoned creature spawns on the new rank.
        /// </summary>
        public bool IsSummonChargeSetup { get; set; }

        public bool IsMovement { get; set; }

        public bool IsSetup { get; set; }

        /// <summary>
        /// The real fight state must be read again immediately after this
        /// action. The planner keeps such an action alone in its atomic plan.
        /// </summary>
        public bool RequiresImmediateReplan { get; set; }

        public bool AllowLowPayoffMove { get; set; }

        public bool AllowUnsafeActionMove { get; set; }

        /// <summary>
        /// This movement is an intentional Eliotrope escape through a
        /// friendly portal.  Normal movement must keep portal cells blocked;
        /// only the portal escape module may opt into traversal.
        /// </summary>
        public bool AllowTeamPortalTraversal { get; set; }

        public bool IsPortalRouted { get; set; }

        public AdventurerAlliedPortalRoute PortalRoute { get; set; }

        public int EstimatedDamage { get; set; }

        public AdventurerContractOutcome ContractOutcome { get; set; }

        public int AreaDamageEnemyCount { get; set; }

        public int EstimatedHeal { get; set; }

        public int TargetLifePoints { get; set; }

        public int TargetMaxLifePoints { get; set; }

        public int TargetAP { get; set; }

        public int TargetMP { get; set; }

        public AdventurerCandidatePriority Priority { get; set; }

        public double Score { get; set; }

        public string RejectionReason { get; set; }

        public string Reason { get; set; }

        /// <summary>Module that proposed this intention, for trace and conflict diagnostics.</summary>
        public string IntentSource { get; set; }

        /// <summary>Why the module wants the action, in plain language.</summary>
        public string IntentPurpose { get; set; }

        /// <summary>Expected tactical payoff used by the common scorer.</summary>
        public double ExpectedPayoff { get; set; }

        /// <summary>PA/PM kept aside for the follow-up of this intention.</summary>
        public int ReservedAp { get; set; }

        /// <summary>Concrete spell expected after the mechanic setup.</summary>
        public int PlannedFollowUpSpellId { get; set; }

        /// <summary>Concrete setup spell required before the follow-up.</summary>
        public int PlannedSetupSpellId { get; set; }

        /// <summary>The selected follow-up has a real Telefrag consume effect.</summary>
        public bool PlannedFollowUpConsumesTelefrag { get; set; }

        public int PlannedSetupApCost { get; set; }

        public int PlannedFollowUpApCost { get; set; }

        public int PlannedApReward { get; set; }

        public int ReservedMp { get; set; }

        /// <summary>Target cell captured when a spell-less movement intention was proposed.</summary>
        public short? ExpectedTargetCellId { get; set; }

        /// <summary>Target state that makes a spell-less movement intention obsolete.</summary>
        public int? ForbiddenTargetStateId { get; set; }

        /// <summary>Condition under which the module abandons the intention.</summary>
        public string AbandonCondition { get; set; }

        public short CastCellId => CastCell != null ? CastCell.Id : (short)0;

        public bool IsRejected => !string.IsNullOrWhiteSpace(RejectionReason);
    }

    public sealed class AdventurerContractOutcome
    {
        public AdventurerContractOutcome(bool hasMeaningfulOutcome, string reason)
        {
            HasMeaningfulOutcome = hasMeaningfulOutcome;
            Reason = reason;
        }

        public bool HasMeaningfulOutcome { get; }

        public string Reason { get; }
    }

    public sealed class AdventurerSimulatedTarget
    {
        public AdventurerSimulatedTarget(
            double id,
            int lifePoints,
            int maxLifePoints,
            int estimatedDamage,
            int targetAp = 0,
            int targetMp = 0)
        {
            Id = id;
            LifePoints = lifePoints;
            MaxLifePoints = maxLifePoints;
            EstimatedDamage = estimatedDamage;
            TargetAP = targetAp;
            TargetMP = targetMp;
        }

        public double Id { get; }

        public int LifePoints { get; }

        public int MaxLifePoints { get; }

        public int EstimatedDamage { get; }

        public int TargetAP { get; }

        public int TargetMP { get; }
    }
}
