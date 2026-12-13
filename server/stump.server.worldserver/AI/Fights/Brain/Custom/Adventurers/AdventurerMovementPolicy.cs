using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerMovementPolicy
    {
        private const double AdjacentEnemyHardPenalty = 550d;
        private const double ReachAndAttackPenalty = 360d;
        private const double RangedLineOfSightPenalty = 75d;
        private const double PreferredBandBonus = 42d;
        private const double ProtectedCellBonus = 70d;
        private const double FutureCastBonus = 34d;
        // Eliotrope portal cells — reduced from 520: the explicit filter at line ~545 already
        // excludes portal cells from end-turn destinations.  This penalty only scores the
        // *current* cell when the adventurer already stands on a portal — it should be
        // discouraged but not treated as harshly as an adjacent enemy (550).
        private const double OwnedPortalEndCellPenalty = 260d;
        private const double BlocksAllySightlinePenalty = 320d;
        private const double TooFarFurtherAwayPenalty = 180d;
        private const double TooFarCloserBonus = 38d;
        private const double UnsafeNonCommitMovePenalty = 260d;
        private const int AttackRouteCandidateShortlist = 16;
        // Anti ping-pong: reversing the previous turn's direction (approach
        // after a retreat, or the opposite) costs score, but stays possible
        // when the board materially changed or the retreat is defensive.
        private const double DirectionFlipPenalty = 60d;

        public PlayableBreedEnum Breed { get; private set; }

        public string Name { get; private set; }

        public int PreferredMinDistance { get; private set; }

        public int PreferredMaxDistance { get; private set; }

        public bool AllowsEnemyContact { get; private set; }

        public double EngageWeight { get; private set; }

        public double SafetyWeight { get; private set; }

        public double AllySpacingWeight { get; private set; }

        internal static bool ShouldUseDirectApproach(bool forceActionOpening, bool opensUsefulCast)
        {
            return !forceActionOpening || opensUsefulCast;
        }

        private static bool AllowsGenericDirectApproach(AdventurerContext ctx)
        {
            return ctx != null
                && AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed).AllowsGenericDirectApproach;
        }

        // Roublard keeps its bomb-lane opt-out except when a forced no-action
        // turn would otherwise leave all AP unused; normal movement filters
        // still validate the selected approach cell and path.
        internal static bool ShouldAllowDirectApproach(
            PlayableBreedEnum breed,
            bool allowsGenericDirectApproach,
            bool forceActionOpening,
            bool hasCurrentCellDirectDamage)
        {
            return allowsGenericDirectApproach
                || (breed == PlayableBreedEnum.Roublard
                    && forceActionOpening
                    && !hasCurrentCellDirectDamage);
        }

        private static bool AllowsDirectApproach(
            AdventurerContext ctx,
            AdventurerActions actions,
            bool forceActionOpening)
        {
            return ctx != null
                && ShouldAllowDirectApproach(
                    ctx.Breed,
                    AllowsGenericDirectApproach(ctx),
                    forceActionOpening,
                    actions != null && actions.HasCurrentCellDirectDamage());
        }

        public double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return 0d;

            if (candidate.MoveCell == null && candidate.MovementCost <= 0 && !candidate.IsMovement)
                return 0d;

            var endCell = candidate.MoveCell ?? ctx.Fighter.Cell;
            if (endCell == null)
                return 0d;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var end = EvaluateFinalCell(ctx, endCell, candidate, candidate.MovementCost);
            var score = end.Score;
            candidate.MovementScore = end.Score;
            candidate.MovementReason = end.Reason;

            if (currentDistance >= 0 && end.NearestEnemyDistance >= 0)
            {
                var currentDelta = DistanceOutsideBand(ctx, currentDistance);
                var endDelta = DistanceOutsideBand(ctx, end.NearestEnemyDistance);
                score += Math.Max(-12d, Math.Min(12d, (currentDelta - endDelta) * 3d));

                if (AdventurerPlanner.NeedsEnemyEngagement(ctx) && candidate.IsDamage && candidate.EstimatedDamage > 0)
                    score += Clamp((currentDistance - end.NearestEnemyDistance) * 2d, -EngageWeight, EngageWeight);

                if (candidate.MovementCost > 0
                    && end.NearestEnemyDistance < currentDistance
                    && IsWeakShortRangeMove(ctx, candidate)
                    && !IsAllowedMeleeCommit(ctx, candidate, end.NearestEnemyDistance, endCell))
                {
                    score -= 120d;
                    candidate.MovementReason = "retreat";
                }
            }

            if (candidate.MovementCost > 0
                && IsUnsafeFinalCell(end)
                && !IsLethal(candidate))
            {
                score -= UnsafeNonCommitMovePenalty;
                candidate.MovementReason = "retreat";
            }

            if (candidate.MovementCost > 0
                && ctx.Fighter.MP > 0
                && candidate.MovementCost >= Math.Max(1, ctx.Fighter.MP - 1)
                && IsShortRangeCandidate(candidate)
                && !IsAllowedMeleeCommit(ctx, candidate, end.NearestEnemyDistance, endCell))
            {
                score -= 90d;
                candidate.MovementReason = "retreat";
            }

            if (end.CurrentCellThreatened && IsKitingTool(candidate))
            {
                score += 95d;
                candidate.MovementReason = "kite";
            }

            var candidateBand = GetEffectiveDistanceBand(ctx);
            if (candidate.MovementCost > 0 && currentDistance >= candidateBand.Min && currentDistance <= candidateBand.Max)
                score -= 3d;

            return score;
        }

        public bool ApplyEndTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            bool forceActionOpening = false)
        {
            if (ctx == null || actions == null || target == null)
                return false;

            ctx.Trace?.RecordSharedMovementPolicyUse(
                ctx.Fighter?.Id ?? 0d,
                Name,
                "end-turn");

            if (ctx.Breed == PlayableBreedEnum.Eliotrope
                && ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) == true)
            {
                ctx.Trace.Info("MovePolicy", $"{Name} skipped reason=eliotrope_already_moved_end_turn");
                return false;
            }

            if (ctx.Trace?.HasMovementAwaitingAction == true)
            {
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} hold_position reason=keep_current_movement_objective");
                return false;
            }

            if (ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && actions.HasCurrentCellDirectDamage())
            {
                // A ranged breed must still flee after its attack. The old
                // early return kept Cra in contact whenever another shot was
                // available, so the later force-leave rule never ran.
                var directAttackBreedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
                var directAttackNearestEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
                var mustLeaveContact = directAttackBreedPolicy != null
                    && directAttackBreedPolicy.ShouldForceLeaveEnemyContact(
                        ctx,
                        directAttackNearestEnemyDistance,
                        ctx.Fighter.MP);
                if (!mustLeaveContact)
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} hold_position reason=legal_attack_remains ap={ctx.Fighter.AP}");
                    return false;
                }

                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} skip_hold_position reason=force_leave_enemy_contact distance={directAttackNearestEnemyDistance} mp={ctx.Fighter.MP}");
            }

            if (ctx.Breed == PlayableBreedEnum.Eliotrope
                && (HasEliotropePortalSetupThisTurn(ctx) || HasEliotropePortalManagementMoveThisTurn(ctx))
                && !IsCurrentCellThreatened(ctx))
            {
                var holdReason = HasEliotropePortalSetupThisTurn(ctx)
                    ? "eliotrope_keep_portal_setup_cell"
                    : "eliotrope_keep_portal_management_cell";
                ctx.Trace.Info("MovePolicy", $"{Name} hold_position reason={holdReason} ap={ctx.Fighter?.AP ?? 0}");
                if (ctx.Fighter?.Cell != null)
                    ctx.Trace.Move(ctx.Fighter.Cell.Id, holdReason, true);
                return false;
            }

            var roublabotSetupReserved = ctx.Breed == PlayableBreedEnum.Roublard
                && RoublardAdventurerPolicy.ShouldReserveRoublabotSetup(ctx);
            var roublabotTemporarilyUnavailable = roublabotSetupReserved
                && RoublardAdventurerPolicy.IsRoublabotTemporarilyUnavailable(ctx);
            if (roublabotSetupReserved && roublabotTemporarilyUnavailable)
            {
                ctx.Trace.Info("MovePolicy", $"{Name} hold_position reason=roublabot_setup_reserved");
                if (ctx.Fighter?.Cell != null)
                    ctx.Trace.Move(ctx.Fighter.Cell.Id, "roublabot_setup_reserved", true);
                return false;
            }

            var needsUsefulPosition = ctx.Fighter != null
                && ctx.Fighter.MP > 0;
            var actionSucceeded = ctx.Trace?.HasMarker(AdventurerDecisionMarker.ActionSucceeded) == true;
            var damageSucceeded = ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true;
            var offensiveProgress = HasOffensiveProgressForFlee(
                ctx.Breed,
                actionSucceeded,
                damageSucceeded);
            var allowTackleRiskForForcedProgress = forceActionOpening
                && ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && !actions.HasCurrentCellDirectDamage();

            if (needsUsefulPosition
                && !offensiveProgress
                && !actions.HasCurrentCellDirectDamage()
                && TryFollowAttackRoute(
                    ctx,
                    actions,
                    target,
                    allowTackleRiskForForcedProgress))
            {
                return true;
            }

            // When a turn has produced no action, opening a real cast this turn
            // is more useful than drifting to the safest generic end cell. This
            // notably prevents ranged summoners from hiding behind their own
            // summons while keeping every AP.
            if (needsUsefulPosition
                && forceActionOpening
                && ctx.Fighter.AP > 0
                && !offensiveProgress
                && !actions.HasCurrentCellDirectDamage())
            {
                Cell attackOpeningCell;
                string attackOpeningReason;
                if (AllowsDirectApproach(ctx, actions, forceActionOpening)
                    && TryFindDirectApproachCell(
                        ctx,
                        out attackOpeningCell,
                        out attackOpeningReason,
                        requireUsefulCast: true,
                        actions: actions,
                        target: target)
                    && attackOpeningCell != null
                    && actions.TryMoveToCell(
                        attackOpeningCell,
                        attackOpeningReason ?? "forced_attack_opening",
                        allowTackleRiskWithRemainingAp: true,
                        traceFailedMove: false))
                {
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} phase=forced_attack_opening cell={attackOpeningCell.Id}");
                    return true;
                }
            }

            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            if (breedPolicy != null && breedPolicy.ShouldHoldMeleeContact(ctx, actionSucceeded))
            {
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} hold_position reason=melee_commit_after_attack ap={ctx.Fighter?.AP ?? 0} mp={ctx.Fighter?.MP ?? 0}");
                if (ctx.Fighter?.Cell != null)
                    ctx.Trace.Move(ctx.Fighter.Cell.Id, "melee_commit_after_attack", true);
                return false;
            }

            var nearestEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter?.Cell);
            var enemiesThatCanReachAndAttack = CountEnemiesThatCanReachAndAttack(ctx, ctx.Fighter?.Cell);
            var forceLeaveEnemyContact = breedPolicy != null
                && breedPolicy.ShouldForceLeaveEnemyContact(
                    ctx,
                    nearestEnemyDistance,
                    ctx.Fighter?.MP ?? 0);
            var shouldLeaveEnemyContact = forceLeaveEnemyContact
                || ShouldLeaveEnemyContact(
                    offensiveProgress,
                    nearestEnemyDistance,
                    ctx.Fighter?.MP ?? 0);
            if (forceLeaveEnemyContact)
            {
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} force_leave_enemy_contact distance={nearestEnemyDistance} mp={ctx.Fighter?.MP ?? 0}");
            }
            var shouldFleeAfterAction = ShouldFleeAfterAction(
                    offensiveProgress,
                    enemiesThatCanReachAndAttack,
                    ctx.Fighter?.MP ?? 0)
                || shouldLeaveEnemyContact;
            if (needsUsefulPosition && shouldFleeAfterAction)
            {
                Cell fleeCell;
                string fleeReason;
                if (TryFindPostActionFleeCell(
                        ctx,
                        actions,
                        target,
                        forceLeaveEnemyContact ? 3 : -1,
                        out fleeCell,
                        out fleeReason)
                    && fleeCell != null
                    && actions.TryMoveToCell(
                        fleeCell,
                        "flee_after_attack",
                        allowTackleRiskWithRemainingAp: false,
                        traceFailedMove: false))
                {
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} phase=post_action_flee cell={fleeCell.Id} reason={fleeReason}");
                    return true;
                }

                ctx.Trace.Info("MovePolicy", $"{Name} phase=post_action_flee no_better_cell");
            }

            if (shouldLeaveEnemyContact)
            {
                Cell escapeCell;
                string escapeReason;
                if (TryFindNonFleeingSafeCell(
                        ctx,
                        forceLeaveEnemyContact ? 3 : -1,
                        out escapeCell,
                        out escapeReason)
                    && escapeCell != null
                    && actions.TryMoveToCell(
                        escapeCell,
                        "leave_enemy_contact",
                        allowTackleRiskWithRemainingAp: false,
                        traceFailedMove: false))
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} leave_enemy_contact cell={escapeCell.Id}");
                    return true;
                }

                ctx.Trace.Info("MovePolicy", $"{Name} no_escape_from_enemy_contact");

                // A narrow map can have no cell three squares away. The
                // ranged breed must still use any reachable cell that is
                // farther than the current contact cell, even if it is a
                // previous/reversal cell. The dedicated reason bypasses the
                // normal movement-history guard.
                if (forceLeaveEnemyContact
                    && TryFindEmergencyMovementCell(ctx, out escapeCell, out escapeReason)
                    && escapeCell != null
                    && actions.TryMoveToCell(
                        escapeCell,
                        "leave_enemy_contact",
                        allowTackleRiskWithRemainingAp: true,
                        traceFailedMove: false))
                {
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} emergency_contact_escape cell={escapeCell.Id} reason={escapeReason}");
                    return true;
                }
            }

            var choice = FindBestEndCell(ctx, needsUsefulPosition, actions);
            if (choice != null && ctx.Fighter != null)
            {
                var effectiveBand = GetEffectiveDistanceBand(ctx);
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} current_cell={ctx.Fighter.Cell?.Id ?? -1} chosen_final_cell={choice.Cell?.Id ?? -1} nearest_enemy_distance={choice.NearestEnemyDistance} preferred_max_distance={effectiveBand.Max} enemy_next_turn_reach={choice.EnemyNextTurnReach} survival_score={choice.Score:0.0} melee_commit={choice.MeleeCommit.ToString().ToLowerInvariant()} dominant_element={ctx.DominantElement}");

                if (ctx.Fighter.AP > 0)
                    ctx.Trace.Info("MovePolicy", $"{Name} unused_ap_accepted reason=final_cell_safety ap={ctx.Fighter.AP}");
            }

            if (needsUsefulPosition
                && choice != null
                && string.Equals(choice.Reason, "retreat", StringComparison.OrdinalIgnoreCase)
                && choice.FutureAttackOptions <= 0)
            {
                Cell progressCell;
                string progressReason;
                if (TryFindProgressCell(ctx, actions, out progressCell, out progressReason)
                    && progressCell != null
                    && actions.TryMoveToCell(
                        progressCell,
                        progressReason ?? "progress_reengage",
                        allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                        traceFailedMove: false))
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} progress_reengage before retreat cell={progressCell.Id}");
                    return true;
                }
            }

            if (choice != null && choice.Cell != null && ctx.Fighter != null && choice.Cell.Id != ctx.Fighter.Cell.Id)
            {
                var currentEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
                if (string.Equals(choice.Reason, "retreat", StringComparison.OrdinalIgnoreCase)
                    && currentEnemyDistance >= 0
                    && choice.NearestEnemyDistance >= 0
                    && choice.NearestEnemyDistance < currentEnemyDistance)
                {
                    Cell progressCell;
                    string progressReason;
                    if (TryFindProgressCell(ctx, actions, out progressCell, out progressReason)
                        && progressCell != null
                        && progressCell.Id != ctx.Fighter.Cell.Id
                        && actions.TryMoveToCell(
                            progressCell,
                            progressReason ?? "progress_reengage",
                            allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info(
                            "MovePolicy",
                            $"{Name} rejected closer retreat cell={choice.Cell.Id}; progress cell={progressCell.Id}");
                        return true;
                    }

                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} rejected closer retreat cell={choice.Cell.Id}; holding cell={ctx.Fighter.Cell.Id}");
                    ctx.Trace.Move(ctx.Fighter.Cell.Id, "hold_before_closer_retreat", true);
                    return false;
                }

                if (!CanSpendEndTurnMove(ctx, choice))
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} end cell={choice.Cell.Id} skipped reason={choice.Reason} ap={ctx.Fighter.AP}");

                    Cell approachCell;
                    string approachReason;
                    if (AllowsDirectApproach(ctx, actions, forceActionOpening)
                        && TryFindDirectApproachCell(
                            ctx,
                            out approachCell,
                            out approachReason,
                            actions: actions,
                            target: target)
                        && approachCell != null
                        && actions.TryMoveToCell(
                            approachCell,
                            approachReason,
                            allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info("MovePolicy", $"{Name} direct approach cell={approachCell.Id} reason={approachReason}");
                        return true;
                    }

                    ctx.Trace.Move(ctx.Fighter.Cell.Id, "hold_position", true);
                    return false;
                }

                ctx.Trace.Info("MovePolicy", $"{Name} end cell={choice.Cell.Id} score={choice.Score:0.0} reason={choice.Reason}");

                // The scoring selects a destination cell, but the runtime
                // vetoes moves on the full path (tackle, reversal, loops).
                // Try the best scored candidates in order instead of falling
                // straight to the safe fallback when the first one is vetoed.
                var attempts = BuildEndCellChoices(ctx, actions)
                    .Where(candidate => candidate.Cell.Id != ctx.Fighter.Cell.Id)
                    .OrderByDescending(candidate => candidate.Cell.Id == choice.Cell.Id)
                    .ThenByDescending(candidate => candidate.Score)
                    .ThenBy(candidate => candidate.MovementCost)
                    .ThenBy(candidate => candidate.Cell.Id)
                    .Take(4);

                foreach (var attempt in attempts)
                {
                    if (actions.TryMoveToCell(
                        attempt.Cell,
                        attempt.Reason,
                        allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                        traceFailedMove: false))
                        return true;

                    ctx.Trace.Info("MovePolicy", $"{Name} end move failed cell={attempt.Cell.Id} reason={attempt.Reason}, trying next candidate");
                }

                ctx.Trace.Info("MovePolicy", $"{Name} all end move candidates failed, trying safe fallback");
                return actions.EndTurnSafe(allowTackleRiskForForcedProgress);
            }

            if (choice != null && choice.Cell != null && ctx.Fighter != null)
            {
                if (choice.Cell.Id == ctx.Fighter.Cell.Id
                    && ctx.Fighter.AP > 0
                    && ctx.Fighter.MP > 0)
                {
                    if (forceActionOpening)
                    {
                        Cell approachCell;
                        string approachReason;
                        if (AllowsDirectApproach(ctx, actions, forceActionOpening)
                            && TryFindDirectApproachCell(
                                ctx,
                                out approachCell,
                                out approachReason,
                                requireUsefulCast: true,
                                actions: actions,
                                target: target)
                            && approachCell != null
                            && approachCell.Id != ctx.Fighter.Cell.Id
                            && actions.TryMoveToCell(
                                approachCell,
                                approachReason ?? "direct_approach",
                                allowTackleRiskWithRemainingAp: true,
                                traceFailedMove: false))
                        {
                            ctx.Trace.Info(
                                "MovePolicy",
                                $"{Name} leaves actionless cell={choice.Cell.Id} for approach cell={approachCell.Id}");
                            return true;
                        }
                    }

                    Cell progressCell;
                    string progressReason;
                    if (TryFindProgressCell(ctx, actions, out progressCell, out progressReason)
                        && progressCell != null
                        && progressCell.Id != ctx.Fighter.Cell.Id
                        && actions.TryMoveToCell(
                            progressCell,
                            progressReason ?? "progress_reengage",
                            allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info(
                            "MovePolicy",
                            $"{Name} leaves low-option cell={choice.Cell.Id} for progress cell={progressCell.Id}");
                        return true;
                    }

                    if (forceActionOpening)
                    {
                        Cell escapeCell;
                        string escapeReason;
                        if (TryFindNonFleeingSafeCell(ctx, -1, out escapeCell, out escapeReason)
                            && escapeCell != null
                            && escapeCell.Id != ctx.Fighter.Cell.Id
                            && actions.TryMoveToCell(
                                escapeCell,
                                escapeReason ?? "seek_action_opening",
                                allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                                traceFailedMove: false))
                        {
                            ctx.Trace.Info(
                                "MovePolicy",
                                $"{Name} leaves actionless cell={choice.Cell.Id} for cell={escapeCell.Id}");
                            return true;
                        }
                    }
                }

                if (IsUnsafeFinalCell(choice) && ctx.Fighter.CanMove())
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} current cell unsafe, trying safe fallback");
                    Cell safeCell;
                    string safeReason;
                    if (TryFindNonFleeingSafeCell(ctx, -1, out safeCell, out safeReason)
                        && actions.TryMoveToCell(
                            safeCell,
                            safeReason,
                            allowTackleRiskWithRemainingAp: allowTackleRiskForForcedProgress,
                            traceFailedMove: false))
                    {
                        return true;
                    }

                    ctx.Trace.Info("MovePolicy", $"{Name} no_non_flee_safe_cell");
                    Cell progressCell;
                    string progressReason;
                    if (TryFindProgressCell(ctx, actions, out progressCell, out progressReason)
                        && progressCell != null
                        && progressCell.Id != ctx.Fighter.Cell.Id
                        && actions.TryMoveToCell(
                            progressCell,
                            progressReason ?? "unsafe_cell_progress",
                            allowTackleRiskWithRemainingAp: true,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info(
                            "MovePolicy",
                            $"{Name} leaves unsafe cell for progress cell={progressCell.Id}");
                        return true;
                    }

                    Cell emergencyCell;
                    string emergencyReason;
                    if (TryFindEmergencyMovementCell(ctx, out emergencyCell, out emergencyReason)
                        && emergencyCell != null
                        && emergencyCell.Id != ctx.Fighter.Cell.Id
                        && actions.TryMoveToCell(
                            emergencyCell,
                            emergencyReason ?? "unsafe_cell_reposition",
                            allowTackleRiskWithRemainingAp: true,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info(
                            "MovePolicy",
                            $"{Name} leaves unsafe cell for emergency cell={emergencyCell.Id}");
                        return true;
                    }

                    if (actions.EndTurnSafe())
                        return true;
                }

                if (IsUnsafeFinalCell(choice))
                    ctx.Trace.Info("MovePolicy", $"{Name} hold_position no_safe_move reason={choice.Reason}");
                else
                    ctx.Trace.Move(ctx.Fighter.Cell.Id, choice.Reason, true);
                return false;
            }

            var fallbackBand = GetEffectiveDistanceBand(ctx);
            ctx.Trace.Info("MovePolicy", $"{Name} no scored end cell, fallback distance={fallbackBand.Min}-{fallbackBand.Max}");
            if (ctx.Breed == PlayableBreedEnum.Roublard)
            {
                return actions.EndTurnAtBestDistanceAvoidingOwnedBombWalls(target, fallbackBand.Min, fallbackBand.Max);
            }

            if (ctx.Fighter?.Cell != null)
                ctx.Trace.Move(ctx.Fighter.Cell.Id, "hold_position_no_proven_kite", true);
            return false;
        }

        private bool TryFollowAttackRoute(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            bool allowTackleRiskWithRemainingAp)
        {
            if (ctx?.Brain == null
                || ctx.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || target?.Cell == null)
            {
                return false;
            }

            var route = ctx.Brain.GetOrCreateFightState(
                AdventurerRouteState.FightStateKey,
                () => new AdventurerRouteState());
            Cell objective = null;
            if (route.HasObjective)
            {
                objective = GetMapCell(ctx, route.ObjectiveCellId);
                if (!IsValidAttackRouteObjective(ctx, actions, target, objective))
                {
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} route objective invalid cell={route.ObjectiveCellId}, clearing route");
                    route.Clear();
                    objective = null;
                }
            }

            if (objective == null
                && !TryFindAttackRouteObjective(ctx, actions, target, out objective))
            {
                return false;
            }

            if (!route.HasObjective)
            {
                route.SetObjective(target.Id, target.Cell.Id, objective.Id);
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} route objective set target={target.Id} cell={objective.Id}");
            }

            var objectiveDistance = (int)new MapPoint(ctx.Fighter.Cell)
                .ManhattanDistanceTo(new MapPoint(objective));
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var routeDistance = GetAttackRouteDistance(ctx, pathfinder, objective, objectiveDistance);
            route.RecordObjectiveDistance(routeDistance);
            if (route.ShouldReplanForNoProgress)
            {
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} route replan reason=no_meaningful_progress turns=2 objective={objective.Id}");
                route.Clear();
                objective = null;
                if (!TryFindAttackRouteObjective(ctx, actions, target, out objective))
                    return false;

                route.SetObjective(target.Id, target.Cell.Id, objective.Id);
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} route objective reset after no progress target={target.Id} cell={objective.Id}");
            }

            for (var routeAttempt = 0; routeAttempt < 2; routeAttempt++)
            {
                var path = pathfinder.FindPath(
                    ctx.Fighter.Cell.Id,
                    objective.Id,
                    false,
                    ctx.Fighter.MP);
                if (path != null
                    && !path.IsEmpty()
                    && path.EndCell != null
                    && path.EndCell.Id != ctx.Fighter.Cell.Id)
                {
                    var nextCell = path.EndCell;
                    if (CanVisitMovementCell(ctx, nextCell)
                        && actions.TryMoveToCell(
                            nextCell,
                            "attack_route_progress",
                            allowTackleRiskWithRemainingAp: allowTackleRiskWithRemainingAp,
                            traceFailedMove: false))
                    {
                        ctx.Trace.Info(
                            "MovePolicy",
                            $"{Name} route progress cell={nextCell.Id} objective={objective.Id} cost={path.MPCost}");
                        return true;
                    }

                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} route move failed cell={nextCell.Id}, replanning objective");
                }
                else
                {
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} route objective unreachable from={ctx.Fighter.Cell.Id} to={objective.Id}, replanning objective");
                }

                route.Clear();
                objective = null;
                if (routeAttempt == 0
                    && TryFindAttackRouteObjective(ctx, actions, target, out objective))
                {
                    route.SetObjective(target.Id, target.Cell.Id, objective.Id);
                    ctx.Trace.Info(
                        "MovePolicy",
                        $"{Name} route objective reset target={target.Id} cell={objective.Id}");
                    continue;
                }

                return false;
            }

            return false;
        }

        private static int GetAttackRouteDistance(
            AdventurerContext ctx,
            Pathfinder pathfinder,
            Cell objective,
            int fallbackDistance)
        {
            if (ctx?.Fighter?.Cell == null
                || ctx.Fighter.Fight?.Map?.Cells == null
                || pathfinder == null
                || objective == null)
            {
                return fallbackDistance;
            }

            var path = pathfinder.FindPath(
                ctx.Fighter.Cell.Id,
                objective.Id,
                false,
                ctx.Fighter.Fight.Map.Cells.Length);
            return path != null && !path.IsEmpty()
                ? path.MPCost
                : fallbackDistance;
        }

        private static Cell GetMapCell(AdventurerContext ctx, short cellId)
        {
            var map = ctx?.Fighter?.Fight?.Map;
            return map?.Cells != null
                && cellId >= 0
                && cellId < map.Cells.Length
                ? map.Cells[cellId]
                : null;
        }

        private bool IsValidAttackRouteObjective(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            Cell objective)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || target?.Cell == null
                || objective == null
                || !objective.Walkable
                || objective.NonWalkableDuringFight
                || IsTeamActivePortalCell(ctx, objective)
                || objective.Id != ctx.Fighter.Cell.Id && !ctx.Fighter.Fight.IsCellFree(objective))
            {
                return false;
            }

            return IsMechanicMovementCellAllowed(ctx, target, objective, postActionFlee: false)
                && CanCastUsefulAtTargetFromCell(ctx, actions, objective, target);
        }

        private bool TryFindAttackRouteObjective(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            out Cell objective)
        {
            objective = null;
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || target?.Cell == null)
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var maximumRouteMovement = fighter.Fight.Map.Cells.Length;
            var costs = ctx.AnalysisCache?.GetReachableCosts(
                fighter.Fight,
                fighter,
                maximumRouteMovement);
            var reachable = ctx.AnalysisCache?.GetReachablePoints(
                fighter.Fight,
                fighter,
                maximumRouteMovement);
            if (reachable == null)
            {
                IReadOnlyDictionary<short, int> fallbackCosts;
                reachable = pathfinder.FindReachableCellsWithCosts(
                    fighter.Position.Point,
                    maximumRouteMovement,
                    out fallbackCosts);
                costs = fallbackCosts;
            }

            var candidates = (reachable ?? new MapPoint[0])
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(cell => cell != null
                    && cell.Id != fighter.Cell.Id
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fighter.Fight.IsCellFree(cell)
                    && !IsTeamActivePortalCell(ctx, cell)
                    && CanVisitMovementCell(ctx, cell)
                    && CanCastUsefulAtTargetFromCell(ctx, actions, cell, target))
                .Select(cell =>
                {
                    int pathCost;
                    if (costs == null || !costs.TryGetValue(cell.Id, out pathCost))
                        return null;

                    var targetDistance = (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point);
                    double mechanicScore;
                    string mechanicReason;
                    if (!TryEvaluateMechanicMovementCell(
                        ctx,
                        target,
                        cell,
                        postActionFlee: false,
                        out mechanicScore,
                        out mechanicReason))
                    {
                        return null;
                    }

                    return new AttackRouteCellChoice(
                        cell,
                        pathCost,
                        targetDistance,
                        mechanicScore,
                        mechanicReason);
                })
                .Where(candidate => candidate != null)
                .ToList();

            if (candidates.Count == 0)
                return false;

            var pool = candidates
                .OrderBy(candidate => AttackRoutePriority(candidate.PathCost, fighter.MP))
                .ThenBy(candidate => MultiTurnPathCost(candidate.PathCost, fighter.MP))
                .ThenBy(candidate => candidate.TargetDistance)
                .ThenByDescending(candidate => candidate.MechanicScore)
                .ThenBy(candidate => candidate.Cell.Id)
                .Take(AttackRouteCandidateShortlist)
                .ToList();
            foreach (var candidate in pool)
            {
                candidate.SafetyScore = EvaluateFinalCell(
                    ctx,
                    candidate.Cell,
                    null,
                    candidate.PathCost,
                    true,
                    actions).Score;
            }

            var selectedCandidate = pool
                .OrderBy(candidate => AttackRoutePriority(candidate.PathCost, fighter.MP))
                .ThenBy(candidate => MultiTurnPathCost(candidate.PathCost, fighter.MP))
                .ThenByDescending(candidate => candidate.MechanicScore)
                .ThenByDescending(candidate => candidate.SafetyScore)
                .ThenBy(candidate => candidate.TargetDistance)
                .ThenBy(candidate => candidate.PathCost)
                .ThenBy(candidate => candidate.Cell.Id)
                .First();
            objective = selectedCandidate.Cell;
            if (!string.IsNullOrWhiteSpace(selectedCandidate.MechanicReason))
            {
                ctx.Trace.Info(
                    "MovePolicy",
                    $"{Name} mechanic route cell={objective.Id} score={selectedCandidate.MechanicScore:0.0} reason={selectedCandidate.MechanicReason}");
            }
            return objective != null;
        }

        internal static int AttackRoutePriority(int pathCost, int availableMp)
        {
            return pathCost <= Math.Max(0, availableMp) ? 0 : 1;
        }

        internal static int MultiTurnPathCost(int pathCost, int availableMp)
        {
            return AttackRoutePriority(pathCost, availableMp) == 0 ? 0 : pathCost;
        }

        private static bool CanCastUsefulAtTargetFromCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            Cell cell,
            FightActor target)
        {
            if (ctx?.Fighter == null || cell == null || target?.Cell == null)
                return false;

            var dominantSpells = ctx.AnalysisCache?.GetDominantElementSpellIds(
                () => BreedElementPriorityRegistry.GetDominantElementSpells(ctx))
                ?? new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));

            foreach (var spell in ctx.Fighter.Spells.Values.Where(spell => spell != null))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (semantic == null
                    || !semantic.TargetsEnemies
                    || !AdventurerActions.IsDirectOffensiveSpell(spell.Id, semantic)
                    || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                {
                    continue;
                }
                if (DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx.DominantElement,
                    dominantSpells,
                    spell.Id,
                    semantic))
                {
                    continue;
                }

                var canCast = actions != null
                    ? actions.CanCastOnCellFromCell(spell.Id, cell, target.Cell)
                    : CanSpellReachFromCell(ctx, cell, new MapPoint(cell), target, semantic);
                if (canCast
                    && (actions == null
                        || actions.WouldDamageHitTarget(spell.Id, target, target.Cell, cell)))
                {
                    if (actions != null
                        && actions.WouldHitAlly(spell.Id, target.Cell, cell))
                    {
                        continue;
                    }

                    return true;
                }
            }

            return false;
        }

        public double ScoreFinalCellOnly(AdventurerContext ctx, Cell cell, out string reason)
        {
            var score = EvaluateFinalCell(ctx, cell, null, 0, false);
            reason = score.Reason;
            return score.Score;
        }

        public bool TryPrepareAttackPosition(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
            {
                return false;
            }

            ctx.Trace?.RecordSharedMovementPolicyUse(
                ctx.Fighter.Id,
                Name,
                "pre-attack");

            if (!ctx.Fighter.CanMove())
            {
                ctx.Trace.Info("MovePolicy", $"{Name} pre_attack_position unavailable reason=cannot_move");
                return false;
            }

            if (actions.HasCurrentCellDirectDamage())
            {
                ctx.Trace.Info("MovePolicy", $"{Name} pre_attack_position current_cell_direct_damage");
                return false;
            }

            AdventurerSpellFacts movementSpell;
            var target = actions.SelectBestMovementTarget(out movementSpell);
            var targetIsEnemy = target != null && target.Team != ctx.Fighter.Team;
            Cell moveCell = null;
            string moveReason = null;
            var foundOpening = target != null
                && movementSpell != null
                && TryFindTargetProgressCell(
                    ctx,
                    actions,
                    target,
                    movementSpell,
                    out moveCell,
                    out moveReason);

            if (!foundOpening
                && targetIsEnemy
                && TryFindAttackPreparationCell(ctx, actions, out moveCell, out moveReason))
            {
                foundOpening = true;
            }

            if (!foundOpening
                && targetIsEnemy
                && TryFindSafeObjectiveCell(ctx, out moveCell, out moveReason))
            {
                foundOpening = true;
            }

            if (!foundOpening
                && targetIsEnemy
                && TryFindProgressCell(ctx, actions, out moveCell, out moveReason))
            {
                foundOpening = true;
            }

            if (!foundOpening
                && targetIsEnemy
                && TryFindReengageCell(ctx, out moveCell, out moveReason))
            {
                foundOpening = true;
            }

            if (!foundOpening
                || moveCell == null
                || moveCell.Id == ctx.Fighter.Cell.Id
                || !actions.TryMoveToCell(moveCell, moveReason ?? "common attack-position setup"))
            {
                ctx.Trace.Info("MovePolicy", $"{Name} pre_attack_position unavailable");
                return false;
            }

            ctx.Trace.Info(
                "MovePolicy",
                $"{Name} pre_attack_position cell={moveCell.Id} reason={moveReason}");
            ctx.Refresh();
            return true;
        }

        public bool TryFindEmergencyMovementCell(AdventurerContext ctx, out Cell cell, out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var currentDistance = DistanceToNearestEnemy(ctx, fighter.Cell);
            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var forceLeaveContact = breedPolicy != null
                && breedPolicy.ShouldForceLeaveEnemyContact(
                    ctx,
                    currentDistance,
                    fighter.MP);
            var minimumEscapeDistance = forceLeaveContact ? 3 : -1;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var allChoices = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null
                    && candidate.Id != fighter.Cell.Id
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && fighter.Fight.IsCellFree(candidate)
                    && !IsTeamActivePortalCell(ctx, candidate))
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    return ToEndCellChoice(
                        candidate,
                        EvaluateFinalCell(ctx, candidate, null, movementCost, true),
                        movementCost);
                })
                .Where(candidateChoice => candidateChoice != null
                    && candidateChoice.NearestEnemyDistance >= 0)
                .ToList();

            if (forceLeaveContact)
            {
                // Keep the normal three-cell ranged band whenever possible.
                // If the map cannot provide it, choose a reachable cell that
                // is strictly farther than the current cell instead of
                // accepting contact or passing with movement points left.
                var strictChoices = allChoices
                    .Where(candidateChoice => candidateChoice.NearestEnemyDistance >= minimumEscapeDistance)
                    .ToList();
                if (strictChoices.Count > 0)
                    allChoices = strictChoices;
                else
                    allChoices = allChoices
                        .Where(candidateChoice => candidateChoice.NearestEnemyDistance > currentDistance)
                        .ToList();
            }

            if (allChoices.Count == 0)
                return false;

            var choices = allChoices
                .Where(candidateChoice => CanVisitMovementCell(ctx, candidateChoice.Cell))
                .ToList();
            var usedVisitedCellFallback = choices.Count == 0;
            if (usedVisitedCellFallback)
                choices = allChoices;

            var nearbyChoices = currentDistance >= 0
                ? choices.Where(choice => choice.NearestEnemyDistance <= currentDistance + 3).ToList()
                : choices;
            var selectedChoice = (nearbyChoices.Count > 0 ? nearbyChoices : choices)
                .OrderByDescending(entry => entry.Score)
                .ThenByDescending(entry => entry.FutureAttackOptions)
                .ThenBy(entry => entry.NearestEnemyDistance)
                .ThenBy(entry => entry.MovementCost)
                .ThenBy(entry => entry.Cell.Id)
                .FirstOrDefault();

            if (selectedChoice == null)
                return false;

            cell = selectedChoice.Cell;
            reason = usedVisitedCellFallback
                ? "emergency_reposition_unproven"
                : "emergency_reposition";
            return true;
        }

        public bool IsUnsafeFinalCell(AdventurerContext ctx, Cell cell, out double score, out string reason)
        {
            var finalCell = EvaluateFinalCell(ctx, cell, null, 0, false);
            score = finalCell.Score;
            reason = finalCell.Reason;
            return IsUnsafeFinalCell(finalCell);
        }

        private bool CanSpendEndTurnMove(AdventurerContext ctx, EndCellChoice choice)
        {
            if (ctx?.Fighter == null || choice == null)
                return false;

            if (ctx.Breed == PlayableBreedEnum.Eliotrope
                && ctx.Fighter.AP > 0
                && ctx.Fighter.Cell != null
                && !IsCurrentCellThreatened(ctx))
            {
                var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
                var band = GetEffectiveDistanceBand(ctx);
                var currentAlreadySafe = currentDistance >= band.Min && currentDistance <= band.Max;
                var choiceStillSafe = choice.NearestEnemyDistance >= band.Min && choice.NearestEnemyDistance <= band.Max;
                if (currentAlreadySafe && choiceStillSafe)
                {
                    ctx.Trace.Info("MovePolicy", $"{Name} end move rejected reason=eliotrope_keep_safe_portal_cell ap={ctx.Fighter.AP}");
                    return false;
                }
            }

            if (ctx.Fighter.AP > 0
                && ctx.Fighter.Cell != null
                && choice.NearestEnemyDistance > GetEffectiveDistanceBand(ctx).Max
                && DistanceToNearestEnemy(ctx, ctx.Fighter.Cell) >= GetEffectiveDistanceBand(ctx).Max
                && choice.NearestEnemyDistance > DistanceToNearestEnemy(ctx, ctx.Fighter.Cell))
            {
                ctx.Trace.Info("MovePolicy", $"{Name} end move rejected reason=too_far_no_cast_no_flee ap={ctx.Fighter.AP}");
                return false;
            }

            if (ctx.Breed != PlayableBreedEnum.Ouginak)
                return true;

            if (ctx.Fighter.AP <= 0)
                return true;

            if (IsCurrentCellThreatened(ctx))
                return true;

            if (choice.Score >= 0d && choice.EnemyNextTurnReach <= 0)
                return true;

            return string.Equals(choice.Reason, "retreat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(choice.Reason, "line_of_sight_break", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsCurrentCellThreatened(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.Cell != null
                && CountEnemiesThatCanReachAndAttack(ctx, ctx.Fighter.Cell) > 0;
        }

        public bool AllowsControlledProgressMove(
            AdventurerContext ctx,
            AdventurerActions actions,
            Cell candidate)
        {
            if (ctx?.Fighter == null
                || ctx.Fighter.Cell == null
                || candidate == null
                || candidate.Id == ctx.Fighter.Cell.Id)
            {
                return false;
            }

            var currentAttackOptions = CountUsefulAttackOptions(ctx, actions, ctx.Fighter.Cell);
            var candidateAttackOptions = CountUsefulAttackOptions(ctx, actions, candidate);
            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var candidateDistance = DistanceToNearestEnemy(ctx, candidate);
            var hardMeleeDanger = IsHardMeleeDanger(
                ctx,
                CountEnemiesThatCanReachMelee(ctx, candidate));
            var candidateWithinPreferredBand = candidateDistance >= 0
                && candidateDistance <= GetEffectiveDistanceBand(ctx).Max;

            return IsControlledProgressMove(
                currentAttackOptions,
                candidateAttackOptions,
                currentDistance,
                candidateDistance,
                hardMeleeDanger,
                AllowsEnemyContact)
                || IsControlledReposition(
                    IsCurrentCellThreatened(ctx),
                    hardMeleeDanger,
                    candidateWithinPreferredBand,
                    currentDistance,
                    candidateDistance,
                    ctx.Fighter.MP);
        }

        private static bool HasEliotropePortalSetupThisTurn(AdventurerContext ctx)
        {
            if (ctx?.Trace?.Entries == null)
                return false;

            for (var index = ctx.Trace.Entries.Count - 1; index >= 0; index--)
            {
                var entry = ctx.Trace.Entries[index];
                if (entry == null)
                    continue;

                if (entry.Contains("portal setup spell#"))
                    return true;

                if (entry.Contains("turn_start"))
                    return false;
            }

            return false;
        }

        private static bool HasEliotropePortalManagementMoveThisTurn(AdventurerContext ctx)
        {
            if (ctx?.Trace?.Entries == null)
                return false;

            for (var index = ctx.Trace.Entries.Count - 1; index >= 0; index--)
            {
                var entry = ctx.Trace.Entries[index];
                if (entry == null)
                    continue;

                if (entry.Contains("portal management move"))
                    return true;

                if (entry.Contains("turn_start"))
                    return false;
            }

            return false;
        }

        public bool AllowsAggressiveFallback(AdventurerCombatRole role)
        {
            return AllowsEnemyContact
                || role == AdventurerCombatRole.MeleeBruiser
                || role == AdventurerCombatRole.Tank;
        }

        public int GetEffectiveMinDistance(AdventurerContext ctx)
        {
            return GetEffectiveDistanceBand(ctx).Min;
        }

        public int GetEffectiveMaxDistance(AdventurerContext ctx)
        {
            return GetEffectiveDistanceBand(ctx).Max;
        }

        public static AdventurerMovementPolicy Create(
            PlayableBreedEnum breed,
            string name,
            int preferredMinDistance,
            int preferredMaxDistance,
            bool allowsEnemyContact,
            double engageWeight,
            double safetyWeight,
            double allySpacingWeight)
        {
            return new AdventurerMovementPolicy
            {
                Breed = breed,
                Name = name,
                PreferredMinDistance = preferredMinDistance,
                PreferredMaxDistance = preferredMaxDistance,
                AllowsEnemyContact = allowsEnemyContact,
                EngageWeight = engageWeight,
                SafetyWeight = safetyWeight,
                AllySpacingWeight = allySpacingWeight
            };
        }

        internal void SetPreferredBand(int preferredMinDistance, int preferredMaxDistance)
        {
            PreferredMinDistance = preferredMinDistance;
            PreferredMaxDistance = preferredMaxDistance;
        }

        internal void SetAllySpacingWeight(double allySpacingWeight)
        {
            AllySpacingWeight = allySpacingWeight;
        }

        private FinalCellScore EvaluateFinalCell(AdventurerContext ctx, Cell cell, AdventurerCandidate candidate, int movementCost, bool allowReengageBonus = true, AdventurerActions actions = null)
        {
            var distance = DistanceToNearestEnemy(ctx, cell);
            var meleeCommit = IsAllowedMeleeCommit(ctx, candidate, distance, cell);
            var adjacentEnemies = CountActorsAtDistance(ctx?.Enemies, cell, 1);
            var enemiesThatCanReach = CountEnemiesThatCanReachAndAttack(ctx, cell);
            var enemiesThatCanReachMelee = CountEnemiesThatCanReachMelee(ctx, cell);
            var rangedLineOfSight = CountDangerousRangedLineOfSight(ctx, cell);
            var protectedCell = IsProtectedByAllyOrMark(ctx, cell);
            var futureAttackOptions = CountUsefulAttackOptions(ctx, actions, cell);
            var futureCast = futureAttackOptions > 0;
            var currentThreatened = ctx?.Fighter != null && CountEnemiesThatCanReachAndAttack(ctx, ctx.Fighter.Cell) > 0;
            var currentDistance = DistanceToNearestEnemy(ctx, ctx?.Fighter?.Cell);

            var score = 0d;
            var reason = "setup_position";

            if (distance >= 0)
            {
                var outside = DistanceOutsideBand(ctx, distance);
                if (outside == 0)
                {
                    score += PreferredBandBonus;
                    reason = "safe_range";
                }
                else
                {
                    score -= outside * 28d;
                    reason = distance < GetEffectiveDistanceBand(ctx).Min ? "retreat" : "setup_position";
                }
            }

            if (adjacentEnemies > 0 && !meleeCommit)
            {
                score -= adjacentEnemies * AdjacentEnemyHardPenalty * Math.Max(1d, SafetyWeight / 10d);
                reason = "retreat";
            }

            if (adjacentEnemies > 0 && meleeCommit)
            {
                score += 85d;
                reason = IsLethal(candidate) ? "lethal_commit" : "melee_commit";
            }

            var hardMeleeDanger = IsHardMeleeDanger(ctx, enemiesThatCanReachMelee);
            if (hardMeleeDanger && !meleeCommit)
            {
                score -= enemiesThatCanReachMelee * ReachAndAttackPenalty * Math.Max(1d, SafetyWeight / 12d);
                reason = "retreat";
            }

            if (rangedLineOfSight > 0)
            {
                score -= rangedLineOfSight * RangedLineOfSightPenalty;
                if (!currentThreatened)
                    reason = "line_of_sight_break";
            }

            var effectiveBand = GetEffectiveDistanceBand(ctx);
            if (allowReengageBonus && currentDistance > effectiveBand.Max && distance >= 0 && !currentThreatened && rangedLineOfSight == 0 && !meleeCommit)
            {
                if (distance > currentDistance)
                {
                    score -= (distance - currentDistance + 1) * TooFarFurtherAwayPenalty;
                    reason = "reengage";
                }
                else if (distance < currentDistance)
                {
                    score += Math.Min(140d, (currentDistance - distance) * TooFarCloserBonus);
                    if (distance > effectiveBand.Max || string.Equals(reason, "setup_position", StringComparison.OrdinalIgnoreCase))
                        reason = "reengage";
                }
            }

            if (protectedCell)
            {
                score += ProtectedCellBonus;
                reason = "blocker";
            }

            if (futureCast)
                score += FutureCastBonus + Math.Min(4, futureAttackOptions - 1) * 12d;

            if (IsTeamActivePortalCell(ctx, cell))
            {
                score -= OwnedPortalEndCellPenalty;
                reason = "avoid_portal_cell";
            }

            // Ending the turn on a cell that sits on an ally-to-enemy
            // sightline blocks that ally's casts for the whole turn. Penalize
            // per blocked sightline so the AI picks the least-blocking cell
            // (often the side column of a corridor) instead of standing in
            // the master's line of fire.
            var blockedSightlines = AdventurerSightlineAdvisor.CountBlockedAllySightlines(ctx, cell);
            if (blockedSightlines > 0)
            {
                score -= blockedSightlines * BlocksAllySightlinePenalty;
                reason = "blocks_ally_sight";
            }

            // Projected enemy damage replaces the boolean "threatened" view:
            // two cells reached by the same enemy count are not equally
            // dangerous, and a small reposition that halves the incoming
            // damage is worth taking even inside the preferred band.
            //
            // Normalisation: projected damage for one turn is a few percent
            // of total life, so the signal is scaled against a 3-turn
            // survival window instead of raw life. A cell that concentrates
            // the full enemy output for three turns is lethal and gets the
            // hard penalty; a move that halves the incoming output earns a
            // real bonus that competes with the re-engage bonus scale.
            if (ctx?.Fighter != null && SafetyWeight > 0d)
            {
                var victim = ctx.Fighter;
                var currentThreat = EnemyIntentEstimator.EstimateThreat(ctx, victim);
                var cellThreat = EnemyIntentEstimator.EstimateThreatAtCell(ctx, victim, cell);
                var currentDamage = currentThreat.TotalDamage;
                var cellDamage = cellThreat.TotalDamage;
                var turnBudget = Math.Max(120, (victim.LifePoints + victim.Stats.Shield.TotalSafe) / 3);

                var lethality = Math.Min(1d, cellDamage / (double)turnBudget);
                if (cellDamage > 0)
                {
                    score -= lethality * 90d * Math.Max(1d, SafetyWeight / 10d);
                    if (string.Equals(reason, "setup_position", StringComparison.OrdinalIgnoreCase))
                        reason = "incoming_damage";
                }

                var damageDelta = currentDamage - cellDamage;
                if (damageDelta > 0)
                {
                    // Halving the incoming output approaches the full bonus.
                    var relativeGain = currentDamage > 0
                        ? damageDelta / (double)currentDamage
                        : 0d;
                    score += Math.Min(48d, relativeGain * 60d) * Math.Max(1d, SafetyWeight / 12d);
                    if (relativeGain >= 0.5d)
                        reason = "reduce_incoming_damage";
                }
                else if (damageDelta < 0 && currentDamage > 0)
                {
                    var relativeLoss = -damageDelta / (double)currentDamage;
                    score -= Math.Min(36d, relativeLoss * 45d);
                }
            }

            score -= AdjacentAllyPenalty(ctx, cell);
            score += AirAllyCoverageBonus(ctx, cell);
            score -= movementCost * 6d;

            var flipDirection = distance >= 0 && currentDistance >= 0
                ? (distance < currentDistance
                    ? AdventurerMoveDirection.Approach
                    : distance > currentDistance
                        ? AdventurerMoveDirection.Retreat
                        : AdventurerMoveDirection.Lateral)
                : AdventurerMoveDirection.None;
            // A retreat under contact or threat is plain kiting, never a flip.
            var defensiveRetreat = flipDirection == AdventurerMoveDirection.Retreat
                && (currentThreatened || adjacentEnemies > 0);
            if (!defensiveRetreat && IsDirectionFlip(ctx, flipDirection, currentDistance))
                score -= DirectionFlipPenalty;

            return new FinalCellScore(cell, score, reason, distance, currentThreatened, enemiesThatCanReach, enemiesThatCanReachMelee, hardMeleeDanger, futureAttackOptions, meleeCommit, effectiveBand.Min);
        }

        private static double AirAllyCoverageBonus(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Breed != PlayableBreedEnum.Eniripsa
                || ctx.DominantElement != AdventurerElement.Air
                || cell == null
                || ctx.Allies == null)
                return 0d;

            var bonus = 0d;
            var cellPoint = new MapPoint(cell);
            foreach (var ally in ctx.Allies)
            {
                if (ally == null || !ally.IsAlive() || ally.Cell == null || ally.MaxLifePoints <= 0)
                    continue;

                var distance = cellPoint.ManhattanDistanceTo(ally.Position.Point);
                if (distance <= 2)
                    bonus += 16d;
                else if (distance <= 4)
                    bonus += 8d;

                if (ally.LifePoints < ally.MaxLifePoints)
                {
                    if (distance <= 2)
                        bonus += 12d;
                    else if (distance <= 4)
                        bonus += 6d;
                }
            }

            return Math.Min(72d, bonus);
        }

        public bool TryFindReengageCell(AdventurerContext ctx, out Cell cell, out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null || ctx.Fighter.Cell == null || !ctx.Fighter.CanMove())
                return false;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var choice = FindBestEndCell(ctx, true);
            var choiceOpensUsefulCast = choice?.Cell != null && CanCastUsefulNextTurn(ctx, choice.Cell);
            if (currentDistance > GetEffectiveDistanceBand(ctx).Max
                && choice != null
                && choice.NearestEnemyDistance > currentDistance)
            {
                return false;
            }

            if (choice == null
                || choice.Cell == null
                || choice.Cell.Id == ctx.Fighter.Cell.Id
                || currentDistance < 0
                || choice.NearestEnemyDistance < 0
                || choice.NearestEnemyDistance >= currentDistance && !choiceOpensUsefulCast
                || IsUnsafeFinalCell(choice))
            {
                return false;
            }

            double rawScore;
            string rawReason;
            if (IsUnsafeFinalCell(ctx, choice.Cell, out rawScore, out rawReason) && !choice.MeleeCommit)
                return false;

            cell = choice.Cell;
            reason = string.Equals(choice.Reason, "setup_position", StringComparison.OrdinalIgnoreCase)
                ? "reengage"
                : choice.Reason;
            return true;
        }

        public bool TryFindDirectApproachCell(
            AdventurerContext ctx,
            out Cell cell,
            out string reason,
            bool requireUsefulCast = false,
            AdventurerActions actions = null,
            FightActor target = null)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var currentDistance = DistanceToNearestEnemy(ctx, fighter.Cell);
            if (currentDistance < 0)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null
                    && candidate.Id != fighter.Cell.Id
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && fighter.Fight.IsCellFree(candidate)
                    && !IsTeamActivePortalCell(ctx, candidate)
                    && (target == null
                        || IsMechanicMovementCellAllowed(ctx, target, candidate, postActionFlee: false))
                    && CanVisitMovementCell(ctx, candidate))
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost);
                    var opensLine = ctx.Enemies != null
                        && ctx.Enemies.Any(enemy => enemy != null
                            && enemy.IsAlive()
                            && enemy.Cell != null
                            && fighter.Fight.CanBeSeen(candidate, enemy.Cell, false, fighter));
                    var opensUsefulCast = actions != null && target != null
                        ? CanCastUsefulAtTargetFromCell(ctx, actions, candidate, target)
                        : CanCastUsefulNextTurn(ctx, candidate);
                    var reducesDistance = score.NearestEnemyDistance >= 0
                        && score.NearestEnemyDistance < currentDistance;
                    var safe = IsCellSafeFromEnemyAttackNextTurn(ctx, candidate)
                        || AllowsEnemyContact
                        || !score.HardMeleeDanger;

                    if (!safe)
                        return null;

                    return new
                    {
                        Cell = candidate,
                        Cost = movementCost,
                        Score = score.Score,
                        OpensLine = opensLine,
                        OpensUsefulCast = opensUsefulCast,
                        ReducesDistance = reducesDistance,
                        Approaches = reducesDistance || opensUsefulCast,
                        Distance = score.NearestEnemyDistance
                    };
                })
                .Where(candidate => candidate != null)
                .Where(candidate => ShouldUseDirectApproach(requireUsefulCast, candidate.OpensUsefulCast))
                .OrderByDescending(candidate => candidate.Approaches)
                .ThenByDescending(candidate => candidate.OpensUsefulCast)
                .ThenByDescending(candidate => candidate.ReducesDistance)
                .ThenByDescending(candidate => candidate.OpensLine)
                .ThenByDescending(candidate => candidate.OpensLine ? 0 : candidate.Cost)
                .ThenBy(candidate => candidate.Distance)
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.Cost)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "direct_approach";
            return true;
        }

        public bool TryFindProgressCell(AdventurerContext ctx, out Cell cell, out string reason)
        {
            return TryFindProgressCell(ctx, null, out cell, out reason);
        }

        public bool TryFindProgressCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            out Cell cell,
            out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || ctx.Fighter.Cell == null || !ctx.Fighter.CanMove())
                return false;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var currentAttackOptions = CountUsefulAttackOptions(ctx, actions, ctx.Fighter.Cell);
            if (currentDistance < 0)
                return false;

            var fighter = ctx.Fighter;
            var target = actions?.SelectBestEnemy();
            var attackOpeningCells = fighter.Fight.Map.Cells
                .Where(candidate => candidate != null
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && (candidate.Id == fighter.Cell.Id || fighter.Fight.IsCellFree(candidate))
                    && CountUsefulAttackOptions(ctx, actions, candidate) > 0)
                .OrderBy(candidate => (ctx.Enemies ?? new List<FightActor>())
                    .Where(enemy => enemy != null && enemy.Cell != null && enemy.IsAlive())
                    .Select(enemy => new MapPoint(candidate).ManhattanDistanceTo(enemy.Position.Point))
                    .DefaultIfEmpty(uint.MaxValue)
                    .Min())
                .ThenBy(candidate => candidate.Id)
                .ToList();
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var currentPreparationDistance = DistanceToNearestAttackOpening(
                ctx,
                pathfinder,
                fighter.Cell,
                attackOpeningCells,
                -1);
            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null && point.CellId >= 0 && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null && candidate.Id != fighter.Cell.Id)
                .Where(candidate => target == null
                    || IsMechanicMovementCellAllowed(ctx, target, candidate, postActionFlee: false))
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost);
                    return ToEndCellChoice(candidate, score, movementCost);
                })
                .Where(candidate => candidate != null)
                .Where(candidate => !IsTeamActivePortalCell(ctx, candidate.Cell))
                .Where(candidate => IsCellSafeFromEnemyAttackNextTurn(ctx, candidate.Cell)
                    || candidate.MeleeCommit
                    || !candidate.HardMeleeDanger)
                .Where(candidate => !IsHardMeleeDanger(ctx, candidate.EnemyMeleeReach) || candidate.MeleeCommit)
                .Where(candidate => IsLineOfSightRouteProgress(
                    currentAttackOptions,
                    candidate.FutureAttackOptions,
                    currentPreparationDistance,
                    DistanceToNearestAttackOpening(ctx, pathfinder, candidate.Cell, attackOpeningCells, -1),
                    currentDistance,
                    candidate.NearestEnemyDistance)
                    || IsShortRangeApproachProgress(
                        ctx.Breed,
                        currentAttackOptions,
                        candidate.FutureAttackOptions,
                        currentDistance,
                        candidate.NearestEnemyDistance))
                .Where(candidate => CanVisitMovementCell(ctx, candidate.Cell))
                .OrderByDescending(candidate => candidate.FutureAttackOptions)
                .ThenBy(candidate => candidate.FutureAttackOptions > 0 ? 0 : candidate.MovementCost)
                .ThenBy(candidate => DistanceOutsideBand(ctx, candidate.NearestEnemyDistance))
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => new MapPoint(candidate.Cell).ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(candidate => candidate.Cell.Id)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "progress_reengage";
            return true;
        }

        public bool TryFindTargetProgressCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            AdventurerSpellFacts spellFacts,
            out Cell cell,
            out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || target?.Cell == null
                || spellFacts?.Semantic == null
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var semantic = spellFacts.Semantic;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var targetOpeningCells = fighter.Fight.Map.Cells
                .Where(candidate => candidate != null
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && (candidate.Id == fighter.Cell.Id || fighter.Fight.IsCellFree(candidate))
                    && CanUseSpellFromCell(ctx, actions, candidate, target, spellFacts))
                .OrderBy(candidate => new MapPoint(candidate).ManhattanDistanceTo(target.Position.Point))
                .ToList();
            var currentCanAct = CanUseSpellFromCell(ctx, actions, fighter.Cell, target, spellFacts);
            if (currentCanAct)
                return false;

            var currentDistance = new MapPoint(fighter.Cell).ManhattanDistanceTo(target.Position.Point);
            var currentPreparationDistance = DistanceToNearestAttackOpening(
                ctx,
                pathfinder,
                fighter.Cell,
                targetOpeningCells,
                -1);
            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null && point.CellId >= 0 && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null && candidate.Id != fighter.Cell.Id)
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost, true, actions);
                    var candidateCanAct = CanUseSpellFromCell(ctx, actions, candidate, target, spellFacts);
                    var candidateDistance = new MapPoint(candidate).ManhattanDistanceTo(target.Position.Point);
                    var candidatePreparationDistance = DistanceToNearestAttackOpening(
                        ctx,
                        pathfinder,
                        candidate,
                        targetOpeningCells,
                        -1);
                    return new TargetProgressChoice(
                        candidate,
                        score,
                        movementCost,
                        candidateCanAct,
                        candidateDistance,
                        candidatePreparationDistance,
                        IsLineOfSightRouteProgress(
                            0,
                            candidateCanAct ? 1 : 0,
                            currentPreparationDistance,
                            candidatePreparationDistance,
                            (int)currentDistance,
                            (int)candidateDistance));
                })
                .Where(candidate => candidate != null)
                .Where(candidate => !IsTeamActivePortalCell(ctx, candidate.Cell))
                .Where(candidate => IsCellSafeFromEnemyAttackNextTurn(ctx, candidate.Cell)
                    || candidate.MeleeCommit
                    || !candidate.HardMeleeDanger)
                .Where(candidate => !IsHardMeleeDanger(ctx, candidate.EnemyMeleeReach) || candidate.MeleeCommit)
                .Where(candidate => candidate.ProvesProgress)
                .Where(candidate => CanVisitMovementCell(ctx, candidate.Cell))
                .OrderByDescending(candidate => candidate.CanAct)
                .ThenBy(candidate => candidate.PreparationDistance)
                .ThenByDescending(candidate => candidate.CanAct ? 0 : candidate.MovementCost)
                .ThenBy(candidate => candidate.DistanceToTarget)
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.Cell.Id)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "target_progress";
            return true;
        }

        public bool TryFindAttackPreparationCell(AdventurerContext ctx, out Cell cell, out string reason)
        {
            return TryFindAttackPreparationCell(ctx, null, out cell, out reason);
        }

        public bool TryFindAttackPreparationCell(AdventurerContext ctx, AdventurerActions actions, out Cell cell, out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            // This method is only called after the real action planner failed
            // to validate a current-cell attack. Do not trust the cheap range
            // estimate here: it can say "cast ready" while server validation
            // still rejects the spell because of LOS, zone or spell rules.
            var currentAttackOptions = 0;

            var attackOpeningCells = fighter.Fight.Map.Cells
                .Where(candidate => candidate != null
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && (candidate.Id == fighter.Cell.Id || fighter.Fight.IsCellFree(candidate))
                    && CountUsefulAttackOptions(ctx, actions, candidate) > 0)
                .OrderBy(candidate => new MapPoint(candidate).ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(candidate => DistanceToNearestEnemy(ctx, candidate))
                .ToList();
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var currentPreparationDistance = DistanceToNearestAttackOpening(
                ctx,
                pathfinder,
                fighter.Cell,
                attackOpeningCells,
                -1);

            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null && candidate.Id != fighter.Cell.Id)
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost, true, actions);
                    return ToEndCellChoice(candidate, score, movementCost);
                })
                .Where(candidate => candidate != null)
                .Where(candidate => !IsTeamActivePortalCell(ctx, candidate.Cell))
                .Where(candidate =>
                {
                    var candidatePreparationDistance = DistanceToNearestAttackOpening(
                        ctx,
                        pathfinder,
                        candidate.Cell,
                        attackOpeningCells,
                        -1);
                    var improvesAttackPlan = IsLineOfSightRouteProgress(
                        currentAttackOptions,
                        candidate.FutureAttackOptions,
                        currentPreparationDistance,
                        candidatePreparationDistance,
                        DistanceToNearestEnemy(ctx, fighter.Cell),
                        candidate.NearestEnemyDistance)
                        || IsShortRangeApproachProgress(
                            ctx.Breed,
                            currentAttackOptions,
                            candidate.FutureAttackOptions,
                            DistanceToNearestEnemy(ctx, fighter.Cell),
                            candidate.NearestEnemyDistance);
                    var hardDanger = candidate.HardMeleeDanger && !candidate.MeleeCommit;
                    var cellIsSafe = IsCellSafeFromEnemyAttackNextTurn(ctx, candidate.Cell);
                    return IsAttackPreparationAllowed(
                        improvesAttackPlan,
                        cellIsSafe,
                        hardDanger,
                        AllowsEnemyContact,
                        candidate.MovementCost < fighter.MP);
                })
                .Where(candidate => CanVisitMovementCell(ctx, candidate.Cell))
                .OrderByDescending(candidate => candidate.FutureAttackOptions)
                .ThenBy(candidate => candidate.FutureAttackOptions > 0 ? 0 : candidate.MovementCost)
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => new MapPoint(candidate.Cell).ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(candidate => candidate.Cell.Id)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "attack_preparation";
            return true;
        }

        public bool TryFindSafeObjectiveCell(AdventurerContext ctx, out Cell cell, out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var currentDistance = DistanceToNearestEnemy(ctx, fighter.Cell);
            var currentHasLine = ctx.Enemies != null
                && ctx.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && fighter.Fight.CanBeSeen(fighter.Cell, enemy.Cell, false, fighter));
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));

            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null
                    && candidate.Id != fighter.Cell.Id
                    && !IsTeamActivePortalCell(ctx, candidate)
                    && CanVisitMovementCell(ctx, candidate))
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost);
                    var hasLine = ctx.Enemies != null
                        && ctx.Enemies.Any(enemy => enemy != null
                            && enemy.IsAlive()
                            && enemy.Cell != null
                            && fighter.Fight.CanBeSeen(candidate, enemy.Cell, false, fighter));
                    var opensLine = !currentHasLine && hasLine;
                    var reducesDistance = currentDistance >= 0
                        && score.NearestEnemyDistance >= 0
                        && score.NearestEnemyDistance < currentDistance;
                    var safe = IsCellSafeFromEnemyAttackNextTurn(ctx, candidate)
                        || AllowsEnemyContact
                        || !score.HardMeleeDanger;
                    if ((!opensLine && !reducesDistance) || !safe)
                        return null;

                    return new ObjectiveCellChoice(
                        candidate,
                        score.Score,
                        score.FutureAttackOptions,
                        opensLine,
                        reducesDistance,
                        movementCost);
                })
                .Where(candidate => candidate != null)
                .OrderByDescending(candidate => candidate.FutureAttackOptions)
                .ThenByDescending(candidate => candidate.ReducesDistance)
                .ThenByDescending(candidate => candidate.OpensLine)
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.MovementCost)
                .ThenBy(candidate => candidate.Cell.Id)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "safe_attack_objective";
            return true;
        }

        private EndCellChoice FindBestEndCell(AdventurerContext ctx, bool preferUsefulReposition = false, AdventurerActions actions = null)
        {
            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || ctx.Fighter.Cell == null)
                return null;

            var fighter = ctx.Fighter;
            var current = EvaluateFinalCell(ctx, fighter.Cell, null, 0, true, actions);
            if (!fighter.CanMove())
                return ToEndCellChoice(fighter.Cell, current);

            var choices = BuildEndCellChoices(ctx, actions);

            if (choices.Count == 0)
                return ToEndCellChoice(fighter.Cell, current);

            var effectiveBand = GetEffectiveDistanceBand(ctx);
            if (current.NearestEnemyDistance > effectiveBand.Max)
            {
                var completedReengage = choices
                    .Where(choice => IsSafeCompletedReengage(
                        current.NearestEnemyDistance,
                        effectiveBand.Min,
                        effectiveBand.Max,
                        choice.NearestEnemyDistance,
                        IsUnsafeFinalCell(choice)))
                    .OrderByDescending(choice => choice.FutureAttackOptions)
                    .ThenByDescending(choice => choice.Score)
                    .ThenBy(choice => choice.MovementCost)
                    .ThenBy(choice => choice.Cell.Id)
                    .FirstOrDefault();
                if (completedReengage != null)
                    return completedReengage;

                // When the preferred band is not reachable this turn, keep
                // using the safe route that gets closest to it. A high blocker
                // bonus must not stop an approach early with MP still unused.
                var closestSafeApproach = choices
                    .Where(choice => IsSafeReengageProgress(
                        current.NearestEnemyDistance,
                        effectiveBand.Min,
                        effectiveBand.Max,
                        choice.NearestEnemyDistance,
                        IsUnsafeFinalCell(choice)))
                    .OrderBy(choice => choice.NearestEnemyDistance)
                    .ThenByDescending(choice => choice.FutureAttackOptions)
                    .ThenByDescending(choice => choice.Score)
                    .ThenByDescending(choice => choice.MovementCost)
                    .ThenBy(choice => choice.Cell.Id)
                    .FirstOrDefault();
                if (closestSafeApproach != null)
                {
                    ctx.Trace?.Info(
                        "MovePolicy",
                        $"{Name} reengage_partial_best cell={closestSafeApproach.Cell.Id} nearest_enemy_distance={closestSafeApproach.NearestEnemyDistance} movement_cost={closestSafeApproach.MovementCost}");
                    return closestSafeApproach;
                }
            }

            if (preferUsefulReposition)
            {
                var usefulChoice = choices
                    .Where(choice => choice.Cell.Id != fighter.Cell.Id)
                    .Where(choice => IsUsefulReposition(ctx, current, choice))
                    .OrderByDescending(choice => choice.FutureAttackOptions)
                    .ThenBy(choice => choice.FutureAttackOptions > 0 ? 0 : choice.MovementCost)
                    .ThenBy(choice => DistanceOutsideBand(ctx, choice.NearestEnemyDistance))
                    .ThenByDescending(choice => choice.Score)
                    .ThenBy(choice => new MapPoint(choice.Cell).ManhattanDistanceTo(fighter.Position.Point))
                    .ThenBy(choice => choice.Cell.Id)
                    .FirstOrDefault();

                if (usefulChoice != null)
                    return usefulChoice;

                if (ShouldAvoidSafeScoreFallback(current.CurrentCellThreatened, current.FutureAttackOptions))
                    return ToEndCellChoice(fighter.Cell, current);

                // Do not hold a sterile cell with AP left: fall through so a
                // cell that opens a cast next turn can be picked instead.
                if (!current.CurrentCellThreatened
                    && (ctx.Fighter.AP <= 0 || current.FutureAttackOptions > 0))
                    return ToEndCellChoice(fighter.Cell, current);
            }

            var cells = choices
                .OrderByDescending(choice => choice.Score)
                .ThenBy(choice => new MapPoint(choice.Cell).ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(choice => choice.Cell.Id)
                .FirstOrDefault();

            if (cells.Cell.Id == fighter.Cell.Id)
                return cells;

            var requiredGain = current.Score < 0d ? 0d : 45d;
            return cells.Score >= current.Score + requiredGain
                ? cells
                : ToEndCellChoice(fighter.Cell, current);
        }

        internal static bool IsSafeCompletedReengage(
            int currentDistance,
            int preferredMin,
            int preferredMax,
            int candidateDistance,
            bool unsafeCell)
        {
            return !unsafeCell
                && currentDistance > preferredMax
                && candidateDistance >= preferredMin
                && candidateDistance <= preferredMax;
        }

        internal static bool IsSafeReengageProgress(
            int currentDistance,
            int preferredMin,
            int preferredMax,
            int candidateDistance,
            bool unsafeCell)
        {
            return !unsafeCell
                && currentDistance > preferredMax
                && candidateDistance >= preferredMin
                && candidateDistance > preferredMax
                && candidateDistance < currentDistance;
        }

        private List<EndCellChoice> BuildEndCellChoices(AdventurerContext ctx, AdventurerActions actions)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.Fight == null || fighter.Cell == null)
                return new List<EndCellChoice>();

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var target = actions?.SelectBestEnemy();
            return GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Concat(new[] { fighter.Position.Point })
                .Where(point => point != null && point.CellId >= 0 && point.CellId < fighter.Fight.Map.Cells.Length)
                .GroupBy(point => point.CellId)
                .Select(group => fighter.Fight.Map.Cells[group.Key])
                .Where(cell => cell != null)
                .Where(cell => cell.Id == fighter.Cell.Id
                    || target == null
                    || IsMechanicMovementCellAllowed(ctx, target, cell, postActionFlee: false))
                .Select(cell =>
                {
                    var movementCost = 0;
                    if (cell.Id != fighter.Cell.Id
                        && !TryGetCachedMovementCost(ctx, pathfinder, fighter, cell, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, cell, null, movementCost, true, actions);
                    return ToEndCellChoice(cell, score, movementCost);
                })
                .Where(choice => choice != null)
                .Where(choice => choice.Cell.Id == fighter.Cell.Id || !IsTeamActivePortalCell(ctx, choice.Cell))
                .Where(choice => IsEndCellSelectable(
                    choice.Cell.Id == fighter.Cell.Id,
                    CanVisitMovementCell(ctx, choice.Cell)))
                .ToList();
        }

        private static EndCellChoice ToEndCellChoice(Cell cell, FinalCellScore score, int movementCost = 0)
        {
            return new EndCellChoice(
                cell,
                score.Score,
                score.Reason,
                score.NearestEnemyDistance,
                score.EnemyNextTurnReach,
                score.EnemyMeleeReach,
                score.HardMeleeDanger,
                score.FutureAttackOptions,
                score.MeleeCommit,
                score.PreferredMinDistance,
                movementCost);
        }

        private static bool IsDirectionFlip(AdventurerContext ctx, AdventurerMoveDirection direction, int currentDistance)
        {
            if (ctx?.Brain == null || direction == AdventurerMoveDirection.None)
                return false;

            var history = ctx.Brain.GetOrCreateFightState(
                AdventurerMovementHistory.FightStateKey,
                () => new AdventurerMovementHistory());
            return history.IsDirectionFlip(direction, currentDistance);
        }

        private static bool CanVisitMovementCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Brain == null || cell == null)
                return true;

            var history = ctx.Brain.GetOrCreateFightState(
                AdventurerMovementHistory.FightStateKey,
                () => new AdventurerMovementHistory());
            return history.CanVisit(cell.Id);
        }

        private bool IsMechanicMovementCellAllowed(
            AdventurerContext ctx,
            FightActor target,
            Cell cell,
            bool postActionFlee)
        {
            double score;
            string reason;
            return TryEvaluateMechanicMovementCell(
                ctx,
                target,
                cell,
                postActionFlee,
                out score,
                out reason);
        }

        private bool TryEvaluateMechanicMovementCell(
            AdventurerContext ctx,
            FightActor target,
            Cell cell,
            bool postActionFlee,
            out double score,
            out string reason)
        {
            score = 0d;
            reason = null;
            if (ctx == null)
                return true;

            var advisor = AdventurerMechanicRegistry.Instance.Resolve(ctx.Breed)
                as IBreedMechanicMovementAdvisor;
            if (advisor == null)
                return true;

            var evaluation = advisor.EvaluateMovementCell(ctx, cell, target, postActionFlee);
            if (evaluation == null)
                return true;

            score = evaluation.Score;
            reason = evaluation.Reason;
            return evaluation.Accepted;
        }

        public static bool IsEndCellSelectable(bool isCurrentCell, bool canVisit)
        {
            return isCurrentCell || canVisit;
        }

        public static bool ShouldAvoidSafeScoreFallback(bool currentCellThreatened, int currentFutureAttackOptions)
        {
            return currentCellThreatened && currentFutureAttackOptions <= 0;
        }

        public static bool ShouldLeaveEnemyContact(bool actionSucceeded, int nearestEnemyDistance, int remainingMp)
        {
            return actionSucceeded && nearestEnemyDistance == 1 && remainingMp > 0;
        }

        public static bool ShouldFleeAfterAction(
            bool actionSucceeded,
            int enemiesThatCanReachAndAttackCurrentCell,
            int remainingMp)
        {
            return actionSucceeded
                && enemiesThatCanReachAndAttackCurrentCell > 0
                && remainingMp > 0;
        }

        internal static bool HasOffensiveProgressForFlee(
            PlayableBreedEnum breed,
            bool actionSucceeded,
            bool damageSucceeded)
        {
            var requiresDamage = breed == PlayableBreedEnum.Eliotrope
                || breed == PlayableBreedEnum.Ecaflip;
            return actionSucceeded && (!requiresDamage || damageSucceeded);
        }

        private bool TryFindPostActionFleeCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int requiredMinimumEnemyDistance,
            out Cell cell,
            out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || ctx.Fighter.Cell == null
                || !ctx.Fighter.CanMove())
            {
                return false;
            }

            var fighter = ctx.Fighter;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var choices = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null
                    && candidate.Id != fighter.Cell.Id
                    && candidate.Walkable
                    && !candidate.NonWalkableDuringFight
                    && fighter.Fight.IsCellFree(candidate)
                    && !IsTeamActivePortalCell(ctx, candidate)
                    && CanVisitMovementCell(ctx, candidate)
                    && (requiredMinimumEnemyDistance < 0
                        || DistanceToNearestEnemy(ctx, candidate) >= requiredMinimumEnemyDistance)
                    && IsMechanicMovementCellAllowed(ctx, target, candidate, postActionFlee: true))
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    double mechanicScore;
                    string mechanicReason;
                    if (!TryEvaluateMechanicMovementCell(
                        ctx,
                        target,
                        candidate,
                        postActionFlee: true,
                        out mechanicScore,
                        out mechanicReason))
                    {
                        return null;
                    }

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost, false, actions);
                    return new PostActionFleeChoice(
                        candidate,
                        movementCost,
                        score,
                        CountEnemiesThatCanReachAndAttack(ctx, candidate),
                        mechanicScore,
                        mechanicReason);
                })
                .Where(candidateChoice => candidateChoice != null)
                // Survival comes first. If every reachable cell is still exposed,
                // the least-dangerous one is still better than staying in contact.
                .OrderBy(candidateChoice => candidateChoice.EnemiesThatCanReachAndAttack)
                .ThenBy(candidateChoice => candidateChoice.Score.HardMeleeDanger ? 1 : 0)
                .ThenByDescending(candidateChoice => candidateChoice.MechanicScore)
                .ThenByDescending(candidateChoice => candidateChoice.Score.NearestEnemyDistance)
                .ThenByDescending(candidateChoice => candidateChoice.MovementCost)
                .ThenByDescending(candidateChoice => candidateChoice.Score.Score)
                .ThenBy(candidateChoice => candidateChoice.Cell.Id)
                .ToList();

            var selectedFleeChoice = choices.FirstOrDefault();
            if (selectedFleeChoice == null)
                return false;

            cell = selectedFleeChoice.Cell;
            reason = selectedFleeChoice.EnemiesThatCanReachAndAttack == 0
                ? "safe_next_turn"
                : "partial_escape_least_danger";
            if (!string.IsNullOrWhiteSpace(selectedFleeChoice.MechanicReason))
                reason += ":" + selectedFleeChoice.MechanicReason;
            return true;
        }

        private bool IsUsefulReposition(AdventurerContext ctx, FinalCellScore current, EndCellChoice candidate)
        {
            if (ctx?.Fighter == null || current == null || candidate == null || candidate.Cell == null)
                return false;

            if (IsUnsafeFinalCell(candidate))
                return false;

            if (current.NearestEnemyDistance < 0
                || candidate.NearestEnemyDistance < 0
                || candidate.NearestEnemyDistance >= current.NearestEnemyDistance)
            {
                return false;
            }

            var currentAttackOptions = CountUsefulAttackOptions(ctx, ctx.Fighter.Cell);
            var candidateAttackOptions = candidate.FutureAttackOptions;
            var currentCanPlayNext = currentAttackOptions > 0;

            if (current.NearestEnemyDistance < GetEffectiveDistanceBand(ctx).Max && currentCanPlayNext)
                return false;

            return candidateAttackOptions > currentAttackOptions
                || currentAttackOptions <= 0
                    && candidateAttackOptions <= 0
                    && candidate.NearestEnemyDistance < current.NearestEnemyDistance;
        }

        private static int DistanceToNearestAttackOpening(
            AdventurerContext ctx,
            Pathfinder pathfinder,
            Cell cell,
            IEnumerable<Cell> attackOpeningCells,
            int maximumMovement)
        {
            if (pathfinder == null || cell == null || attackOpeningCells == null)
                return int.MaxValue;

            var cache = ctx?.AnalysisCache;
            var fighterId = ctx?.Fighter?.Id ?? 0d;
            var best = int.MaxValue;
            var any = false;
            foreach (var candidate in attackOpeningCells)
            {
                if (candidate == null)
                    continue;

                any = true;
                if (candidate.Id == cell.Id)
                    return 0;

                // A real path always costs at least the Manhattan distance, so
                // once the running best is reached no farther opening can
                // improve it and its pathfinding can be skipped entirely.
                var manhattan = (long)new MapPoint(cell).ManhattanDistanceTo(new MapPoint(candidate));
                if (manhattan >= best)
                    continue;

                int cost;
                if (cache == null
                    || !cache.TryGetPathCost(fighterId, cell.Id, candidate.Id, maximumMovement, out cost))
                {
                    cost = pathfinder.FindPath(cell.Id, candidate.Id, false, maximumMovement)?.MPCost ?? int.MaxValue;
                    cache?.SetPathCost(fighterId, cell.Id, candidate.Id, maximumMovement, cost);
                }

                if (cost < best)
                    best = cost;
            }

            return any ? best : int.MaxValue;
        }

        public static bool IsAttackPositionProgress(
            int currentAttackOptions,
            int candidateAttackOptions,
            int currentDistanceToTarget,
            int candidateDistanceToTarget)
        {
            if (candidateAttackOptions > currentAttackOptions)
                return true;

            return currentAttackOptions <= 0
                && candidateAttackOptions <= 0
                && currentDistanceToTarget >= 0
                && candidateDistanceToTarget >= 0
                && candidateDistanceToTarget < currentDistanceToTarget;
        }

        public static bool IsControlledProgressMove(
            int currentAttackOptions,
            int candidateAttackOptions,
            int currentDistanceToTarget,
            int candidateDistanceToTarget,
            bool hardMeleeDanger,
            bool allowsEnemyContact)
        {
            if (hardMeleeDanger && !allowsEnemyContact)
                return false;

            return IsAttackPositionProgress(
                currentAttackOptions,
                candidateAttackOptions,
                currentDistanceToTarget,
                candidateDistanceToTarget);
        }

        public static bool IsControlledReposition(
            bool currentCellThreatened,
            bool hardMeleeDanger,
            bool candidateWithinPreferredBand,
            int currentDistanceToTarget,
            int candidateDistanceToTarget,
            int movementBudget)
        {
            if (!currentCellThreatened
                || hardMeleeDanger
                || !candidateWithinPreferredBand
                || currentDistanceToTarget < 0
                || candidateDistanceToTarget < 0)
            {
                return false;
            }

            return candidateDistanceToTarget
                <= currentDistanceToTarget + Math.Max(1, movementBudget);
        }

        public static bool IsAttackPreparationAllowed(
            bool improvesAttackPlan,
            bool cellIsSafe,
            bool hardMeleeDanger,
            bool allowsEnemyContact,
            bool hasRetreatMovement = false)
        {
            return improvesAttackPlan
                && (cellIsSafe
                    || allowsEnemyContact
                    || !hardMeleeDanger);
        }

        public static bool IsShortRangeApproachProgress(
            PlayableBreedEnum breed,
            int currentAttackOptions,
            int candidateAttackOptions,
            int currentDistanceToTarget,
            int candidateDistanceToTarget)
        {
            return breed == PlayableBreedEnum.Iop
                && currentAttackOptions <= 0
                && candidateAttackOptions <= 0
                && currentDistanceToTarget >= 0
                && candidateDistanceToTarget >= 0
                && candidateDistanceToTarget < currentDistanceToTarget;
        }

        public static bool IsLineOfSightRouteProgress(
            int currentAttackOptions,
            int candidateAttackOptions,
            int currentPathToAttackOpening,
            int candidatePathToAttackOpening,
            int currentDistanceToTarget,
            int candidateDistanceToTarget)
        {
            if (candidateAttackOptions > currentAttackOptions)
                return true;

            if (candidatePathToAttackOpening < currentPathToAttackOpening
                && candidatePathToAttackOpening < int.MaxValue)
            {
                return true;
            }

            return currentAttackOptions <= 0
                && candidateAttackOptions <= 0
                && candidatePathToAttackOpening < int.MaxValue
                && currentDistanceToTarget >= 0
                && candidateDistanceToTarget >= 0
                && candidateDistanceToTarget < currentDistanceToTarget;
        }

        private bool TryFindNonFleeingSafeCell(
            AdventurerContext ctx,
            int requiredMinimumEnemyDistance,
            out Cell cell,
            out string reason)
        {
            cell = null;
            reason = null;

            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || ctx.Fighter.Cell == null || !ctx.Fighter.CanMove())
                return false;

            var fighter = ctx.Fighter;
            var currentDistance = DistanceToNearestEnemy(ctx, fighter.Cell);
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var choice = GetCachedReachablePoints(ctx, pathfinder, fighter)
                .Where(point => point != null && point.CellId >= 0 && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(candidate => candidate != null && candidate.Id != fighter.Cell.Id)
                .Select(candidate =>
                {
                    int movementCost;
                    if (!TryGetCachedMovementCost(ctx, pathfinder, fighter, candidate, out movementCost))
                        return null;

                    var score = EvaluateFinalCell(ctx, candidate, null, movementCost);
                    return ToEndCellChoice(candidate, score, movementCost);
                })
                .Where(candidate => candidate != null)
                .Where(candidate => !IsTeamActivePortalCell(ctx, candidate.Cell))
                .Where(candidate => CanVisitMovementCell(ctx, candidate.Cell))
                .Where(candidate => !IsUnsafeFinalCell(candidate))
                .Where(candidate => requiredMinimumEnemyDistance < 0
                    || candidate.NearestEnemyDistance >= requiredMinimumEnemyDistance)
                .Where(candidate => currentDistance <= GetEffectiveDistanceBand(ctx).Max
                    || candidate.NearestEnemyDistance <= currentDistance)
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => DistanceOutsideBand(ctx, candidate.NearestEnemyDistance))
                .ThenBy(candidate => new MapPoint(candidate.Cell).ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(candidate => candidate.Cell.Id)
                .FirstOrDefault();

            if (choice == null)
                return false;

            cell = choice.Cell;
            reason = "safe_non_flee";
            return true;
        }

        private int DistanceOutsideBand(AdventurerContext ctx, int distance)
        {
            var band = GetEffectiveDistanceBand(ctx);
            if (distance < band.Min)
                return band.Min - distance;
            if (distance > band.Max)
                return distance - band.Max;
            return 0;
        }

        private DistanceBand GetEffectiveDistanceBand(AdventurerContext ctx)
        {
            var min = Math.Max(1, PreferredMinDistance);
            var max = Math.Max(min, PreferredMaxDistance);
            var attacks = ctx?.Fighter?.Spells?.Values
                ?.Where(spell => spell != null && spell.CurrentSpellLevel != null)
                .Select(spell => new { Spell = spell, Semantic = SpellSemanticCache.Get(spell) })
                .Where(entry => entry.Semantic != null
                    && AdventurerActions.IsDirectOffensiveSpell(entry.Spell.Id, entry.Semantic))
                .ToList();

            if (attacks != null && attacks.Count > 0)
            {
                min = Math.Max(1, attacks.Min(entry => Math.Max(1, entry.Semantic.MinRange)));
                max = Math.Max(min, attacks.Max(entry => Math.Max(1, entry.Semantic.Range)));
            }

            return new DistanceBand(min, max);
        }

        private bool IsAllowedMeleeCommit(AdventurerContext ctx, AdventurerCandidate candidate, int distance, Cell cell)
        {
            if (distance != 1)
            {
                // A ranged damage candidate may commit to a cell that enemies can
                // reach next turn, provided no enemy is already adjacent to it (no
                // immediate melee danger). The candidate itself is a damage spell
                // that is castable from this cell, so it carries its own attack
                // value; without this allowance ranged/summon classes refuse any
                // cell under next-turn threat and wander instead of attacking. Idle
                // positioning passes a null candidate and stays conservative.
                return candidate != null
                    && candidate.IsDamage
                    && cell != null
                    && CountActorsAtDistance(ctx?.Enemies, cell, 1) == 0;
            }

            if (ctx?.Trace?.HasMarker(AdventurerDecisionMarker.ActionSucceeded) == true)
                return false;

            if (IsLethal(candidate))
                return true;

            if (ctx?.Fighter != null && ctx.Fighter.Stats.Shield.TotalSafe > 0)
                return true;

            if (candidate != null && cell != null && CanCastUsefulNextTurn(ctx, cell))
                return true;

            if (!AllowsEnemyContact)
                return false;

            if (candidate == null)
                return ctx?.Fighter != null && ctx.Fighter.AP <= 0;

            return candidate.IsDamage
                && candidate.EstimatedDamage >= Math.Max(120, candidate.TargetMaxLifePoints / 4);
        }

        private static bool IsWeakShortRangeMove(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null || !candidate.IsDamage)
                return false;

            var targetLife = candidate.TargetLifePoints > 0 ? candidate.TargetLifePoints : candidate.Target?.LifePoints ?? 0;
            var usefulDamage = targetLife > 0 ? Math.Min(candidate.EstimatedDamage, targetLife) : candidate.EstimatedDamage;
            if (usefulDamage >= 150)
                return false;

            return true;
        }

        private static bool IsShortRangeCandidate(AdventurerCandidate candidate)
        {
            return candidate?.Semantic != null
                && candidate.Semantic.Range <= 3
                && candidate.Semantic.TargetsEnemies;
        }

        private static bool IsKitingTool(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            var semantic = candidate.Semantic;
            return candidate.IsMovement
                || candidate.IsControl
                || semantic != null && (semantic.HasCapability(SpellCapability.Pushes)
                    || semantic.HasCapability(SpellCapability.Repels)
                    || semantic.HasCapability(SpellCapability.Teleports)
                    || semantic.HasCapability(SpellCapability.SwitchesPosition)
                    || semantic.HasCapability(SpellCapability.Invisibility)
                    || semantic.HasCapability(SpellCapability.DebuffsMp)
                    || semantic.HasCapability(SpellCapability.StealsMp));
        }

        public static bool IsCellSafeFromEnemyAttackNextTurn(AdventurerContext ctx, Cell cell)
        {
            return CountEnemiesThatCanReachAndAttack(ctx, cell) == 0;
        }

        public static bool IsHardMeleeDanger(
            PlayableBreedEnum breed,
            int enemiesAbleToReachMelee,
            int currentLife,
            int maximumLife,
            int shield)
        {
            if (enemiesAbleToReachMelee <= 0)
                return false;

            var tank = breed == PlayableBreedEnum.Sacrieur
                || breed == PlayableBreedEnum.Feca
                || breed == PlayableBreedEnum.Ouginak;
            var healthyOrProtected = shield > 0
                || maximumLife > 0 && currentLife * 2 > maximumLife;
            return !tank || enemiesAbleToReachMelee >= 3 || !healthyOrProtected;
        }

        private bool IsHardMeleeDanger(AdventurerContext ctx, int enemiesAbleToReachMelee)
        {
            if (ctx?.Fighter == null)
                return enemiesAbleToReachMelee > 0;

            if (AllowsEnemyContact)
            {
                var healthyOrProtected = ctx.Fighter.Stats.Shield.TotalSafe > 0
                    || ctx.Fighter.MaxLifePoints > 0
                        && ctx.Fighter.LifePoints * 2 > ctx.Fighter.MaxLifePoints;
                return enemiesAbleToReachMelee >= 3 || !healthyOrProtected;
            }

            return IsHardMeleeDanger(
                ctx.Breed,
                enemiesAbleToReachMelee,
                ctx.Fighter.LifePoints,
                ctx.Fighter.MaxLifePoints,
                ctx.Fighter.Stats.Shield.TotalSafe);
        }

        private static int CountEnemiesThatCanReachAndAttack(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return 0;

            // The count is a pure function of the board state: memoize it so
            // repeated evaluations of the same cell (one per candidate and one
            // for the current cell at every replan) cost a single lookup.
            var cache = ctx.AnalysisCache;
            int cachedCount;
            if (cache != null && cache.TryGetThreatCount(cell.Id, out cachedCount))
                return cachedCount;

            var count = ctx.Enemies.Count(enemy =>
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive())
                    return false;

                return CanEnemyReachAndAttackCell(ctx, enemy, cell);
            });
            cache?.SetThreatCount(cell.Id, count);
            return count;
        }

        private static bool CanEnemyReachAndAttackCell(AdventurerContext ctx, FightActor enemy, Cell targetCell)
        {
            if (ctx?.Fighter?.Fight == null
                || enemy?.Cell == null
                || targetCell == null
                || !CanEnemyAttackOnNextTurn(enemy))
            {
                return false;
            }

            var cache = ctx.AnalysisCache;
            bool cachedThreat;
            if (cache != null && cache.TryGetThreat(enemy.Id, targetCell.Id, out cachedThreat))
                return cachedThreat;

            var threatened = CanEnemyReachAndAttackCellCore(ctx, enemy, targetCell);
            cache?.SetThreat(enemy.Id, targetCell.Id, threatened);
            return threatened;
        }

        private static bool CanEnemyReachAndAttackCellCore(AdventurerContext ctx, FightActor enemy, Cell targetCell)
        {
            var cache = ctx.AnalysisCache;
            var attackSpells = cache != null
                ? cache.GetEnemyAttackSpells(enemy.Id, () => GetKnownSpells(enemy)
                    .Where(spell => spell != null
                        && spell.CurrentSpellLevel != null
                        && spell.CurrentSpellLevel.ApCost <= EstimateEnemyApBudget(enemy))
                    .Select(spell => new
                    {
                        Spell = spell,
                        Semantic = SpellSemanticCache.Get(spell)
                    })
                    .Where(entry => entry.Semantic != null
                        && entry.Semantic.TargetsEnemies
                        && (entry.Semantic.IsAttack || entry.Semantic.IsControl || entry.Semantic.IsDebuff))
                    .ToList())
                : GetKnownSpells(enemy)
                    .Where(spell => spell != null
                        && spell.CurrentSpellLevel != null
                        && spell.CurrentSpellLevel.ApCost <= EstimateEnemyApBudget(enemy))
                    .Select(spell => new
                    {
                        Spell = spell,
                        Semantic = SpellSemanticCache.Get(spell)
                    })
                    .Where(entry => entry.Semantic != null
                        && entry.Semantic.TargetsEnemies
                        && (entry.Semantic.IsAttack || entry.Semantic.IsControl || entry.Semantic.IsDebuff))
                    .ToList();

            if (attackSpells.Count == 0)
                return false;

            var fight = ctx.Fighter.Fight;
            var mpBudget = EstimateEnemyMpBudget(enemy);
            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(fight, enemy));
            var reachablePoints = cache?.GetReachablePoints(fight, enemy, mpBudget)
                ?? pathfinder.FindReachableCells(enemy.Position.Point, mpBudget);
            var reachableCells = reachablePoints
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fight.Map.Cells.Length)
                .Select(point => fight.Map.Cells[point.CellId])
                .Where(sourceCell => sourceCell != null)
                .GroupBy(sourceCell => sourceCell.Id)
                .Select(group => group.First());

            foreach (var sourceCell in reachableCells)
            {
                var sourcePoint = new MapPoint(sourceCell);
                var targetPoint = new MapPoint(targetCell);
                foreach (var entry in attackSpells)
                {
                    var semantic = entry.Semantic;
                    var distance = sourcePoint.ManhattanDistanceTo(targetPoint);
                    if (distance < semantic.MinRange || distance > Math.Max(1, semantic.Range))
                        continue;

                    if (semantic.CastInLine && !sourcePoint.IsOnSameLine(targetPoint))
                        continue;

                    if (semantic.CastInDiagonal && !sourcePoint.IsOnSameDiagonal(targetPoint))
                        continue;

                    if (!semantic.NeedsLos
                        || fight.CanBeSeen(sourceCell, targetCell, false, enemy))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int CountEnemiesThatCanReachMelee(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return 0;

            var point = new MapPoint(cell);
            return ctx.Enemies.Count(enemy =>
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive() || !CanEnemyAttackOnNextTurn(enemy))
                    return false;

                var distance = enemy.Position.Point.ManhattanDistanceTo(point);
                return distance <= EstimateEnemyMeleeReach(enemy);
            });
        }

        private static int EstimateEnemyMeleeReach(FightActor enemy)
        {
            if (enemy == null)
                return 1;

            var movementBonus = 0;
            foreach (var spell in GetKnownSpells(enemy))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (semantic != null && (semantic.HasCapability(SpellCapability.Teleports)
                    || semantic.HasCapability(SpellCapability.Pulls)
                    || semantic.HasCapability(SpellCapability.Attracts)
                    || semantic.HasCapability(SpellCapability.SwitchesPosition)
                    || semantic.HasCapability(SpellCapability.BuffsMp)))
                {
                    movementBonus = Math.Max(movementBonus, Math.Min(4, Math.Max(2, semantic.Range / 2)));
                }
            }

            return EstimateEnemyMpBudget(enemy) + movementBonus + 1;
        }

        private int CountDangerousRangedLineOfSight(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || ctx.Enemies == null || cell == null)
                return 0;

            var cellPoint = new MapPoint(cell);
            return ctx.Enemies.Count(enemy =>
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive())
                    return false;

                if (!CanEnemyAttackOnNextTurn(enemy))
                    return false;

                var attackRange = EstimateEnemyAttackRange(enemy);
                if (attackRange < 4)
                    return false;

                var distance = enemy.Position.Point.ManhattanDistanceTo(cellPoint);
                return distance <= enemy.MP + attackRange
                    && ctx.Fighter.Fight.CanBeSeen(enemy.Cell, cell, false, ctx.Fighter);
            });
        }

        private static int EstimateEnemyAttackRange(FightActor enemy)
        {
            if (enemy == null)
                return 1;

            var range = 1;
            foreach (var spell in GetKnownSpells(enemy))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (semantic != null && semantic.TargetsEnemies && (semantic.IsAttack || semantic.IsControl || semantic.IsDebuff))
                    range = Math.Max(range, Math.Max(1, semantic.Range));
            }

            return range;
        }

        private static bool CanEnemyAttackOnNextTurn(FightActor enemy)
        {
            return EstimateEnemyApBudget(enemy) > 0;
        }

        private static int EstimateEnemyApBudget(FightActor enemy)
        {
            if (enemy == null)
                return 0;

            var ap = enemy.Stats?[PlayerFields.AP] as StatsAP;
            return Math.Max(0, ap != null ? ap.TotalMax : enemy.AP);
        }

        private static int EstimateEnemyMpBudget(FightActor enemy)
        {
            if (enemy == null)
                return 0;

            var mp = enemy.Stats?[PlayerFields.MP] as StatsMP;
            return Math.Max(0, mp != null ? mp.TotalMax : enemy.MP);
        }

        private static IEnumerable<Spell> GetKnownSpells(FightActor actor)
        {
            var characterFighter = actor as CharacterFighter;
            if (characterFighter?.Character?.Spells != null)
                return characterFighter.Character.Spells.GetSpells().Where(spell => spell != null);

            return actor?.Spells?.Values.Where(spell => spell != null) ?? Enumerable.Empty<Spell>();
        }

        private static bool CanCastUsefulNextTurn(AdventurerContext ctx, Cell cell)
        {
            return CountUsefulAttackOptions(ctx, cell) > 0;
        }

        private static int CountUsefulAttackOptions(AdventurerContext ctx, Cell cell)
        {
            return CountUsefulAttackOptions(ctx, null, cell);
        }

        private static int CountUsefulAttackOptions(AdventurerContext ctx, AdventurerActions actions, Cell cell)
        {
            if (ctx?.Fighter == null || ctx.Enemies == null || cell == null)
                return 0;

            var fight = ctx.Fighter.Fight;
            if (fight == null)
                return 0;

            var point = new MapPoint(cell);
            var options = 0;
            var dominantSpells = ctx.AnalysisCache?.GetDominantElementSpellIds(
                () => BreedElementPriorityRegistry.GetDominantElementSpells(ctx))
                ?? new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            foreach (var spell in ctx.Fighter.Spells.Values.Where(spell => spell != null))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (semantic == null
                    || !semantic.TargetsEnemies
                    || !AdventurerActions.IsDirectOffensiveSpell(spell.Id, semantic)
                    || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                    continue;
                if (DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx.DominantElement,
                    dominantSpells,
                    spell.Id,
                    semantic))
                    continue;

                if (AdventurerActions.IsSelfCenteredDamageSpell(semantic))
                {
                    if (actions != null
                        && actions.CanCastOnCellFromCell(spell.Id, cell, cell)
                        && actions.WouldHitEnemy(spell.Id, cell))
                    {
                        options++;
                    }

                    continue;
                }

                foreach (var enemy in ctx.Enemies.Where(enemy => enemy != null && enemy.Cell != null && enemy.IsAlive()))
                {
                    var canCast = actions != null
                        ? actions.CanCastOnCellFromCell(spell.Id, cell, enemy.Cell)
                        : CanSpellReachFromCell(ctx, cell, point, enemy, semantic);
                    if (canCast
                        && (actions == null
                            || actions.WouldDamageHitTarget(
                                spell.Id,
                                enemy,
                                enemy.Cell,
                                cell)))
                    {
                        options++;
                    }
                }
            }

            return options;
        }

        private static bool CanSpellReachFromCell(AdventurerContext ctx, Cell cell, MapPoint point, FightActor enemy, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || cell == null || point == null || enemy?.Cell == null || semantic == null)
                return false;

            var enemyPoint = enemy.Position.Point;
            var distance = point.ManhattanDistanceTo(enemyPoint);
            if (distance < semantic.MinRange || distance > Math.Max(1, semantic.Range))
                return false;

            if (semantic.CastInLine && !point.IsOnSameLine(enemyPoint))
                return false;

            if (semantic.CastInDiagonal && !point.IsOnSameDiagonal(enemyPoint))
                return false;

            return !semantic.NeedsLos
                || ctx.Fighter.Fight.CanBeSeen(cell, enemy.Cell, false, ctx.Fighter);
        }

        private static bool CanUseSpellFromCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            Cell cell,
            FightActor target,
            AdventurerSpellFacts spellFacts)
        {
            if (ctx?.Fighter == null
                || ctx.Fighter.Fight == null
                || cell == null
                || target?.Cell == null
                || spellFacts?.Semantic == null)
            {
                return false;
            }

            if (actions != null)
                return actions.CanCastOnCellFromCell(spellFacts.SpellId, cell, target.Cell);

            var semantic = spellFacts.Semantic;
            var origin = new MapPoint(cell);
            var targetPoint = target.Position.Point;
            var distance = origin.ManhattanDistanceTo(targetPoint);
            var maxRange = Math.Max(1, semantic.Range);
            if (distance < semantic.MinRange || distance > maxRange)
                return false;

            if (semantic.CastInLine && !origin.IsOnSameLine(targetPoint))
                return false;

            if (semantic.CastInDiagonal && !origin.IsOnSameDiagonal(targetPoint))
                return false;

            return !semantic.NeedsLos
                || ctx.Fighter.Fight.CanBeSeen(cell, target.Cell, false, ctx.Fighter);
        }

        private static bool IsProtectedByAllyOrMark(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return false;

            var cellPoint = new MapPoint(cell);
            var enemies = ctx.Enemies ?? new List<FightActor>();
            var allies = (ctx.Allies ?? new List<FightActor>())
                .Where(ally => ally != null && ally.Cell != null && ally.Id != ctx.Fighter.Id && ally.IsAlive())
                .ToList();

            if (allies.Any(ally => IsBetweenAnyEnemy(cellPoint, ally, enemies)))
                return true;

            var fight = ctx.Fighter.Fight;
            if (fight == null)
                return false;

            return fight.GetTriggers()
                .OfType<MarkTrigger>()
                .Any(trigger => trigger != null
                    && trigger.Caster != null
                    && !ctx.Fighter.IsEnnemyWith(trigger.Caster)
                    && trigger.CenterCell != null
                    && cellPoint.ManhattanDistanceTo(new MapPoint(trigger.CenterCell)) <= 2);
        }

        private static bool IsBetweenAnyEnemy(MapPoint cellPoint, FightActor ally, IEnumerable<FightActor> enemies)
        {
            var allyPoint = ally.Position.Point;
            return enemies.Any(enemy =>
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive())
                    return false;

                var enemyPoint = enemy.Position.Point;
                return allyPoint.ManhattanDistanceTo(enemyPoint) < cellPoint.ManhattanDistanceTo(enemyPoint)
                    && allyPoint.ManhattanDistanceTo(cellPoint) <= 3;
            });
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        private double AdjacentAllyPenalty(AdventurerContext ctx, Cell cell)
        {
            if (AllySpacingWeight <= 0d)
                return 0d;

            var adjacentAllies = CountActorsAtDistance(ctx?.Allies, cell, 1);
            return Math.Max(0, adjacentAllies - 1) * AllySpacingWeight;
        }

        private static int CountActorsAtDistance(IEnumerable<FightActor> actors, Cell cell, int distance)
        {
            if (actors == null || cell == null)
                return 0;

            var point = new MapPoint(cell);
            return actors.Count(actor => actor != null
                && actor.Cell != null
                && point.ManhattanDistanceTo(actor.Position.Point) == distance);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx == null || cell == null || ctx.Enemies == null)
                return -1;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.Cell != null && enemy.IsAlive())
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToList();

            return distances.Count == 0 ? -1 : distances.Min();
        }

        private static bool IsTeamActivePortalCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx == null
                || ctx.Breed != PlayableBreedEnum.Eliotrope
                || cell == null
                || ctx.Fighter?.Fight == null)
            {
                return false;
            }

            return ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Any(portal => portal.Caster?.Team == ctx.Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null
                    && portal.CenterCell.Id == cell.Id);
        }

        /// <summary>
        /// Reachable points for the fighter, memoized on the analysis cache so
        /// every movement scan of a given board state shares one flood fill.
        /// Falls back to a direct flood fill when the cache cannot compute it.
        /// </summary>
        internal static MapPoint[] GetCachedReachablePoints(AdventurerContext ctx, Pathfinder pathfinder, FightActor fighter)
        {
            if (fighter?.Position?.Point == null)
                return new MapPoint[0];

            var cached = ctx?.AnalysisCache?.GetReachablePoints(fighter.Fight, fighter, fighter.MP);
            return cached ?? pathfinder.FindReachableCells(fighter.Position.Point, fighter.MP);
        }

        /// <summary>
        /// Validates that the fighter can actually end its move on destination
        /// and returns the real movement cost. For non-Eliotrope breeds the
        /// flood-fill G cost is exact (the candidate comes from the reachable
        /// set, so FindPath would complete with the same cost and no portal
        /// check applies). Eliotrope keeps the full FindPath + portal guard.
        /// </summary>
        internal static bool TryGetCachedMovementCost(
            AdventurerContext ctx,
            Pathfinder pathfinder,
            FightActor fighter,
            Cell destination,
            out int movementCost)
        {
            movementCost = 0;
            if (fighter?.Cell == null || destination == null || fighter.Cell.Id == destination.Id)
                return false;

            if (ctx?.Breed == PlayableBreedEnum.Eliotrope)
            {
                var path = pathfinder.FindPath(fighter.Cell.Id, destination.Id, false, fighter.MP);
                if (path == null
                    || path.IsEmpty()
                    || path.EndCell?.Id != destination.Id
                    || path.MPCost > fighter.MP
                    || PathUsesTeamActivePortal(ctx, path.GetPath()))
                {
                    return false;
                }

                movementCost = path.MPCost;
                return true;
            }

            var costs = ctx?.AnalysisCache?.GetReachableCosts(fighter.Fight, fighter, fighter.MP);
            int cost;
            if (costs == null || !costs.TryGetValue(destination.Id, out cost) || cost > fighter.MP)
                return false;

            movementCost = cost;
            return true;
        }

        private static bool PathUsesTeamActivePortal(AdventurerContext ctx, IEnumerable<Cell> path)
        {
            if (ctx?.Breed != PlayableBreedEnum.Eliotrope || path == null)
                return false;

            return path
                .Where(cell => cell != null && cell.Id != ctx.Fighter?.Cell?.Id)
                .Any(cell => IsTeamActivePortalCell(ctx, cell));
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }

        private bool IsUnsafeFinalCell(FinalCellScore score)
        {
            if (score == null)
                return false;

            if (string.Equals(score.Reason, "avoid_portal_cell", StringComparison.OrdinalIgnoreCase))
                return true;

            if (score.HardMeleeDanger && !score.MeleeCommit)
                return true;

            if (score.FutureAttackOptions > 0 && !score.HardMeleeDanger)
                return false;

            if (score.Score >= 0d || score.MeleeCommit)
                return false;

            if (string.Equals(score.Reason, "retreat", StringComparison.OrdinalIgnoreCase)
                && score.NearestEnemyDistance >= 0
                && score.NearestEnemyDistance < score.PreferredMinDistance)
            {
                return true;
            }

            return string.Equals(score.Reason, "line_of_sight_break", StringComparison.OrdinalIgnoreCase)
                || string.Equals(score.Reason, "avoid_portal_cell", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsUnsafeFinalCell(EndCellChoice choice)
        {
            if (choice == null)
                return false;

            if (string.Equals(choice.Reason, "avoid_portal_cell", StringComparison.OrdinalIgnoreCase))
                return true;

            if (choice.HardMeleeDanger && !choice.MeleeCommit)
                return true;

            if (choice.FutureAttackOptions > 0 && !choice.HardMeleeDanger)
                return false;

            if (choice.Score >= 0d || choice.MeleeCommit)
                return false;

            if (string.Equals(choice.Reason, "retreat", StringComparison.OrdinalIgnoreCase)
                && choice.NearestEnemyDistance >= 0
                && choice.NearestEnemyDistance < choice.PreferredMinDistance)
            {
                return true;
            }

            return string.Equals(choice.Reason, "line_of_sight_break", StringComparison.OrdinalIgnoreCase)
                || string.Equals(choice.Reason, "avoid_portal_cell", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class DistanceBand
        {
            public DistanceBand(int min, int max)
            {
                Min = min;
                Max = max;
            }

            public int Min { get; private set; }
            public int Max { get; private set; }
        }

        private sealed class FinalCellScore
        {
            public FinalCellScore(Cell cell, double score, string reason, int nearestEnemyDistance, bool currentCellThreatened, int enemyNextTurnReach, int enemyMeleeReach, bool hardMeleeDanger, int futureAttackOptions, bool meleeCommit, int preferredMinDistance)
            {
                Cell = cell;
                Score = score;
                Reason = reason;
                NearestEnemyDistance = nearestEnemyDistance;
                CurrentCellThreatened = currentCellThreatened;
                EnemyNextTurnReach = enemyNextTurnReach;
                EnemyMeleeReach = enemyMeleeReach;
                HardMeleeDanger = hardMeleeDanger;
                FutureAttackOptions = futureAttackOptions;
                MeleeCommit = meleeCommit;
                PreferredMinDistance = preferredMinDistance;
            }

            public Cell Cell { get; private set; }
            public double Score { get; private set; }
            public string Reason { get; private set; }
            public int NearestEnemyDistance { get; private set; }
            public bool CurrentCellThreatened { get; private set; }
            public int EnemyNextTurnReach { get; private set; }
            public int EnemyMeleeReach { get; private set; }
            public bool HardMeleeDanger { get; private set; }
            public int FutureAttackOptions { get; private set; }
            public bool MeleeCommit { get; private set; }
            public int PreferredMinDistance { get; private set; }
        }

        private sealed class AttackRouteCellChoice
        {
            public AttackRouteCellChoice(
                Cell cell,
                int pathCost,
                int targetDistance,
                double mechanicScore,
                string mechanicReason)
            {
                Cell = cell;
                PathCost = pathCost;
                TargetDistance = targetDistance;
                MechanicScore = mechanicScore;
                MechanicReason = mechanicReason;
            }

            public Cell Cell { get; private set; }
            public int PathCost { get; private set; }
            public int TargetDistance { get; private set; }
            public double MechanicScore { get; private set; }
            public string MechanicReason { get; private set; }
            public double SafetyScore { get; set; }
        }

        private sealed class EndCellChoice
        {
            public EndCellChoice(Cell cell, double score, string reason, int nearestEnemyDistance, int enemyNextTurnReach, int enemyMeleeReach, bool hardMeleeDanger, int futureAttackOptions, bool meleeCommit, int preferredMinDistance, int movementCost)
            {
                Cell = cell;
                Score = score;
                Reason = reason;
                NearestEnemyDistance = nearestEnemyDistance;
                EnemyNextTurnReach = enemyNextTurnReach;
                EnemyMeleeReach = enemyMeleeReach;
                HardMeleeDanger = hardMeleeDanger;
                FutureAttackOptions = futureAttackOptions;
                MeleeCommit = meleeCommit;
                PreferredMinDistance = preferredMinDistance;
                MovementCost = movementCost;
            }

            public Cell Cell { get; private set; }
            public double Score { get; private set; }
            public string Reason { get; private set; }
            public int NearestEnemyDistance { get; private set; }
            public int EnemyNextTurnReach { get; private set; }
            public int EnemyMeleeReach { get; private set; }
            public bool HardMeleeDanger { get; private set; }
            public int FutureAttackOptions { get; private set; }
            public bool MeleeCommit { get; private set; }
            public int PreferredMinDistance { get; private set; }
            public int MovementCost { get; private set; }
        }

        private sealed class PostActionFleeChoice
        {
            public PostActionFleeChoice(
                Cell cell,
                int movementCost,
                FinalCellScore score,
                int enemiesThatCanReachAndAttack,
                double mechanicScore,
                string mechanicReason)
            {
                Cell = cell;
                MovementCost = movementCost;
                Score = score;
                EnemiesThatCanReachAndAttack = enemiesThatCanReachAndAttack;
                MechanicScore = mechanicScore;
                MechanicReason = mechanicReason;
            }

            public Cell Cell { get; private set; }
            public int MovementCost { get; private set; }
            public FinalCellScore Score { get; private set; }
            public int EnemiesThatCanReachAndAttack { get; private set; }
            public double MechanicScore { get; private set; }
            public string MechanicReason { get; private set; }
        }

        private sealed class TargetProgressChoice
        {
            public TargetProgressChoice(
                Cell cell,
                FinalCellScore score,
                int movementCost,
                bool canAct,
                uint distanceToTarget,
                int preparationDistance,
                bool provesProgress)
            {
                Cell = cell;
                Score = score.Score;
                EnemyMeleeReach = score.EnemyMeleeReach;
                HardMeleeDanger = score.HardMeleeDanger;
                MeleeCommit = score.MeleeCommit;
                MovementCost = movementCost;
                CanAct = canAct;
                DistanceToTarget = distanceToTarget;
                PreparationDistance = preparationDistance;
                ProvesProgress = provesProgress;
            }

            public Cell Cell { get; private set; }
            public double Score { get; private set; }
            public int EnemyMeleeReach { get; private set; }
            public bool HardMeleeDanger { get; private set; }
            public bool MeleeCommit { get; private set; }
            public int MovementCost { get; private set; }
            public bool CanAct { get; private set; }
            public uint DistanceToTarget { get; private set; }
            public int PreparationDistance { get; private set; }
            public bool ProvesProgress { get; private set; }
        }

        private sealed class ObjectiveCellChoice
        {
            public ObjectiveCellChoice(
                Cell cell,
                double score,
                int futureAttackOptions,
                bool opensLine,
                bool reducesDistance,
                int movementCost)
            {
                Cell = cell;
                Score = score;
                FutureAttackOptions = futureAttackOptions;
                OpensLine = opensLine;
                ReducesDistance = reducesDistance;
                MovementCost = movementCost;
            }

            public Cell Cell { get; private set; }
            public double Score { get; private set; }
            public int FutureAttackOptions { get; private set; }
            public bool OpensLine { get; private set; }
            public bool ReducesDistance { get; private set; }
            public int MovementCost { get; private set; }
        }
    }
}
