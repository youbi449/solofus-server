using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EliotropePortalController
    {
        private static readonly EliotropePortalDecisionModule s_decisionModule =
            new EliotropePortalDecisionModule();

        private const int Portal = 14574;
        private const int FlexiblePortal = 14604;
        private const int Neutral = 14582;
        // Offense (14588) is the base profile of the Aplomb pair; 14618 is the
        // alternate variant, never learned by a companion.
        private const int Aplomb = 14588;
        private const int Therapie = 14581;
        private const int Camouflet = 14590;
        // Sinécure (14610) is the base profile of the Persiflage pair.
        private const int Persiflage = 14610;
        // Sarcasme (14638) is the base profile of the Raillerie pair.
        private const int Raillerie = 14638;
        private const double RoutedPayloadBonus = 120d;
        private const int MaxPortals = FightPortalsManager.PortalsLimitPerTeam;
        private const int MaxPortalCastsPerTurn = 2;
        private const int MaxRouteSearchDepth = 4;
        private const int RouteSearchBeamWidth = 64;
        // The route may still span four placements (up to three turns), but
        // planning it must leave enough time for the actual turn to execute.
        // Keep this below half of PlanningBudgetMs so a failed opening probe
        // cannot exhaust the shared clock by itself.
        private const int RouteSearchBudgetMs = 120;
        private const double ImmediatePortalGainRatio = 1.25d;
        private const double NextTurnPortalGainRatio = 1.35d;

        /// <summary>
        /// The controller releases the direct-damage lock for the current turn
        /// once its bounded portal search has proved there is no safe routed
        /// shot, target-directed setup, or legal neutralisation. That proof is
        /// what authorises the fallback; it is not restricted to synthetic
        /// defenders, otherwise a player-side Eliotrope whose portals cannot
        /// reach the foe spends the turn repositioning with a full AP bar.
        /// </summary>
        public static bool AllowsDirectFallback(AdventurerContext ctx)
        {
            return ctx?.Trace?.HasMarker(AdventurerDecisionMarker.EliotropeDirectFallbackAllowed) == true;
        }

        internal static bool ShouldAllowDirectFallbackAfterRuntimeRefusal(
            PlayableBreedEnum breed,
            bool isPortalRouted,
            AdventurerActionExecutionResult executionResult)
        {
            // Projection and live cast legality can diverge after movement;
            // release this turn's direct lock instead of retrying stale geometry.
            return breed == PlayableBreedEnum.Eliotrope
                && isPortalRouted
                && executionResult == AdventurerActionExecutionResult.RuntimeRejected;
        }

        internal static void MarkDirectFallbackAfterRuntimeRefusal(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Trace == null
                || !ShouldAllowDirectFallbackAfterRuntimeRefusal(
                    ctx.Breed,
                    candidate?.IsPortalRouted == true,
                    AdventurerActionExecutionResult.RuntimeRejected))
            {
                return;
            }

            ctx.Trace.Mark(AdventurerDecisionMarker.EliotropeRuntimePortalCastRefused);
            ctx.Trace.Mark(AdventurerDecisionMarker.EliotropeDirectFallbackAllowed);
            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal_attack_unavailable direct_fallback=allowed reason=runtime_routed_cast_refused spell#{0}",
                    candidate.SpellId));
        }

        // The route search has its own smaller cap; this is the hard ceiling
        // shared by every controller call in the current turn.
        // Keep the portal search bounded, but leave enough time for it to find
        // a real lane before the common planner ranks and executes the turn.
        private const int PlanningBudgetMs = 180;

        private static readonly int[] PortalSpellIds = { FlexiblePortal, Portal };

        private static readonly HashSet<int> RoutedPayloadSpells = new HashSet<int>
        {
            Camouflet, Persiflage, Raillerie
        };

        internal static bool IsPortalSpell(int spellId)
        {
            return spellId == Portal || spellId == FlexiblePortal;
        }

        internal static bool IsNeutralSpell(int spellId)
        {
            return spellId == Neutral;
        }

        internal static bool ShouldSkipRepeatedPositionOnlyMove(
            AdventurerContext ctx,
            FightActor target)
        {
            if (ctx?.Fighter?.Cell == null
                || target == null
                || ctx.Brain == null)
            {
                return false;
            }

            var network = EliotropePortalNetworkState.Capture(ctx);
            var memory = ctx.Brain.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            return memory != null
                && !memory.CanUsePositionOnlyMovement(target.Id, network.Signature);
        }

        internal static void RecordPositionOnlyMove(
            AdventurerContext ctx,
            FightActor target,
            short sourceCellId,
            short destinationCellId)
        {
            if (ctx?.Fighter?.Cell == null
                || target == null
                || ctx.Brain == null)
            {
                return;
            }

            var network = EliotropePortalNetworkState.Capture(ctx);
            var memory = ctx.Brain.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            memory?.RecordPositionOnlyMovement(
                target.Id,
                network.Signature,
                sourceCellId,
                destinationCellId);
        }

        public bool TryAct(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight == null || actions == null || ctx.Fighter.AP <= 0)
                return false;

            if (ctx.Trace?.HasMarker(AdventurerDecisionMarker.EliotropePortalSafetyClosed) == true)
                return false;

            var captureClock = Stopwatch.StartNew();
            var serverNetwork = EliotropePortalNetworkState.Capture(ctx);
            captureClock.Stop();
            var turnPlan = ctx.GetOrCreateTurnState(
                "eliotrope.turn-plan",
                () => new EliotropeTurnPlan(serverNetwork.Signature));
            var currentRound = ctx.Fighter.Fight.TimeLine.RoundNumber;
            if (turnPlan.CreatedRound == 0)
                turnPlan.BeginRound(currentRound, serverNetwork.Signature);
            else if (turnPlan.CreatedRound != currentRound)
                turnPlan.BeginRound(currentRound, serverNetwork.Signature);
            if (EliotropePortalRules.ShouldRestartPlanningClock(
                    turnPlan.NetworkSignature,
                    serverNetwork.Signature))
            {
                turnPlan.RefreshNetwork(serverNetwork.Signature);
            }
            var portals = GetTeamActivePortals(ctx).ToList();
            var emergencyMemory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            var observedEmergencyIntent = emergencyMemory?.EmergencyTraversal;
            var emergencyStatus = ObserveEmergencyTraversal(
                ctx,
                serverNetwork,
                portals,
                emergencyMemory);
            if (emergencyStatus == EliotropeEmergencyTraversalStatus.Traversed)
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "emergency escape through portal entry={0} exit={1}",
                        observedEmergencyIntent.EntryCellId,
                        observedEmergencyIntent.ExitCellId));
            }
            else if (emergencyStatus == EliotropeEmergencyTraversalStatus.Invalidated)
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "emergency portal escape invalidated entry={0} exit={1}",
                        observedEmergencyIntent.EntryCellId,
                        observedEmergencyIntent.ExitCellId));
            }

            if (emergencyStatus == EliotropeEmergencyTraversalStatus.Pending
                && TryContinueEmergencyTraversal(ctx, actions, emergencyMemory))
            {
                return true;
            }
            // The server keeps the first portal inactive until a second one
            // is placed. It still occupies a team slot, so the opening phase
            // must count it or the Eliotrope will try to place another first
            // portal every turn and never complete its network.
            var portalInventory = GetTeamPortals(ctx).ToList();
            var budget = turnPlan.PlanningClock;
            ctx.Trace.Info("Eliotrope", $"controller_entry_ms={budget.ElapsedMilliseconds} network_capture_ms={captureClock.ElapsedMilliseconds}");
            if (BudgetExceeded(budget))
            {
                // The bounded portal search must never turn a live turn into
                // an unexplained pass. Try one cheap, legal action from the
                // current state before closing the search clock.
                var (timedOutSurrounded, timedOutBossThreat) = IsSurrounded(ctx);
                if (emergencyStatus != EliotropeEmergencyTraversalStatus.Pending
                    && (timedOutSurrounded || timedOutBossThreat)
                    && TryEmergencyEscape(ctx, actions, portals, serverNetwork))
                {
                    ctx.Trace.Info("Eliotrope", "controller budget recovery=emergency_escape");
                    return true;
                }

                // The shared clock died inside a setup search: the pair this
                // fight already owns may be live right now. One budget-free
                // damage probe converts the existing setup into a shot instead
                // of another placement (14-18 placements for 2-6 shots came
                // from passes that ended before re-checking the network).
                var recoveryTarget = actions.SelectBestEnemy();
                if (portals.Count >= 2
                    && ctx.Fighter.AP > 1
                    && recoveryTarget?.Cell != null
                    && ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) != true
                    && TryExploitActivePortalNetwork(ctx, actions, recoveryTarget, budget: null))
                {
                    ctx.Trace.Info("Eliotrope", "controller budget recovery=delayed_shot");
                    return true;
                }

                // Neutralising an owned portal does NOT free the server slot:
                // the portal still counts against the team limit while the
                // network loses a link (prod evidence: recovery=neutral x3 in
                // two minutes while the march need stayed). The cheap legal
                // action here is one march placement toward the target.
                if (recoveryTarget?.Cell != null
                    && TryMarchNetworkForward(ctx, actions, recoveryTarget, portals))
                {
                    ctx.Trace.Info("Eliotrope", "controller budget recovery=march_forward");
                    return true;
                }

                // A timed-out search can leave a full network with no safe
                // projected hit. Neutralise the nearest owned portal before
                // any movement fallback so the next replan can rebuild a
                // useful route and the turn does not keep all its AP.
                if (portals.Count >= 2
                    && TryCloseNearestPortal(ctx, actions, portals, recovery: true))
                {
                    ctx.Trace.Info("Eliotrope", "controller budget recovery=neutral_closest_portal");
                    return true;
                }

                var timedOutTarget = actions.SelectBestEnemy();
                if (timedOutTarget != null
                    && actions.TryMoveTowardEnemy(timedOutTarget))
                {
                    ctx.Trace.Info("Eliotrope", "controller budget recovery=progress_move");
                    return true;
                }

                ctx.Trace.Mark(AdventurerDecisionMarker.EliotropePlanningBudgetExhausted);
                ctx.Trace.Info("Eliotrope", "shared planning budget exhausted");
                return false;
            }
            var portalCells = portals.Select(p => p.CenterCell).ToList();

            // Neutral is the last action of the turn. Every portal attack and
            // setup search already keeps one AP aside; consume it here before
            // another setup branch can spend it.
            if (ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true
                && TryCloseNearestPortal(ctx, actions, portals))
                return true;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "active_team_portals={0} network={1} total_team_portals={2} owned_usable={3}",
                    string.Join(",", portals.Select(portal => portal.CenterCell.Id)),
                    DescribeNetwork(serverNetwork),
                    serverNetwork.TotalTeamPortalCount,
                    serverNetwork.OwnedUsablePortals.Count));

            // --- 1. Emergency escape check (ticket #4) ---
            var (isSurrounded, isBossThreat) = IsSurrounded(ctx);
            var nearestEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            if (emergencyStatus != EliotropeEmergencyTraversalStatus.Pending
                && (isSurrounded || isBossThreat || IsMeleeDangerDistance(nearestEnemyDistance))
                && TryEmergencyEscape(ctx, actions, portals, serverNetwork))
                return true;

            var target = SelectTacticalTarget(ctx, actions, portalCells, turnPlan, budget);
            if (target?.Cell == null)
            {
                // Target scoring can intentionally reject an enemy that is
                // already in the emergency zone. Free the nearest owned portal
                // so the next route can be rebuilt without leaving all AP idle.
                if (ctx.Fighter.AP > 0
                    && TryCloseNearestPortal(ctx, actions, portals, recovery: true))
                {
                    ctx.Trace.Info("Eliotrope", "emergency target fallback=neutral_closest_portal");
                    return true;
                }

                ctx.Trace.Info("Eliotrope", "emergency target fallback=none");
                return false;
            }

            // --- 2. Opening phase: aggressive 0→1→2 portal transition (ticket #8) ---
            if (portalInventory.Count < 2
                && (!serverNetwork.IsAtServerLimit || serverNetwork.CanReplaceServerRemovalCandidate)
                && TryOpeningPhase(ctx, actions, target, portalInventory, budget))
            {
                portals = GetTeamActivePortals(ctx).ToList();
                portalCells = portals
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell)
                    .ToList();
                if (TryExploitActivePortalNetwork(ctx, actions, target, budget))
                    return true;

                // Two dead portals are not enough for every element. Keep
                // planning so the turn can finish a hittable chain.
                if (portals.Count < 2 || ctx.Fighter.AP <= 1)
                    return true;

                portalInventory = GetTeamPortals(ctx).ToList();
                serverNetwork = EliotropePortalNetworkState.Capture(ctx);
                // Opening route probes can consume the shared clock; rebuild
                // must still get a fresh slice to place portals 3/4.
                turnPlan.RestartPlanningClock();
                budget = turnPlan.PlanningClock;
            }

            // --- 2b. March mode: a full network trailing BEHIND the caster ---
            // Casting into it makes every spell exit backward (prod evidence:
            // portals 186-288, caster ~300, target 401, projections 158-243).
            // The only useful action is to march the chain toward the target:
            // cheap placements of the closest castable forward cell, letting
            // the server evict the trailing end. No expensive route searches
            // in this state; two march placements then one shot probe.
            if (serverNetwork.IsAtServerLimit && !ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true)
            {
                var casterTargetDist = (int)new MapPoint(ctx.Fighter.Cell)
                    .ManhattanDistanceTo(target.Position.Point);
                var nearestPortalDist = portalCells
                    .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                if (EliotropeChainBlueprint.ShouldMarchInsteadOfCast(
                        serverNetwork.IsAtServerLimit,
                        casterTargetDist,
                        nearestPortalDist)
                    && TryMarchNetworkForward(ctx, actions, target, portals))
                    return true;
            }

            // Active network broken while the team still occupies the server
            // limit (traversal left only one usable portal). Replace immediately
            // before spending the budget on a doomed damage search.
            if (ShouldCompleteBrokenActiveNetwork(
                    portals.Count,
                    serverNetwork.IsAtServerLimit,
                    serverNetwork.CanReplaceServerRemovalCandidate)
                && TryPlacePortal(ctx, actions, target, portals, currentPortalDamage: null, budget: budget))
            {
                ctx.Trace.Info("Eliotrope", "broken active network recovery=place_replacement");
                return true;
            }

            // --- 3. Damage through existing network ---
            DamageChoice currentPortalDamage = null;
            if (portals.Count >= 2)
            {
                var damageSearch = Stopwatch.StartNew();
                currentPortalDamage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    portalCells,
                    Math.Max(0, ctx.Fighter.AP - 1),
                    ctx.Fighter.Cell,
                    allowMovement: false,
                    traceRejections: true,
                    budget: budget);
                if (EliotropePortalRules.ShouldSearchPortalDamageWithMovement(
                        currentPortalDamage != null,
                        ctx.Fighter.MP))
                {
                    // A two-portal network is often only usable after a short
                    // walk onto an entry. Searching without movement leaves a
                    // legal routed hit on the table and forces setup spam.
                    currentPortalDamage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        target,
                        portalCells,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        null,
                        allowMovement: true,
                        traceRejections: true,
                        budget: budget);
                }
                damageSearch.Stop();
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format("portal damage_search_ms={0} found={1}", damageSearch.ElapsedMilliseconds, currentPortalDamage != null));
            }

            // Two active portals are already enough to route a spell. Attack as
            // soon as the current network gives us a legal projected hit; extra
            // portals are only for range or topology improvement.
            if (currentPortalDamage != null
                && TryCastMeasuredPortalDamage(ctx, actions, target, currentPortalDamage))
            {
                return true;
            }

            // A full network whose current projection cannot hit the target
            // must be repaired before the deeper route search spends the
            // planning clock on the same stale topology.  The replacement
            // helper uses the server's removal order and PreviewPortalProjection
            // for every candidate, so this remains a real target-directed
            // portal placement rather than decorative setup.
            if (portals.Count >= MaxPortals
                && currentPortalDamage == null
                && ctx.Fighter.AP > 0
                && serverNetwork.CanReplaceServerRemovalCandidate
                && TryRepositionPortalFast(ctx, actions, target, portals, budget))
            {
                return true;
            }

            // The anti-spiral lock normally forbids another replacement, but
            // a full network with no projected shot still needs one measured
            // escape from the dead geometry.  Use the dedicated breaker only
            // after the normal replacement path was blocked by that lock; it
            // must never become a new greedy placement loop.
            if (portals.Count >= MaxPortals
                && ShouldTryDeadlockReposition(
                    serverNetwork.IsAtServerLimit,
                    serverNetwork.CanReplaceServerRemovalCandidate,
                    currentPortalDamage != null,
                    emergencyMemory?.ShouldLockChainAgainstSpiral(
                        serverNetwork.IsAtServerLimit) == true)
                && TryDeadlockReposition(ctx, actions, target, portals, portalCells, budget))
            {
                ctx.Trace.Info("Eliotrope", "portal deadlock recovery=reposition");
                return true;
            }

            // Before changing a working network, use MP to open the server
            // projection when that gives a routed hit in this turn. A portal
            // placement is setup for damage, not a replacement for damage.
            if (portals.Count >= 2)
            {
                var repositionedDamage = FindProjectedDamageAfterReposition(
                    ctx,
                    actions,
                    target,
                    portalCells,
                    Math.Max(0, ctx.Fighter.AP - 1),
                    budget);
                if (repositionedDamage?.MoveCell != null
                    && TryCastMeasuredPortalDamage(ctx, actions, target, repositionedDamage))
                {
                    return true;
                }
            }

            var canSpendApOnSetup = ctx.Fighter.AP > 1
                && CountPortalSetupDecisionsThisTurn(ctx) < GetPortalSetupCastLimit(ctx);
            var strictProgress = portals.Count >= 2 && canSpendApOnSetup
                ? FindStrictTargetProgressPlacement(ctx, actions, target, portalCells)
                : null;
            var route = portals.Count >= 2 && canSpendApOnSetup
                ? FindShortestPortalRoute(ctx, actions, target, portalCells, budget)
                : null;
            var hasVerifiedRoute = route != null
                && EliotropePortalRules.ShouldExecutePortalRoute(
                    route.CastsToShot,
                    MaxRouteSearchDepth);

            // A short verified route is better than a local geometry gain.
            // It reaches real damage in one or two placements instead of
            // spending the turn on a prettier but still unusable network.
            if (hasVerifiedRoute
                && EliotropePortalRules.ShouldPreferPortalRoute(route.CastsToShot)
                && TryExecutePortalRoute(ctx, actions, target, route))
                return true;

            // A route longer than one turn is fragile against a moving target.
            // First try a verified firing/rebuild cell; the route is kept as a
            // fallback when no useful and safe movement exists.
            if (hasVerifiedRoute
                && EliotropePortalRules.ShouldMoveBeforePortalRoute(
                    route.CastsToShot,
                    MaxRouteSearchDepth)
                && ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) != true
                && TryMoveToPortalRebuildPositionFast(ctx, actions, target, portalCells, budget))
                return true;

            if (hasVerifiedRoute && TryExecutePortalRoute(ctx, actions, target, route))
                return true;

            if (strictProgress != null
                && TryExecuteStrictProgress(ctx, actions, strictProgress))
                return true;

            // A full network that cannot route damage must be changed. Keeping
            // it forever makes every following turn repeat the same failed
            // search and eventually pass without progress.
            if (ShouldRebuildUnusableFullNetwork(
                    serverNetwork.IsAtServerLimit,
                    serverNetwork.CanReplaceServerRemovalCandidate,
                    currentPortalDamage != null)
                && TryRepositionPortalFast(ctx, actions, target, portals, budget))
            {
                return true;
            }

            // If no routed hit is available now, prefer one verified movement
            // that opens a hit or a concrete rebuild over blindly replacing a
            // full network from the same cell forever.
            if (portals.Count >= 2
                && ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) != true
                && TryMoveToPortalRebuildPositionFast(ctx, actions, target, portalCells, budget))
            {
                return true;
            }

            // --- 4. Complete an unusable opening/broken network. ---
            // Active portals can drop below two while the team is still at the
            // four-portal server limit (traversal / occupation). Replacement is
            // legal when the oldest portal is owned; do not wait for a free slot.
            if (ShouldCompleteBrokenActiveNetwork(
                    portals.Count,
                    serverNetwork.IsAtServerLimit,
                    serverNetwork.CanReplaceServerRemovalCandidate)
                && TryPlacePortal(ctx, actions, target, portals, currentPortalDamage, budget))
            {
                return true;
            }

            // Two portals can be online without a hittable exit (Water Affliction
            // on this map needs the full chain). Keep extending while AP and the
            // setup budget remain instead of ending on portal_attack_unavailable.
            if (canSpendApOnSetup
                && portals.Count >= 2
                && portals.Count < MaxPortals
                && currentPortalDamage == null
                && TryPlacePortal(ctx, actions, target, portals, currentPortalDamage: null, budget: budget))
            {
                ctx.Trace.Info("Eliotrope", "portal chain extension=no_current_shot");
                if (TryExploitActivePortalNetwork(ctx, actions, target, budget))
                    return true;
                return true;
            }

            // --- 5. Fallback: damage through the existing network ---
            if (currentPortalDamage != null && TryCastDamageThroughPortal(ctx, actions, target, currentPortalDamage))
                return true;

            // Portal-only: never fall back to a current-cell direct hit. Keep
            // rebuilding or freeing the network so the next pass can route.

            // --- 6. Reactive repositioning (ticket #7) ---
            // If target is not covered by the current network, replace a portal.
            // If the current cell cannot produce a useful rebuild angle, move
            // to a safe cast cell first. The next advisor call will cast Portal
            // on the best reachable portal entry and let the server project the spawn.
            // Short-kit approach: when no routed shot and no direct plan exist
            // and the foe stands beyond the dominant kit's max range, walking
            // into kit range beats shuffling portals. Water (max 4) proved the
            // loop: full network, projected_miss, escape away, re-portal.
            if (currentPortalDamage == null
                && target?.Cell != null
                && TryApproachDominantKitRange(ctx, actions, target))
                return true;
            // Ne fermer un portail que si le reseau est casse (< 2 actifs).
            // Avec un reseau fonctionnel, garder les portails pour le tour suivant.
            if (portals.Count < 2 && TryCloseNearestPortal(ctx, actions, portals, recovery: true))
                return true;

            // No safe routed hit or setup survived the bounded search. Closing
            // one nearby owned portal is a real tactical action: it frees a
            // slot for the next turn and is preferable to walking repeatedly
            // with all AP still available.
            if (ctx.Fighter.AP > 0
                && TryCloseNearestPortal(ctx, actions, portals, recovery: true))
            {
                ctx.Trace.Info("Eliotrope", "portal_attack_unavailable recovery=neutral_closest_portal");
                return true;
            }

            // The bounded controller has now proved that this snapshot has no
            // safe routed shot, target-directed setup, or legal neutralisation.
            // Release the common planner's direct-damage lock for this turn so
            // the Eliotrope spends its remaining AP instead of repeating a
            // movement-only fallback with a full bar.
            ctx.Trace.Mark(AdventurerDecisionMarker.EliotropeDirectFallbackAllowed);
            ctx.Trace.Info("Eliotrope", "portal_attack_unavailable direct_fallback=allowed");
            ctx.Trace.Info("Eliotrope", "portal_attack_unavailable reason=no_safe_projected_damage");
            return false;
        }

        private static bool TryExecuteStrictProgress(
            AdventurerContext ctx,
            AdventurerActions actions,
            PortalPlacementChoice choice)
        {
            if (choice == null
                || !actions.Execute(new AdventurerCandidate
                {
                    SpellId = choice.SpellId,
                    CastCell = choice.CastCell,
                    IsSetup = true,
                    AllowLowPayoffMove = true,
                    ApCost = 1,
                    FollowUpScore = 30d,
                    MechanicPayoffEvaluated = true,
                    MechanicPayoffScore = 30d,
                    MechanicPayoffReason = "verified portal projection progress toward routed damage",
                    AbandonCondition = "target or network state no longer preserves the projected route",
                    Reason = choice.CastThroughPortal
                        ? "advisor: strict target progress through portal"
                        : "advisor: strict target progress direct portal"
                }))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal strict_progress castCell={0} spawnCell={1} viaPortal={2} projectionGain={3} targetGain={4}",
                    choice.CastCell.Id,
                    choice.SpawnCell.Id,
                    choice.CastThroughPortal,
                    choice.ProjectionGain,
                    choice.TargetDistanceGain));

            // Same bounded probe as the route execution: the strict-progress
            // search consumed the shared clock, so the shot that justified the
            // placement must be re-checked without the budget or the turn ends
            // on setup-only. Ungated on purpose: gating it on a full network
            // cost Earth a routed shot without helping Water (fix5 measured).
            var strictTarget = actions.SelectBestEnemy();
            if (ctx.Fighter.AP > 0
                && strictTarget?.Cell != null
                && TryExploitActivePortalNetwork(ctx, actions, strictTarget, budget: null))
            {
                ctx.Trace.Info("Eliotrope", "portal strict_progress immediate shot executed");
                return true;
            }

            return true;
        }

        private static bool TryExecutePortalRoute(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            PortalRouteChoice route)
        {
            var choice = route?.FirstPlacement;
            if (choice == null
                || !actions.Execute(new AdventurerCandidate
                {
                    SpellId = choice.SpellId,
                    CastCell = choice.CastCell,
                    IsSetup = true,
                    AllowLowPayoffMove = true,
                    ApCost = 1,
                    FollowUpScore = 30d,
                    MechanicPayoffEvaluated = true,
                    MechanicPayoffScore = 30d,
                    MechanicPayoffReason = "verified shortest portal route reaches routed damage",
                    AbandonCondition = "target movement or portal topology invalidates the verified route",
                    Reason = choice.CastThroughPortal
                        ? "advisor: shortest route through portal"
                        : "advisor: shortest route direct portal"
                }))
                return false;

            // La route a ete validee sur un reseau simule. Apres le vrai cast,
            // recalculer tout de suite le tir avec le reseau serveur. Cela
            // evite de consommer le tour sur un portail puis de perdre le
            // budget de planification avant le tir qui devait suivre.
            if (target != null && ctx.Fighter.AP > 0)
            {
                var updatedCells = GetTeamActivePortals(ctx)
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell)
                    .ToList();
                var immediateDamage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    updatedCells,
                    ctx.Fighter.AP,
                    ctx.Fighter.Cell,
                    allowMovement: false,
                    traceRejections: true,
                    budget: null);
                if (immediateDamage == null
                    && EliotropePortalRules.ShouldSearchPortalDamageWithMovement(
                        immediateDamage != null,
                        ctx.Fighter.MP))
                {
                    // The route search validated casts_to_shot with the full
                    // escalation (stationary -> with movement -> reposition).
                    // Re-checking stationary-only here loses that shot every
                    // pass, which re-triggers a placement and restarts the
                    // loop: measured 14-18 placements for 2-6 routed shots.
                    immediateDamage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        target,
                        updatedCells,
                        ctx.Fighter.AP,
                        null,
                        allowMovement: true,
                        traceRejections: true,
                        budget: null);
                }
                if (immediateDamage == null
                    && ctx.Fighter.MP > 0
                    && !BudgetExceeded(null))
                {
                    // Third rung of the escalation: a one-walk entry position.
                    // Omitting it made the promised shot vanish on the real
                    // network even though the route probe had verified it.
                    immediateDamage = FindProjectedDamageAfterReposition(
                        ctx,
                        actions,
                        target,
                        updatedCells,
                        ctx.Fighter.AP,
                        budget: null);
                }
                if (immediateDamage != null
                    && TryCastMeasuredPortalDamage(ctx, actions, target, immediateDamage))
                {
                    ctx.Trace.Info("Eliotrope", "portal route immediate damage executed");
                    return true;
                }
            }

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal route_progress casts_to_shot={0} castCell={1} spawnCell={2} viaPortal={3}",
                    route.CastsToShot,
                    choice.CastCell.Id,
                    choice.SpawnCell.Id,
                    choice.CastThroughPortal));
            return true;
        }

        /// <summary>
        /// March the full trailing network toward the target: place Portal on
        /// the closest castable cell strictly closer to the target than the
        /// caster, twice per turn (server limit). Each placement evicts the
        /// trailing end of the chain, so the network walks forward instead of
        /// trailing behind the caster (prod bug: backward exits).
        /// </summary>
        private static bool TryMarchNetworkForward(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals)
        {
            if (ctx?.Fighter?.Fight == null
                || actions == null
                || target?.Cell == null
                || portals == null
                || portals.Count < 2
                || ctx.Fighter.AP <= 0
                || CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx))
                return false;

            if (!CanPlaceWithoutBreakingAllyPortal(ctx, portals))
                return false;

            var marched = false;
            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                var castableCells = ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null
                        && cell.Id != ctx.Fighter.Cell.Id
                        && IsFreePortalSpawnCell(ctx, cell)
                        && actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, cell))
                    .Select(cell => cell.Id);
                var marchCellId = EliotropeChainBlueprint.SelectMarchCell(
                    castableCells,
                    ctx.Fighter.Cell.Id,
                    target.Cell.Id);
                if (marchCellId == null)
                    continue;

                var marchCell = ctx.Fighter.Fight.Map.Cells[marchCellId.Value];
                if (!actions.Execute(new AdventurerCandidate
                {
                    SpellId = spellId,
                    CastCell = marchCell,
                    IsSetup = true,
                    AllowLowPayoffMove = true,
                    ApCost = 1,
                    FollowUpScore = 24d,
                    MechanicPayoffEvaluated = true,
                    MechanicPayoffScore = 24d,
                    MechanicPayoffReason = "portal march measurably advances the trailing network toward target",
                    AbandonCondition = "network no longer needs forward progress toward the selected target",
                    Reason = "advisor: march trailing network toward target"
                }))
                    continue;

                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format("portal march_forward cell={0} spell#{1}", marchCell.Id, spellId));
                marched = true;
                break;
            }

            if (!marched)
                return false;

            // The march placement may have completed a forward pair that can
            // fire right now; one budget-free probe converts it.
            if (ctx.Fighter.AP > 0)
            {
                var updatedPortals = GetTeamActivePortals(ctx).ToList();
                if (updatedPortals.Count >= 2
                    && TryExploitActivePortalNetwork(ctx, actions, target, budget: null))
                {
                    ctx.Trace.Info("Eliotrope", "portal march_forward immediate shot executed");
                }
            }

            return true;
        }

        private static bool TryCastMeasuredPortalDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            DamageChoice choice)
        {
            var stopwatch = Stopwatch.StartNew();
            var cast = TryCastDamageThroughPortal(ctx, actions, target, choice);
            stopwatch.Stop();
            ctx?.Trace?.Info(
                "Eliotrope",
                string.Format("portal damage_execute_ms={0} cast={1}", stopwatch.ElapsedMilliseconds, cast));
            return cast;
        }

        /// <summary>
        /// Classifies the turn that just ended, called by the rotation book at
        /// the end of PlayTurn while the trace is still alive (the brain
        /// rebuilds the context — and the trace — every turn). "Placement-only"
        /// = at least one portal setup action and no routed damage marker. The
        /// signature is geometric (portal cells) so the spiral lock survives
        /// the server re-identifying triggers between turns.
        /// </summary>
        internal void RecordTurnOutcome(AdventurerContext ctx)
        {
            if (ctx?.Trace?.Entries == null || ctx.Brain == null || ctx.Fighter == null)
                return;

            var placedPortalsThisTurn = CountPortalSetupDecisionsThisTurn(ctx);
            if (placedPortalsThisTurn <= 0
                || ctx.Trace.HasMarker(AdventurerDecisionMarker.DamageSucceeded))
                return;

            var geometry = string.Join(
                ",",
                GetTeamPortals(ctx)
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell.Id)
                    .OrderBy(id => id));
            var memory = ctx.Brain.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            memory?.RecordTurnEnd(geometry, placedWithoutRoutedDamage: true);
            ctx.Trace.Info(
                "Eliotrope",
                string.Format("turn classified placement_only geometry={0}", geometry));
        }

        private static bool BudgetExceeded(Stopwatch budget)
        {
            return budget != null && IsPlanningBudgetExceeded(budget.ElapsedMilliseconds);
        }

        private static int GetPortalSetupCastLimit(AdventurerContext ctx)
        {
            var activeCount = GetTeamActivePortals(ctx).Count();
            var damageSucceeded = ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true;
            return EliotropePortalRules.GetMaxPortalCastsPerTurn(
                activeCount,
                damageSucceeded,
                MaxPortalCastsPerTurn,
                MaxPortals);
        }

        internal static bool IsPlanningBudgetExceeded(long elapsedMilliseconds)
        {
            return elapsedMilliseconds >= PlanningBudgetMs;
        }

        internal static bool ShouldRebuildUnusableFullNetwork(
            bool isAtServerLimit,
            bool canReplaceServerRemovalCandidate,
            bool hasPortalDamage)
        {
            return isAtServerLimit
                && canReplaceServerRemovalCandidate
                && !hasPortalDamage;
        }

        internal static bool ShouldTryDeadlockReposition(
            bool isAtServerLimit,
            bool canReplaceServerRemovalCandidate,
            bool hasPortalDamage,
            bool antiSpiralLockActive)
        {
            return isAtServerLimit
                && canReplaceServerRemovalCandidate
                && !hasPortalDamage
                && antiSpiralLockActive;
        }

        internal static bool ShouldCompleteBrokenActiveNetwork(
            int activePortalCount,
            bool isAtServerLimit,
            bool canReplaceServerRemovalCandidate)
        {
            return EliotropePortalRules.ShouldCompleteBrokenActiveNetwork(
                activePortalCount,
                isAtServerLimit,
                canReplaceServerRemovalCandidate);
        }

        /// <summary>
        /// Opening phase: aggressively transition from 0→1→2 portals (ticket #8).
        /// In portal-only mode, the Eliotrope has no offensive options until
        /// the network is online (2+ portals). The opening phase prioritizes
        /// getting the network operational as fast as possible.
        /// </summary>
        private static bool TryOpeningPhase(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            Stopwatch budget)
        {
            var count = portals?.Count ?? 0;
            if (count >= 2)
                return false; // Network already operational

            var portalCells = (portals ?? Array.Empty<Portal>())
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();
            // --- 0 portals: place the first portal aggressively ---
            if (count == 0)
            {
                ctx.Trace.Info("Eliotrope", "opening phase: placing first portal (0→1)");

                // Prefer a verified damage route over a free first portal that
                // never forms a firing line on the same turn.
                var usedFastOpening = TryPlaceOpeningPortalFast(ctx, actions, target, portals ?? Array.Empty<Portal>(), budget);
                var placed = usedFastOpening
                    || TryPlacePortal(
                        ctx,
                        actions,
                        target,
                        portals ?? Array.Empty<Portal>(),
                        currentPortalDamage: null,
                        budget: budget);
                if (!placed)
                {
                    // Portal-only opening: move into a cast cell for Portal
                    // instead of spending AP on a direct hit.
                    if (ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) != true
                        && !BudgetExceeded(budget)
                        && TryMoveToOpeningPortalPosition(ctx, actions, target, budget))
                    {
                        return true;
                    }

                    ctx.Trace.Info("Eliotrope", "opening first portal unavailable");
                    return false;
                }

                ctx.Trace.Info("Eliotrope", "opening first portal placed");

                // If AP remains, immediately try to place the second portal
                // to get the network online this turn.
                if (ctx.Fighter.AP >= 2)
                {
                    var updatedPortals = GetTeamPortals(ctx).ToList();
                    if (updatedPortals.Count == 1)
                    {
                        ctx.Trace.Info("Eliotrope", "opening phase: attempting second portal (1→2)");
                        // A failed first fast search already burned the route
                        // budget; retrying it for the second portal leaves no
                        // time to place a third/fourth portal or shoot.
                        var secondPlaced = (usedFastOpening
                                && TryPlaceOpeningPortalFast(ctx, actions, target, updatedPortals, budget))
                            || TryPlacePortal(
                                ctx,
                                actions,
                                target,
                                updatedPortals,
                                currentPortalDamage: null,
                                budget: budget);
                        if (secondPlaced)
                        {
                            ctx.Trace.Info("Eliotrope", "opening double-placement: network online turn 1");
                            if (TryExploitActivePortalNetwork(ctx, actions, target, budget))
                                return true;
                        }
                    }
                }

                return true;
            }

            // --- 1 portal: place the second portal to activate the network ---
            if (count == 1)
            {
                ctx.Trace.Info("Eliotrope", "opening phase: placing second portal (1→2)");

                var placed = TryPlaceOpeningPortalFast(ctx, actions, target, portals, budget)
                    || TryPlacePortal(
                        ctx,
                        actions,
                        target,
                        portals,
                        currentPortalDamage: null,
                        budget: budget);
                if (!placed)
                {
                    ctx.Trace.Info("Eliotrope", "opening second portal unavailable");
                    return false;
                }

                ctx.Trace.Info("Eliotrope", "opening second portal placed, network online");
                if (TryExploitActivePortalNetwork(ctx, actions, target, budget))
                    return true;

                return true;
            }

            return false;
        }

        private static bool TryPlaceOpeningPortalFast(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || target?.Cell == null
                || actions == null
                || CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx))
                return false;

            var serverNetwork = EliotropePortalNetworkState.Capture(ctx);
            if (serverNetwork.IsAtServerLimit && !serverNetwork.CanReplaceServerRemovalCandidate)
                return false;

            var portalCells = (portals ?? Array.Empty<Portal>())
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();
            // Opening route search must not share the turn planning clock: a
            // failed probe would otherwise burn the budget needed to place and
            // exploit the live pair (Portail is already capped at 2 casts/turn).
            var route = FindShortestPortalRoute(ctx, actions, target, portalCells, budget: null);
            var best = route?.FirstPlacement;
            if (best == null
                || !EliotropePortalRules.ShouldExecutePortalRoute(
                    route.CastsToShot,
                    MaxRouteSearchDepth))
            {
                ctx.Trace.Info("Eliotrope", "opening skipped: no verified portal damage route");
                return false;
            }

            if (!actions.Execute(new AdventurerCandidate
            {
                SpellId = best.SpellId,
                CastCell = best.CastCell,
                IsSetup = true,
                AllowLowPayoffMove = true,
                ApCost = 1,
                FollowUpScore = 30d,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 30d,
                MechanicPayoffReason = "opening search verified a portal route to routed damage",
                AbandonCondition = "opening route is invalidated by target or portal-state changes",
                Reason = "advisor: fast opening portal"
            }))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal opening_fast spell#{0} cell={1} active_before={2} score={3:0}",
                        best.SpellId,
                        best.CastCell.Id,
                        portalCells.Count,
                        route.DamageScore));
            return true;
        }

        private static bool TryMoveToOpeningPortalPosition(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || target?.Cell == null)
                return false;

            var currentTargetDistance = (int)new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(target.Position.Point);
            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            Cell bestCell = null;
            var bestScore = double.MinValue;

            foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
            {
                if (BudgetExceeded(budget) || point == null || point.CellId == ctx.Fighter.Cell.Id)
                    break;

                var cell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                if (cell == null || !IsSafePortalNetworkMove(ctx, Array.Empty<Cell>(), cell))
                    continue;

                var targetDistance = (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point);
                if (targetDistance >= currentTargetDistance || targetDistance < 6)
                    continue;

                var path = pathfinder.FindPath(ctx.Fighter.Position.Point, point, false, ctx.Fighter.MP);
                if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                    continue;

                var score = -targetDistance * 100d
                    + DistanceToNearestEnemy(ctx, cell) * 10d
                    - path.MPCost * 20d;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestCell = cell;
                }
            }

            if (bestCell == null)
                return false;

            ctx.Trace.Info("Eliotrope", string.Format("opening portal setup position cell={0}", bestCell.Id));
            return actions.TryMoveToCell(
                bestCell,
                "eliotrope_opening_portal_position",
                allowTackleRiskWithRemainingAp: false);
        }

        private static bool TryRetreatToMaxPortalSetupDistance(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || actions == null
                || target?.Cell == null
                || ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) == true)
            {
                return false;
            }

            var network = EliotropePortalNetworkState.Capture(ctx);
            var combatMemory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            if (combatMemory != null
                && !combatMemory.CanUsePositionOnlyMovement(target.Id, network.Signature))
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    "portal setup_retreat rejected reason=position_only_progress_already_spent");
                return false;
            }

            var currentTargetDistance = (int)new MapPoint(ctx.Fighter.Cell)
                .ManhattanDistanceTo(target.Position.Point);
            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var cellsByKey = new Dictionary<string, Cell>(StringComparer.Ordinal);
            var candidates = new List<EliotropePortalRetreatCandidate>();

            foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
            {
                if (BudgetExceeded(budget))
                    break;
                if (point == null || point.CellId == ctx.Fighter.Cell.Id)
                    continue;

                var cell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                if (cell == null
                    || !IsSafePortalNetworkMove(ctx, portalCells, cell)
                    || actions.MovePathUsesTeamActivePortal(cell)
                    || !CanPreparePortalFromCell(ctx, actions, portalCells, cell))
                {
                    continue;
                }

                // Tacle acceptable si l'Eliotrope garde assez de PA pour caster
                // un sort de degats apres le deplacement.
                if (actions.MovePathRisksTackle(cell) && ctx.Fighter.AP < 3)
                    continue;

                var path = pathfinder.FindPath(ctx.Fighter.Position.Point, point, false, ctx.Fighter.MP);
                if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                    continue;

                var key = cell.Id.ToString();
                cellsByKey[key] = cell;
                candidates.Add(new EliotropePortalRetreatCandidate(
                    key,
                    path.MPCost,
                    (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point),
                    DistanceToNearestEnemy(ctx, cell)));
            }

            var selected = EliotropePortalRules.SelectSetupRetreat(currentTargetDistance, candidates);
            Cell selectedCell;
            if (selected == null || !cellsByKey.TryGetValue(selected.Key, out selectedCell))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal setup_retreat cell={0} targetDistance={1}->{2} mp={3}",
                    selectedCell.Id,
                    currentTargetDistance,
                    selected.TargetDistance,
                    selected.MovementCost));
            var sourceCellId = ctx.Fighter.Cell.Id;
            var moved = actions.TryMoveToCell(
                selectedCell,
                "eliotrope_portal_setup_retreat",
                allowTackleRiskWithRemainingAp: ctx.Fighter.AP >= 3);
            if (moved && combatMemory != null)
            {
                combatMemory.RecordPositionOnlyMovement(
                    target.Id,
                    network.Signature,
                    sourceCellId,
                    selectedCell.Id);
            }

            return moved;
        }

        private static bool CanPreparePortalFromCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Cell> portalCells,
            Cell casterCell)
        {
            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                if ((portalCells ?? Array.Empty<Cell>())
                    .Any(entry => entry != null && actions.CanCastOnCellFromCell(spellId, casterCell, entry)))
                {
                    return true;
                }

                if (ctx.Fighter.Fight.Map.Cells.Any(cell => cell != null
                    && IsFreePortalSpawnCell(ctx, cell)
                    && actions.CanCastOnCellFromCell(spellId, casterCell, cell)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryCastDamageThroughPortal(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            DamageChoice choice)
        {
            if (choice == null)
                return false;

            // A portal damage plan may need one MP move to reach the portal
            // entry. Do not keep alternating between two equivalent cells
            // when the network and target did not change: that is a real
            // gameplay loop, even if each attempted plan contains a cast.
            var combatMemory = ctx?.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            var networkSignature = EliotropePortalNetworkState.Capture(ctx).Signature;
            var sourceCellId = ctx?.Fighter?.Cell?.Id ?? (short)-1;
            if (choice.MoveCell != null
                && target != null
                && !combatMemory.CanVisitPosition(target.Id, networkSignature, choice.MoveCell.Id))
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal damage move rejected reason=position_loop source={0} destination={1}",
                        sourceCellId,
                        choice.MoveCell.Id));
                return false;
            }

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal damage spell#{0} entry={1} projectedTarget={2} distance={3} multiplier={4:0.00} estimated={5} score={6:0}",
                    choice.SpellId,
                    choice.EntryCell.Id,
                    target.Cell.Id,
                    choice.CastDistance,
                    choice.PortalMultiplier,
                    choice.EstimatedDamage,
                    choice.Score));

            var executed = actions.Execute(new AdventurerCandidate
            {
                SpellId = choice.SpellId,
                Target = target,
                CastCell = choice.EntryCell,
                MoveCell = choice.MoveCell,
                MovementCost = choice.MovementCost,
                IsDamage = true,
                IsPortalRouted = true,
                EstimatedDamage = choice.EstimatedDamage,
                TargetLifePoints = target.LifePoints,
                TargetMaxLifePoints = target.MaxLifePoints,
                ApCost = choice.ApCost,
                Reason = "advisor: damage through portal"
            });

            if (executed && choice.MoveCell != null && target != null)
            {
                combatMemory.RecordMovement(
                    target.Id,
                    networkSignature,
                    sourceCellId,
                    choice.MoveCell.Id);
            }

            if (executed)
            {
                // The routed shot is the payoff the portal plan promised: a
                // full credit is collected and the plan closes, so the next
                // network investment starts clean.
                ctx.Brain?.GetOrCreateFightState(
                    TwoTurnPlanCoordinator.FightStateKey,
                    () => new TwoTurnPlanCoordinator())
                    ?.CompletePlan(choice.SpellId, target?.Id ?? 0d);
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal routed payoff collected spell#{0} target={1} plan closed",
                        choice.SpellId,
                        target?.Id ?? 0d));
            }

            return executed;
        }

        private static PortalRouteChoice FindShortestPortalRoute(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> currentPortalCells,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || actions == null
                || target?.Cell == null
                || currentPortalCells == null
                || BudgetExceeded(budget))
            {
                return null;
            }

            var network = EliotropePortalNetworkState.Capture(ctx);
            if (network.IsAtServerLimit && network.ReplacementWouldRemoveAlliedPortal)
                return null;

            var startCells = DistinctCells(currentPortalCells).ToList();
            var routeClock = Stopwatch.StartNew();
            var beam = new List<PortalRouteNode>
            {
                new PortalRouteNode(startCells, null, RouteHeuristic(ctx, target, startCells))
            };
            var baselineHeuristic = beam[0].Heuristic;
            PortalRouteNode bestFrontier = null;
            var seenAtDepth = new HashSet<string>(StringComparer.Ordinal);

            for (var depth = 1; depth <= MaxRouteSearchDepth
                && !BudgetExceeded(budget)
                && routeClock.ElapsedMilliseconds < RouteSearchBudgetMs;
                depth++)
            {
                var next = new List<PortalRouteNode>();
                var goals = new List<PortalRouteChoice>();

                foreach (var node in beam)
                {
                    if (BudgetExceeded(budget) || routeClock.ElapsedMilliseconds >= RouteSearchBudgetMs)
                        break;

                    foreach (var placement in EnumerateRoutePlacements(ctx, actions, target, node.PortalCells))
                    {
                        if (BudgetExceeded(budget) || routeClock.ElapsedMilliseconds >= RouteSearchBudgetMs)
                            break;

                        var simulated = BuildSimulatedPortalCellsAfterServerPlacement(
                            node.PortalCells,
                            placement.SpawnCell);
                        if (simulated.Count < 2)
                        {
                            next.Add(new PortalRouteNode(
                                simulated,
                                node.FirstPlacement ?? placement,
                                RouteHeuristic(ctx, target, simulated)));
                            continue;
                        }

                        var signature = string.Join(",", simulated.Select(cell => cell.Id));
                        if (!seenAtDepth.Add(depth + ":" + signature))
                            continue;

                        var first = node.FirstPlacement ?? placement;
                        var damage = FindProjectedDamageChoice(
                            ctx,
                            actions,
                            target,
                            simulated,
                            Math.Max(0, ctx.Fighter.AP - 1),
                            ctx.Fighter.Cell,
                            allowMovement: false,
                            budget: budget);
                        if (EliotropePortalRules.ShouldSearchPortalDamageWithMovement(
                                damage != null,
                                ctx.Fighter.MP))
                        {
                            damage = FindProjectedDamageChoice(
                                ctx,
                                actions,
                                target,
                                simulated,
                                Math.Max(0, ctx.Fighter.AP - 1),
                                null,
                                allowMovement: true,
                                budget: budget);
                        }
                        if (damage == null
                            && ctx.Fighter.MP > 0
                            && !BudgetExceeded(budget)
                            && routeClock.ElapsedMilliseconds < RouteSearchBudgetMs)
                        {
                            damage = FindProjectedDamageAfterReposition(
                                ctx,
                                actions,
                                target,
                                simulated,
                                Math.Max(0, ctx.Fighter.AP - 1),
                                budget);
                        }
                        var heuristic = RouteHeuristic(ctx, target, simulated);
                        if (damage != null)
                        {
                            goals.Add(new PortalRouteChoice(first, depth, damage.Score, heuristic));
                            continue;
                        }

                        next.Add(new PortalRouteNode(simulated, first, heuristic));
                    }
                }

                if (goals.Count > 0)
                {
                    var selected = EliotropePortalRules.SelectProgressingPlacement(
                        MaxRouteSearchDepth + 1,
                        goals.Select((goal, index) => new EliotropePortalProgress(
                            index.ToString(),
                            goal.CastsToShot,
                            goal.DamageScore - goal.Heuristic * 0.001d)));
                    int selectedIndex;
                    if (selected != null && int.TryParse(selected.Key, out selectedIndex))
                        return goals[selectedIndex];
                }

                beam = next
                    .OrderBy(node => node.Heuristic)
                    .ThenByDescending(node => node.FirstPlacement != null && node.FirstPlacement.CastThroughPortal)
                    .ThenBy(node => node.FirstPlacement?.CastCell?.Id ?? short.MaxValue)
                    .Take(RouteSearchBeamWidth)
                    .ToList();
                foreach (var node in beam.Take(8))
                {
                    if (BudgetExceeded(budget) || routeClock.ElapsedMilliseconds >= RouteSearchBudgetMs)
                        break;

                    var repositionedDamage = FindProjectedDamageAfterReposition(
                        ctx,
                        actions,
                        target,
                        node.PortalCells,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        budget);
                    if (repositionedDamage != null)
                    {
                        return new PortalRouteChoice(
                            node.FirstPlacement,
                            depth,
                            repositionedDamage.Score,
                            node.Heuristic);
                    }
                }
                if (beam.Count > 0
                    && beam[0].FirstPlacement != null
                    && beam[0].Heuristic < baselineHeuristic
                    && (bestFrontier == null || beam[0].Heuristic < bestFrontier.Heuristic))
                {
                    bestFrontier = beam[0];
                }
                if (beam.Count == 0)
                    break;
            }

            return bestFrontier == null
                ? null
                : new PortalRouteChoice(
                    bestFrontier.FirstPlacement,
                    MaxRouteSearchDepth + 1,
                    0d,
                    bestFrontier.Heuristic);
        }

        private static DamageChoice FindProjectedDamageAfterReposition(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            int availableAp,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || target?.Cell == null
                || portalCells == null
                || portalCells.Count < 2)
            {
                return null;
            }

            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            DamageChoice best = null;
            // Prefer cells that can cast into a portal entry. Ordering only by
            // target distance walks away from the network and never opens a
            // projection on a fresh two-portal setup.
            foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP)
                .Where(point => point != null && point.CellId != ctx.Fighter.Cell.Id)
                .OrderBy(point => portalCells
                    .Where(portal => portal != null)
                    .Select(portal => point.ManhattanDistanceTo(new MapPoint(portal)))
                    .DefaultIfEmpty(uint.MaxValue)
                    .Min())
                .ThenBy(point => point.ManhattanDistanceTo(target.Position.Point))
                .Take(48))
            {
                if (BudgetExceeded(budget))
                    break;

                var moveCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                if (moveCell == null
                    || portalCells.Any(portal => portal.Id == moveCell.Id)
                    || actions.MovePathUsesTeamActivePortal(moveCell)
                    || actions.MovePathRisksTackle(moveCell))
                {
                    continue;
                }

                var path = pathfinder.FindPath(
                    ctx.Fighter.Position.Point,
                    point,
                    false,
                    ctx.Fighter.MP);
                if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                    continue;

                var damage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    portalCells,
                    availableAp,
                    moveCell,
                    allowMovement: false,
                    budget: budget);
                if (damage == null)
                    continue;

                var score = damage.Score
                    - path.MPCost * 20d
                    + Math.Min(8, DistanceToNearestEnemy(ctx, moveCell)) * 5d;
                if (best != null && score <= best.Score)
                    continue;

                best = new DamageChoice(
                    damage.SpellId,
                    damage.EntryCell,
                    moveCell,
                    path.MPCost,
                    damage.ApCost,
                    damage.EstimatedDamage,
                    score,
                    damage.CastDistance,
                    damage.PortalMultiplier);
            }

            return best;
        }

        private static PortalPlacementChoice FindStrictTargetProgressPlacement(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells)
        {
            if (ctx?.Fighter?.Cell == null
                || actions == null
                || target?.Cell == null
                || portalCells == null
                || portalCells.Count < 2)
            {
                return null;
            }

            var network = EliotropePortalNetworkState.Capture(ctx);
            if (network.IsAtServerLimit && !network.CanReplaceServerRemovalCandidate)
                return null;

            var baselineProjection = BestProjectedTargetDistance(ctx, target, portalCells, ctx.Fighter.Cell);
            var baselineNearest = portalCells
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            PortalPlacementChoice best = null;
            var bestScore = int.MinValue;

            foreach (var option in EnumerateRoutePlacements(ctx, actions, target, portalCells))
            {
                var simulated = BuildSimulatedPortalCellsAfterServerPlacement(portalCells, option.SpawnCell);
                var projected = BestProjectedTargetDistance(ctx, target, simulated, ctx.Fighter.Cell);
                var nearest = simulated
                    .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                var projectionGain = projected < int.MaxValue
                    && (baselineProjection == int.MaxValue || projected < baselineProjection)
                        ? baselineProjection == int.MaxValue ? 1 : baselineProjection - projected
                        : 0;
                var targetGain = nearest < int.MaxValue
                    && (baselineNearest == int.MaxValue || nearest < baselineNearest)
                        ? baselineNearest == int.MaxValue ? 1 : baselineNearest - nearest
                        : 0;
                if (!EliotropePortalRules.ShouldUseStrictProgress(
                    portalCells.Count,
                    projectionGain,
                    targetGain))
                {
                    continue;
                }

                option.ProjectionGain = projectionGain;
                option.TargetDistanceGain = targetGain;
                var score = EliotropePortalRules.ScoreStrictProgress(
                    projectionGain,
                    targetGain,
                    option.CastThroughPortal);
                if (score <= bestScore)
                    continue;

                bestScore = score;
                best = option;
            }

            return best;
        }

        private static IEnumerable<PortalPlacementChoice> EnumerateRoutePlacements(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells)
        {
            var results = new List<PortalPlacementChoice>();
            // The server removes the FIRST portal of the team (RemoveFirstPortal)
            // when the limit is reached, not the one being placed. Simulating a
            // skip of the placed portal made every route probe score a network
            // that can never exist (the far anchor vanished instead of the
            // stale portal), so verified routes never survived the real cast.
            var retained = DistinctCells(portalCells).ToList();
            if (retained.Count >= MaxPortals)
                retained.RemoveAt(0);

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var entry in portalCells)
                {
                    if (!actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, entry))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        ctx.Fighter.Cell,
                        entry,
                        entry,
                        portalCells);
                    if (!projection.IsCastedInPortal
                        || projection.TargetedCell == null
                        || !IsFreeFuturePortalSpawnCell(ctx, retained, projection.TargetedCell))
                    {
                        continue;
                    }

                    results.Add(new PortalPlacementChoice(
                        spellId,
                        entry,
                        projection.TargetedCell,
                        true,
                        null,
                        0));
                }

                foreach (var spawn in ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null
                        && IsFreeFuturePortalSpawnCell(ctx, retained, cell)
                        && actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, cell))
                    .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .ThenByDescending(cell => DistanceFromPortalCluster(cell, portalCells))
                    .ThenBy(cell => cell.Id)
                    .Take(24))
                {
                    results.Add(new PortalPlacementChoice(spellId, spawn, spawn, false, null, 0));
                }
            }

            return results
                .GroupBy(result => string.Format(
                    "{0}:{1}:{2}",
                    result.SpellId,
                    result.CastCell.Id,
                    result.SpawnCell.Id))
                .Select(group => group.First());
        }

        private static int RouteHeuristic(
            AdventurerContext ctx,
            FightActor target,
            IReadOnlyList<Cell> portalCells)
        {
            var projected = BestProjectedTargetDistance(ctx, target, portalCells, ctx.Fighter.Cell);
            var nearest = portalCells
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(1000)
                .Min();
            return (projected < int.MaxValue ? projected : 1000) * 100 + nearest;
        }

        private static int DistanceFromPortalCluster(Cell cell, IReadOnlyList<Cell> portalCells)
        {
            if (cell == null || portalCells == null || portalCells.Count == 0)
                return 0;

            var point = new MapPoint(cell);
            return portalCells
                .Where(portal => portal != null)
                .Select(portal => (int)point.ManhattanDistanceTo(new MapPoint(portal)))
                .DefaultIfEmpty(0)
                .Min();
        }

        private static bool TryExtendPortalFast(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || target?.Cell == null
                || portals == null
                || portals.Count < 2
                || CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx))
                return false;

            var portalCells = portals
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();
            var currentDistance = BestProjectedTargetDistance(ctx, target, portalCells, ctx.Fighter.Cell);
            var currentNearest = portalCells
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            PortalPlacementChoice best = null;
            var bestScore = double.MinValue;
            var futureSearches = 0;

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                // Try rebuilding through the network first. This is the main
                // Eliotrope progression path and must not lose the planning
                // budget behind a large direct-cell scan.
                foreach (var entry in portalCells)
                {
                    if (!actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, entry))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        ctx.Fighter.Cell,
                        entry,
                        entry,
                        portalCells);
                    if (!projection.IsCastedInPortal
                        || projection.TargetedCell == null
                        || !IsFreePortalSpawnCell(ctx, projection.TargetedCell))
                        continue;

                    ScoreFastExtension(spellId, entry, projection.TargetedCell, true);
                }

                var directCells = ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null && IsFreePortalSpawnCell(ctx, cell))
                    .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                    .ThenBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .Take(48);
                foreach (var spawn in directCells)
                {
                    if (!actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, spawn))
                        continue;

                    ScoreFastExtension(spellId, spawn, spawn, false);
                }
            }

            if (best == null)
                return false;

            if (!actions.Execute(new AdventurerCandidate
            {
                SpellId = best.SpellId,
                CastCell = best.CastCell,
                IsSetup = true,
                AllowLowPayoffMove = true,
                ApCost = 1,
                FollowUpScore = 24d,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 24d,
                MechanicPayoffReason = "extension improves the measured portal projection toward target",
                AbandonCondition = "extension no longer improves projection or target distance",
                Reason = best.CastThroughPortal
                    ? "advisor: fast extension through portal"
                    : "advisor: fast direct extension"
            }))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal extension_fast spell#{0} castCell={1} spawnCell={2} viaPortal={3} score={4:0}",
                    best.SpellId,
                    best.CastCell.Id,
                    best.SpawnCell.Id,
                    best.CastThroughPortal,
                    bestScore));
            return true;

            void ScoreFastExtension(int spellId, Cell castCell, Cell spawnCell, bool castThroughPortal)
            {
                var simulated = BuildSimulatedPortalCells(portalCells, spawnCell);
                var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, ctx.Fighter.Cell);
                var targetGain = currentNearest < int.MaxValue
                    ? currentNearest - (int)new MapPoint(spawnCell).ManhattanDistanceTo(target.Position.Point)
                    : 0;
                var projectionGain = projectedDistance < int.MaxValue
                    && (currentDistance == int.MaxValue || projectedDistance < currentDistance);
                FuturePortalProgress followingProgress = null;
                if (!projectionGain
                    && targetGain <= 0
                    && futureSearches < 8
                    && !BudgetExceeded(budget))
                {
                    futureSearches++;
                    followingProgress = FindBestFollowingPortalProgress(
                        ctx,
                        actions,
                        target,
                        simulated,
                        ctx.Fighter.Cell,
                        budget);
                }

                if (!EliotropePortalRules.ShouldContinueSetup(
                    portals.Count,
                    hasImmediateShot: false,
                    improvesCurrentPlacement: projectionGain || targetGain > 0,
                    hasFutureShot: followingProgress != null && followingProgress.HasShot,
                    improvesFollowingPlacement: followingProgress != null && followingProgress.ImprovesNetwork))
                    return;

                var score = (projectedDistance < int.MaxValue ? 5000d - projectedDistance * 250d : 0d)
                    + targetGain * 100d
                    + (castThroughPortal ? 30d : 0d)
                    + (followingProgress != null ? followingProgress.Score : 0d);
                if (score <= bestScore)
                    return;

                bestScore = score;
                best = new PortalPlacementChoice(spellId, castCell, spawnCell, castThroughPortal, null, 0);
            }
        }

        private static bool TryPlacePortal(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            DamageChoice currentPortalDamage,
            Stopwatch budget)
        {
            if (!CanPlaceWithoutBreakingAllyPortal(ctx, portals))
            {
                ctx.Trace.Info("Eliotrope", BuildNetworkExhaustionKey(ctx, portals));
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal setup rejected reason=oldest_team_portal_not_owned active={0}",
                        portals.Count));
                return false;
            }

            // Portal-only: baseline is always 0 (no direct damage exists).
            var baselineScore = currentPortalDamage?.Score ?? 0d;
            // The server allows two Portal/Flexible casts per turn. Opening and
            // rebuilds use the same limit; a second cast can move the network
            // farther toward the target.
            var setupCountThisTurn = CountPortalSetupDecisionsThisTurn(ctx);
            if (setupCountThisTurn >= GetPortalSetupCastLimit(ctx))
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal setup rejected reason=already_setup_this_turn active={0}",
                        portals.Count));
                return false;
            }

            var choice = FindPortalPlacementChoice(ctx, actions, target, portals, baselineScore, budget);
            if (choice == null)
            {
                if (portals.Count >= 2)
                    ctx.Trace.Info("Eliotrope", BuildNetworkExhaustionKey(ctx, portals));

                return false;
            }

            var hasImmediateDamage = choice.ImmediateDamage != null;
            if (!hasImmediateDamage
                && CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx))
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal setup rejected reason=already_setup_this_turn active={0}",
                        portals.Count));
                return false;
            }

            var candidate = new AdventurerCandidate
            {
                SpellId = choice.SpellId,
                CastCell = choice.CastCell,
                MoveCell = choice.MoveCell,
                MovementCost = choice.MovementCost,
                IsSetup = true,
                AllowLowPayoffMove = portals.Count < 2
                    || choice.CastThroughPortal
                    || hasImmediateDamage
                    || choice.NextTurnDamage != null
                    || choice.TargetDistanceGain > 0
                    || (portals.Count >= MaxPortals && (choice.ProjectedLineHitsTarget || choice.ImprovesProjection)),
                ApCost = 1,
                FollowUpScore = 24d,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 24d,
                MechanicPayoffReason = "portal setup has measured immediate or projected route progress",
                AbandonCondition = "measured damage route and projection gains are no longer available",
                Reason = choice.CastThroughPortal
                    ? "advisor: extend portal chain through portal"
                    : hasImmediateDamage
                        ? "advisor: place portal chain"
                        : "advisor: setup_portal setup-only"
            };

            if (!actions.Execute(candidate))
                return false;

            // Two-turn macro-plan: the portal placement opens (or extends) a
            // network plan. The projected payoff is the routed damage the
            // controller already measured for this placement — it is what the
            // network promises for the next turns. Lifetime is three rounds:
            // pose → alignment/second portal → routed shot.
            var coordinator = ctx.Brain?.GetOrCreateFightState(
                TwoTurnPlanCoordinator.FightStateKey,
                () => new TwoTurnPlanCoordinator());
            coordinator?.RememberSetup(
                ctx.Fighter?.Fight?.TimeLine?.RoundNumber ?? 0,
                choice.SpellId,
                target?.Id ?? 0d,
                choice.ImmediateDamage?.Score
                    ?? choice.NextTurnDamage?.Score
                    ?? choice.FutureDamage?.Score
                    ?? choice.Score,
                baselineScore,
                "portal_network");

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal setup spell#{0} castCell={1} projectedSpawn={2} viaPortal={3} setup_only={4} payoff={5:0} baseline={6:0} next={7:0}",
                    choice.SpellId,
                    choice.CastCell.Id,
                    choice.SpawnCell.Id,
                    choice.CastThroughPortal,
                    hasImmediateDamage ? "false" : "true",
                    choice.ImmediateDamage != null ? choice.ImmediateDamage.Score : 0d,
                    baselineScore,
                    choice.NextTurnDamage != null ? choice.NextTurnDamage.Score : 0d));

            // A same-turn exploit is only worth an AP probe when the network is
            // actually usable after this placement: two active portals already
            // online, or this cast bringing the network to three. After the
            // 1→2 opening cast the fresh portal is still inactive, the pair is
            // unverified, and Portail already ate one of the two AP the shot
            // needs — probing here only burned the second setup cast.
            if ((hasImmediateDamage || portals.Count + 1 >= 3)
                && TryExploitActivePortalNetwork(ctx, actions, target, budget))
            {
                return true;
            }

            if (!hasImmediateDamage
                && portals.Count < 2
                && choice.NextTurnDamage != null
                && choice.NextTurnDamage.MoveCell != null
                && ctx.Fighter?.Cell != null
                && choice.NextTurnDamage.MoveCell.Id != ctx.Fighter.Cell.Id)
            {
                actions.TryMoveToCell(
                    choice.NextTurnDamage.MoveCell,
                    "eliotrope_next_portal_shot",
                    allowTackleRiskWithRemainingAp: false);
            }

            return true;
        }

        private static bool TryExploitActivePortalNetwork(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            Stopwatch budget)
        {
            if (ctx?.Fighter == null || actions == null || target?.Cell == null || ctx.Fighter.AP <= 0)
                return false;

            var updatedPortals = GetTeamActivePortals(ctx).ToList();
            if (updatedPortals.Count < 2)
                return false;

            var updatedCells = updatedPortals
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();
            if (updatedCells.Count < 2)
                return false;

            var damage = FindProjectedDamageChoice(
                ctx,
                actions,
                target,
                updatedCells,
                ctx.Fighter.AP,
                ctx.Fighter.Cell,
                allowMovement: false,
                traceRejections: true,
                budget: budget);
            if (EliotropePortalRules.ShouldSearchPortalDamageWithMovement(
                    damage != null,
                    ctx.Fighter.MP))
            {
                damage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    updatedCells,
                    ctx.Fighter.AP,
                    null,
                    allowMovement: true,
                    traceRejections: true,
                    budget: budget);
            }

            if (damage != null && TryCastMeasuredPortalDamage(ctx, actions, target, damage))
                return true;

            // On-the-fly redirection: the priority target may be out of every
            // projected exit while another enemy is standing on one. The
            // network is live and paid for; firing at the reachable enemy is
            // strictly better than placing another portal. Reuse the priority
            // target's damage choice when it already covers an enemy so the
            // extra scan only runs when the primary lane is dry.
            if (damage == null && ctx.Enemies != null)
            {
                foreach (var enemy in ctx.Enemies)
                {
                    if (enemy == null
                        || enemy.Cell == null
                        || !enemy.IsAlive()
                        || enemy.Id == target.Id
                        || BudgetExceeded(budget))
                        continue;

                    var redirected = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        enemy,
                        updatedCells,
                        ctx.Fighter.AP,
                        ctx.Fighter.Cell,
                        allowMovement: false,
                        traceRejections: false,
                        budget: budget);
                    if (redirected == null)
                        continue;

                    ctx.Trace.Info(
                        "Eliotrope",
                        string.Format(
                            "portal redirected shot enemy={0} entry={1} projected={2}",
                            enemy.Id,
                            redirected.EntryCell.Id,
                            redirected.CastDistance));
                    return TryCastMeasuredPortalDamage(ctx, actions, enemy, redirected);
                }
            }

            if (ctx.Fighter.MP <= 0 || BudgetExceeded(budget))
                return false;

            var repositionedDamage = FindProjectedDamageAfterReposition(
                ctx,
                actions,
                target,
                updatedCells,
                ctx.Fighter.AP,
                budget);
            return repositionedDamage != null
                && TryCastMeasuredPortalDamage(ctx, actions, target, repositionedDamage);
        }

        private static string BuildNetworkExhaustionKey(AdventurerContext ctx, IReadOnlyList<Portal> portals)
        {
            var cellId = ctx?.Fighter?.Cell != null ? ctx.Fighter.Cell.Id : -1;
            var portalKey = string.Join(
                ",",
                (portals ?? Array.Empty<Portal>())
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell.Id)
                    .OrderBy(id => id));
            return string.Format("portal_network_exhausted cell={0} portals={1}", cellId, portalKey);
        }

        internal static bool IsCurrentNetworkPlacementExhausted(
            AdventurerContext ctx,
            IReadOnlyList<Portal> portals)
        {
            return TraceContainsThisTurn(ctx, BuildNetworkExhaustionKey(ctx, portals));
        }

        internal static int CountPortalSetupDecisionsThisTurn(AdventurerContext ctx)
        {
            if (ctx?.Trace?.Entries == null)
                return 0;

            var start = FindCurrentTurnTraceStart(ctx);
            return ctx.Trace.Entries
                .Skip(start)
                .Count(entry => entry != null
                    && (entry.Contains("portal setup spell#")
                        || entry.Contains("portal opening_fast")
                        || entry.Contains("portal extension_fast")
                        || entry.Contains("portal route_progress")
                        || entry.Contains("portal strict_progress")
                        || entry.Contains("portal reposition_fast")
                        || entry.Contains("portal reposition replaced=")
                        || entry.Contains("portal deadlock_reposition")));
        }

        private static bool TraceContainsThisTurn(AdventurerContext ctx, string pattern)
        {
            if (ctx?.Trace?.Entries == null || string.IsNullOrEmpty(pattern))
                return false;

            var start = FindCurrentTurnTraceStart(ctx);
            return ctx.Trace.Entries
                .Skip(start)
                .Any(entry => entry != null && entry.Contains(pattern));
        }

        private static int FindCurrentTurnTraceStart(AdventurerContext ctx)
        {
            if (ctx?.Trace?.Entries == null)
                return 0;

            var start = 0;
            for (var index = ctx.Trace.Entries.Count - 1; index >= 0; index--)
            {
                var entry = ctx.Trace.Entries[index];
                if (entry != null && entry.Contains("turn_start"))
                {
                    start = index;
                    break;
                }
            }

            return start;
        }

        private static DamageChoice FindProjectedDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IEnumerable<Cell> portalCells,
            int availableAp,
            bool traceRejections = false,
            Stopwatch budget = null)
        {
            return FindProjectedDamageChoice(ctx, actions, target, portalCells, availableAp, null, true, traceRejections, budget);
        }

        private static DamageChoice FindProjectedDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IEnumerable<Cell> portalCells,
            int availableAp,
            Cell forcedCasterCell,
            bool allowMovement,
            bool traceRejections = false,
            Stopwatch budget = null)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null || target?.Cell == null)
                return null;

            var cells = DistinctCells(portalCells).ToList();
            if (cells.Count < 2)
                return null;

            DamageChoice best = null;
            foreach (var spell in GetPortalDamageSpells(ctx, actions))
            {
                if (BudgetExceeded(budget))
                    break;

                if (spell.ApCost > availableAp)
                    continue;

                foreach (var entry in cells)
                {
                    if (BudgetExceeded(budget))
                        break;

                    var plan = allowMovement
                        ? actions.FindCastPlanOnCell(spell.SpellId, entry)
                        : actions.CanCastOnCellFromCell(spell.SpellId, forcedCasterCell ?? ctx.Fighter.Cell, entry)
                            ? new AdventurerCastPlan
                            {
                                SpellId = spell.SpellId,
                                CastCell = entry,
                                MoveCell = null,
                                MovementCost = 0
                            }
                            : null;
                    if (plan == null)
                        continue;

                    if (plan.MoveCell != null && cells.Any(cell => cell.Id == plan.MoveCell.Id))
                    {
                        if (traceRejections)
                        {
                            ctx.Trace.Info(
                                "Eliotrope",
                                string.Format(
                                    "portal damage rejected reason=move_on_portal spell#{0} moveCell={1}",
                                    spell.SpellId,
                                    plan.MoveCell.Id));
                        }

                        continue;
                    }

                    var simulatedCasterCell = forcedCasterCell ?? plan.MoveCell ?? ctx.Fighter.Cell;
                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        simulatedCasterCell,
                        entry,
                        entry,
                        cells);
                    if (projection.IsBlockedExit
                        || !projection.IsCastedInPortal
                        || projection.TargetedCell == null)
                    {
                        if (traceRejections)
                        {
                            ctx.Trace.Info(
                                "Eliotrope",
                                string.Format(
                                    "portal damage rejected reason={0} spell#{1} entry={2} caster={3}",
                                    projection.IsBlockedExit ? "blocked_exit" : "no_projection",
                                    spell.SpellId,
                                    entry.Id,
                                    simulatedCasterCell != null ? simulatedCasterCell.Id : -1));
                        }

                        continue;
                    }

                    if (!actions.WouldDamageHitTarget(
                        spell.SpellId,
                        target,
                        projection.TargetedCell,
                        projection.CastCell))
                    {
                        if (traceRejections)
                        {
                            ctx.Trace.Info(
                                "Eliotrope",
                                string.Format(
                                    "portal damage rejected reason=projected_miss spell#{0} entry={1} projected={2} target={3}",
                                    spell.SpellId,
                                    entry.Id,
                                    projection.TargetedCell.Id,
                                    target.Cell.Id));
                        }

                        continue;
                    }

                    // Friendly-fire must be checked at the projected exit,
                    // never at the portal entry. The entry is only the cell
                    // selected by the caster and can be adjacent to the
                    // Eliotrope while the real damage lands on the exit.
                    if (actions.WouldHitAlly(
                        spell.SpellId,
                        projection.TargetedCell,
                        projection.CastCell))
                    {
                        if (traceRejections)
                        {
                            ctx.Trace.Info(
                                "Eliotrope",
                                string.Format(
                                    "portal damage rejected reason=projected_friendly_fire spell#{0} entry={1} projected={2}",
                                    spell.SpellId,
                                    entry.Id,
                                    projection.TargetedCell.Id));
                        }

                        continue;
                    }

                    var castDistance = (int)projection.CastDistance;
                    var multiplier = EliotropePortalRules.ComputeDamageMultiplier(castDistance);
                    var estimatedDamage = (int)Math.Round(spell.EstimatedDamage * multiplier);
                    var usefulDamage = target.LifePoints > 0
                        ? Math.Min(estimatedDamage, target.LifePoints)
                        : estimatedDamage;
                    var score = usefulDamage
                        + (spell.SpellId == Aplomb ? 80d : 0d)
                        + (RoutedPayloadSpells.Contains(spell.SpellId) ? RoutedPayloadBonus : 0d)
                        + Math.Min(120d, castDistance * 5d)
                        - plan.MovementCost * 45d;
                    if (score <= 0d)
                        continue;

                    if (best == null || score > best.Score)
                    {
                        best = new DamageChoice(
                            spell.SpellId,
                            entry,
                            plan.MoveCell,
                            plan.MovementCost,
                            spell.ApCost,
                            estimatedDamage,
                            score,
                            castDistance,
                            multiplier);
                    }
                }
            }

            return best;
        }

        private static FightActor SelectTacticalTarget(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Cell> portalCells,
            EliotropeTurnPlan turnPlan,
            Stopwatch budget)
        {
            var enemies = (ctx?.Enemies ?? Array.Empty<FightActor>())
                .Where(enemy => enemy?.Cell != null && enemy.IsAlive())
                .ToList();
            if (enemies.Count == 0)
                return null;

            var memory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            var currentTargetId = turnPlan?.TargetId ?? memory?.TargetId;
            if (enemies.Count == 1)
            {
                var onlyTarget = enemies[0];
                if (turnPlan != null)
                {
                    turnPlan.TargetId = onlyTarget.Id;
                    turnPlan.Reason = "only_alive_target";
                }
                if (memory != null)
                {
                    memory.TargetId = onlyTarget.Id;
                    memory.LastNetworkSignature = turnPlan?.NetworkSignature;
                    memory.Reason = turnPlan?.Reason;
                }
                return onlyTarget;
            }

            var candidates = new List<EliotropeTargetCandidate>();

            foreach (var enemy in enemies)
            {
                DamageChoice routedDamage = null;
                if (portalCells != null && portalCells.Count >= 2 && !BudgetExceeded(budget))
                {
                    routedDamage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        enemy,
                        portalCells,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        budget: budget);
                }

                var projectedDistance = portalCells != null && portalCells.Count >= 2 && !BudgetExceeded(budget)
                    ? BestProjectedTargetDistance(ctx, enemy, portalCells, ctx.Fighter.Cell)
                    : int.MaxValue;
                var missingRatio = enemy.MaxLifePoints > 0
                    ? 1d - enemy.LifePoints / Math.Max(1d, enemy.MaxLifePoints)
                    : 0d;
                var threat = enemy.AP * 4d + enemy.MP * 3d + enemy.Level;
                var score = routedDamage != null
                    ? 10000d + routedDamage.Score * 10d
                    : projectedDistance < int.MaxValue
                        ? Math.Max(1d, 3000d - projectedDistance * 100d)
                        : Math.Max(1d, 1000d - enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) * 25d);
                score += threat + missingRatio * 200d;

                candidates.Add(new EliotropeTargetCandidate(
                    enemy.Id,
                    score,
                    guaranteedLethal: false));
            }

            var selected = EliotropeTargetSelector.Select(candidates, currentTargetId);
            var target = selected == null
                ? null
                : enemies.FirstOrDefault(enemy => enemy.Id == selected.TargetId);
            if (target == null)
                target = enemies.OrderBy(enemy => enemy.Id).First();

            if (turnPlan != null)
            {
                turnPlan.TargetId = target.Id;
                turnPlan.Reason = selected != null && selected.GuaranteedLethal
                    ? "guaranteed_lethal"
                    : "stable_tactical_target";
            }

            if (memory != null)
            {
                memory.TargetId = target.Id;
                memory.LastNetworkSignature = turnPlan?.NetworkSignature;
                memory.Reason = turnPlan?.Reason;
            }

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "target selected={0} reason={1} previous={2}",
                    target.Id,
                    turnPlan?.Reason ?? "fallback",
                    currentTargetId.HasValue ? currentTargetId.Value.ToString() : "none"));
            return target;
        }

        private static string DescribeNetwork(EliotropePortalNetworkState state)
        {
            if (state == null || state.UsablePortals.Count < 2)
                return "rebuild_required";

            if (!state.IsAtServerLimit)
                return "extendable";

            return state.ReplacementWouldRemoveAlliedPortal ? "full_allied_locked" : "full";
        }

        // Overload for repositioning: accepts explicit existing portal cells.
        private static PortalPlacementChoice FindPortalPlacementChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            double baselineScore,
            Stopwatch budget,
            IReadOnlyList<Cell> existingPortalCells)
        {
            return FindPortalPlacementChoiceImpl(ctx, actions, target, portals, baselineScore, budget, existingPortalCells);
        }

        private static PortalPlacementChoice FindPortalPlacementChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            double baselineScore,
            Stopwatch budget)
        {
            return FindPortalPlacementChoiceImpl(ctx, actions, target, portals, baselineScore, budget,
                GetPortalCellsAfterServerRemoval(ctx, portals));
        }

        private static PortalPlacementChoice FindPortalPlacementChoiceImpl(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            double baselineScore,
            Stopwatch budget,
            IReadOnlyList<Cell> existingPortalCells)
        {
            var options = EnumeratePortalPlacementOptions(ctx, actions, portals, target).ToList();
            if (portals != null && portals.Count >= 2)
            {
                var activePortalCells = portals
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell)
                    .ToList();
                options = options
                    // A rebuild may target P1/P2/P3/P4, but a direct free-cell
                    // placement is also valid when the server projection score
                    // says it is the best way to extend or redirect the network.
                    .Where(option => IsSafePortalNetworkMove(ctx, activePortalCells, option.MoveCell))
                    .ToList();
            }

            if (options.Count == 0)
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal placement unavailable reason=no_castable_options active={0}",
                        portals != null ? portals.Count : 0));
                return null;
            }

            var rawOptionCount = options.Count;
            if (portals != null && portals.Count >= 1 && target?.Cell != null)
            {
                // Chain-append filter: while the chain can still grow, only
                // placements that extend it toward the target survive the
                // greedy nearest-neighbor walk of the next prefix. A placement
                // that re-scrambles the verified chain is the measured spiral
                // (every pass re-scoring a topology that no longer exists).
                // When the network is full, replacement scoring decides alone.
                if (portals.Count < MaxPortals)
                {
                    var orderedChain = existingPortalCells
                        .Where(cell => cell != null)
                        .Select(cell => cell.Id)
                        .ToArray();
                    if (orderedChain.Length >= 2)
                    {
                        var appendCellIds = new HashSet<short>(EliotropeChainBlueprint
                            .EnumerateChainAppends(
                                orderedChain,
                                options.Select(option => option.SpawnCell.Id).Distinct(),
                                target.Cell.Id));
                        if (appendCellIds.Count > 0)
                        {
                            var beforeAppend = options.Count;
                            options = options
                                .Where(option => appendCellIds.Contains(option.SpawnCell.Id))
                                .ToList();
                            ctx.Trace.Info(
                                "Eliotrope",
                                string.Format(
                                    "portal chain_append filter kept={0} dropped={1}",
                                    options.Count,
                                    beforeAppend - options.Count));
                        }
                    }
                }

                var targetPoint = target.Position.Point;
                // More candidates for opening (0-2 portals) to find hitting configurations.
                // Fewer for near-full networks (already optimized).
                var optionLimit = portals.Count >= MaxPortals ? 64
                    : portals.Count == MaxPortals - 1 ? 48
                    : portals.Count <= 1 ? 48
                    : 32;
                options = portals.Count >= MaxPortals - 1
                    ? options
                        .OrderBy(option => new MapPoint(option.SpawnCell).ManhattanDistanceTo(targetPoint))
                        .ThenByDescending(option => option.CastThroughPortal)
                        .ThenBy(option => option.MovementCost)
                        .ThenBy(option => option.SpawnCell.Id)
                        .Take(optionLimit)
                        .ToList()
                    : options
                        .OrderByDescending(option => option.CastThroughPortal ? 1 : 0)
                        .ThenBy(option => new MapPoint(option.SpawnCell).ManhattanDistanceTo(targetPoint))
                        .ThenBy(option => option.MovementCost)
                        .ThenBy(option => option.SpawnCell.Id)
                        .Take(optionLimit)
                        .ToList();
            }

            var scored = new List<PortalPlacementChoice>();
            foreach (var option in options)
            {
                if (portals != null && portals.Count >= 2 && BudgetExceeded(budget))
                    break;

                var choice = ScorePortalPlacement(ctx, actions, target, portals, existingPortalCells, option, baselineScore, budget);
                if (choice != null)
                    scored.Add(choice);
            }

            if (scored.Count == 0)
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal placement unavailable reason=no_scored_options active={0} raw={1} kept={2}",
                        portals != null ? portals.Count : 0,
                        rawOptionCount,
                        options.Count));
                return null;
            }

            if (EliotropePortalRules.ShouldPreferImmediateOpeningShot(
                    portals != null ? portals.Count : 0,
                    scored.Any(choice => choice.ImmediateDamage != null),
                    Math.Max(0, ctx.Fighter.AP - 1)))
            {
                scored = scored
                    .Where(choice => choice.ImmediateDamage != null)
                    .ToList();
            }

            return scored
                .OrderByDescending(choice => choice.Score)
                .ThenByDescending(choice => choice.CastThroughPortal)
                .ThenBy(choice => choice.CastCell.Id)
                .FirstOrDefault();
        }

        private static bool CanPlaceWithoutBreakingAllyPortal(AdventurerContext ctx, IReadOnlyList<Portal> portals)
        {
            if (ctx?.Fighter == null)
                return false;

            var network = EliotropePortalNetworkState.Capture(ctx);
            if (!network.IsAtServerLimit)
                return true;

            return network.CanReplaceServerRemovalCandidate;
        }

        private static bool IsSafePortalNetworkMove(
            AdventurerContext ctx,
            IEnumerable<Cell> portalCells,
            Cell moveCell)
        {
            if (moveCell == null)
                return true;

            if ((portalCells ?? Enumerable.Empty<Cell>()).Any(cell => cell != null && cell.Id == moveCell.Id))
                return false;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx?.Fighter?.Cell);
            var destinationDistance = DistanceToNearestEnemy(ctx, moveCell);
            if (destinationDistance <= 1)
                return false;

            // A firing/rebuild square does not need to be untouchable. Refuse
            // only a needless move into close combat; the shared movement
            // policy still rejects paths with a probable lethal outcome.
            return destinationDistance >= Math.Min(3, currentDistance);
        }

        private static bool TryMoveToPortalRebuildPositionFast(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || actions == null
                || target?.Cell == null
                || portalCells == null
                || portalCells.Count < 2)
                return false;

            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var currentEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var currentTargetDistance = (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
            var network = EliotropePortalNetworkState.Capture(ctx);
            if (network.IsAtServerLimit && !network.CanReplaceServerRemovalCandidate)
                return false;

            var combatMemory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());

            var removedCellId = network.IsAtServerLimit && network.ServerRemovalCandidate != null
                ? (short?)network.ServerRemovalCandidate.CellId
                : null;
            var replacementBase = portalCells
                .Where(cell => cell != null && (!removedCellId.HasValue || cell.Id != removedCellId.Value))
                .ToList();
            var currentReplacementDistance = BestProjectedTargetDistance(
                ctx,
                target,
                portalCells,
                ctx.Fighter.Cell);
            var candidates = pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP)
                .Where(point => point != null && point.CellId != ctx.Fighter.Cell.Id)
                .Select(point => ctx.Fighter.Fight.Map.Cells[point.CellId])
                .Where(cell => cell != null
                    && (combatMemory == null
                        || combatMemory.CanVisitPosition(target.Id, network.Signature, cell.Id))
                    && IsSafePortalNetworkMove(ctx, portalCells, cell)
                    && !actions.MovePathUsesTeamActivePortal(cell))
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .ThenByDescending(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => cell.Id)
                .Take(48)
                .ToList();

            // Tacle acceptable si l'Eliotrope garde assez de PA pour caster apres.
            if (ctx.Fighter.AP < 3)
                candidates = candidates.Where(cell => !actions.MovePathRisksTackle(cell)).ToList();

            Cell bestCell = null;
            var bestScore = double.MinValue;
            var futureRebuildSearches = 0;
            foreach (var moveCell in candidates)
            {
                if (BudgetExceeded(budget))
                    break;

                var path = pathfinder.FindPath(ctx.Fighter.Position.Point, new MapPoint(moveCell), false, ctx.Fighter.MP);
                if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                    continue;

                var damage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    portalCells,
                    Math.Max(0, ctx.Fighter.AP - 1),
                    moveCell,
                    allowMovement: false,
                    budget: budget);
                var projectedDistance = BestProjectedTargetDistance(ctx, target, portalCells, moveCell);
                var canRebuild = false;
                var rebuildHasDamage = false;
                var bestRebuildDistance = int.MaxValue;
                var bestFutureRebuildScore = 0d;
                foreach (var spellId in PortalSpellIds)
                {
                    if (!actions.IsSpellKnown(spellId))
                        continue;

                    foreach (var entry in portalCells)
                    {
                        if (!actions.CanCastOnCellFromCell(spellId, moveCell, entry))
                            continue;

                        var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                            ctx.Fighter,
                            moveCell,
                            entry,
                            entry,
                            portalCells);
                        var spawn = projection.TargetedCell;
                        if (!projection.IsCastedInPortal
                            || spawn == null
                            || !IsFreeFuturePortalSpawnCell(ctx, replacementBase, spawn))
                        {
                            continue;
                        }

                        var simulated = BuildSimulatedPortalCells(replacementBase, spawn);
                        var rebuildDamage = FindProjectedDamageChoice(
                            ctx,
                            actions,
                            target,
                            simulated,
                            Math.Max(0, ctx.Fighter.AP - 1),
                            moveCell,
                            allowMovement: false,
                            budget: budget);
                        var rebuildDistance = BestProjectedTargetDistance(ctx, target, simulated, moveCell);
                        var improves = rebuildDamage != null
                            || (rebuildDistance < int.MaxValue
                                && (currentReplacementDistance == int.MaxValue
                                    || rebuildDistance < currentReplacementDistance));
                        FuturePortalProgress followingProgress = null;
                        if (!improves
                            && futureRebuildSearches < 12
                            && !BudgetExceeded(budget))
                        {
                            futureRebuildSearches++;
                            followingProgress = FindBestFollowingPortalProgress(
                                ctx,
                                actions,
                                target,
                                simulated,
                                moveCell,
                                budget);
                        }
                        if (!improves && followingProgress == null)
                            continue;

                        canRebuild = true;
                        rebuildHasDamage = rebuildHasDamage
                            || rebuildDamage != null
                            || (followingProgress != null && followingProgress.HasShot);
                        bestRebuildDistance = Math.Min(bestRebuildDistance, rebuildDistance);
                        bestFutureRebuildScore = Math.Max(
                            bestFutureRebuildScore,
                            followingProgress != null ? followingProgress.Score : 0d);
                    }

                    foreach (var spawn in ctx.Fighter.Fight.Map.Cells
                        .Where(cell => cell != null)
                        .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                        .Where(cell => IsFreeFuturePortalSpawnCell(ctx, replacementBase, cell)
                            && actions.CanCastOnCellFromCell(spellId, moveCell, cell))
                        .Take(12))
                    {
                        if (BudgetExceeded(budget))
                            break;

                        var simulated = BuildSimulatedPortalCells(replacementBase, spawn);
                        var rebuildDamage = FindProjectedDamageChoice(
                            ctx,
                            actions,
                            target,
                            simulated,
                            Math.Max(0, ctx.Fighter.AP - 1),
                            moveCell,
                            allowMovement: false,
                            budget: budget);
                        var rebuildDistance = BestProjectedTargetDistance(ctx, target, simulated, moveCell);
                        var improves = rebuildDamage != null
                            || (rebuildDistance < int.MaxValue
                                && (currentReplacementDistance == int.MaxValue
                                    || rebuildDistance < currentReplacementDistance));
                        FuturePortalProgress followingProgress = null;
                        if (!improves
                            && futureRebuildSearches < 12
                            && !BudgetExceeded(budget))
                        {
                            futureRebuildSearches++;
                            followingProgress = FindBestFollowingPortalProgress(
                                ctx,
                                actions,
                                target,
                                simulated,
                                moveCell,
                                budget);
                        }
                        if (!improves && followingProgress == null)
                            continue;

                        canRebuild = true;
                        rebuildHasDamage = rebuildHasDamage
                            || rebuildDamage != null
                            || (followingProgress != null && followingProgress.HasShot);
                        bestRebuildDistance = Math.Min(bestRebuildDistance, rebuildDistance);
                        bestFutureRebuildScore = Math.Max(
                            bestFutureRebuildScore,
                            followingProgress != null ? followingProgress.Score : 0d);
                    }
                }

                var destinationTargetDistance = (int)new MapPoint(moveCell)
                    .ManhattanDistanceTo(target.Position.Point);
                if (!EliotropePortalRules.ShouldMoveToNetworkPosition(
                    hasRoutedShot: damage != null,
                    hasVerifiedRebuild: canRebuild,
                    currentTargetDistance: currentTargetDistance,
                    destinationTargetDistance: destinationTargetDistance))
                    continue;

                var score = (damage != null ? 10000d + damage.Score : 0d)
                    + (rebuildHasDamage ? 12000d : canRebuild ? 2000d : 0d)
                    + bestFutureRebuildScore
                    + (bestRebuildDistance < int.MaxValue ? 3000d - bestRebuildDistance * 100d : 0d)
                    + (projectedDistance < int.MaxValue ? 3000d - projectedDistance * 100d : 0d)
                    + Math.Max(0, DistanceToNearestEnemy(ctx, moveCell) - currentEnemyDistance) * 50d
                    - new MapPoint(moveCell).ManhattanDistanceTo(target.Position.Point) * 50d
                    - path.MPCost * 20d;
                if (score <= bestScore)
                    continue;

                bestScore = score;
                bestCell = moveCell;
            }

            if (bestCell == null)
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format("portal rebuild_move_fast cell={0} score={1:0}", bestCell.Id, bestScore));
            var sourceCellId = ctx.Fighter.Cell.Id;
            var moved = actions.TryMoveToCell(
                bestCell,
                "eliotrope_rebuild_position",
                allowTackleRiskWithRemainingAp: ctx.Fighter.AP >= 3);
            if (moved && combatMemory != null)
            {
                combatMemory.RecordPositionOnlyMovement(
                    target.Id,
                    network.Signature,
                    sourceCellId,
                    bestCell.Id);
            }

            return moved;
        }

        private static bool TryMoveToPortalRebuildPosition(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || actions == null
                || target?.Cell == null
                || portalCells == null
                || portalCells.Count < 2)
                return false;

            var currentDistance = BestProjectedTargetDistance(ctx, target, portalCells, ctx.Fighter.Cell);
            var bestCell = (Cell)null;
            var bestScore = double.MinValue;
            var candidateCount = 0;

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var entry in portalCells)
                {
                    if (BudgetExceeded(budget))
                        break;

                    foreach (var plan in actions.FindCastPlansOnCell(spellId, entry))
                    {
                        if (BudgetExceeded(budget))
                            break;

                        var moveCell = plan?.MoveCell;
                        if (moveCell == null
                            || moveCell.Id == ctx.Fighter.Cell.Id
                            || !IsSafePortalNetworkMove(ctx, portalCells, moveCell)
                            || actions.MovePathUsesTeamActivePortal(moveCell)
                            || actions.MovePathRisksTackle(moveCell))
                            continue;

                        candidateCount++;

                        var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                            ctx.Fighter,
                            moveCell,
                            entry,
                            entry,
                            portalCells);
                        var spawn = projection.TargetedCell;
                        if (!projection.IsCastedInPortal || spawn == null)
                            continue;

                        var remaining = portalCells.ToList();
                        if (remaining.Count >= MaxPortals)
                        {
                            var removed = GetServerRemovedPortal(ctx)?.CenterCell;
                            if (removed != null)
                                remaining.RemoveAll(cell => cell.Id == removed.Id);
                        }

                        if (!IsFreeFuturePortalSpawnCell(ctx, remaining, spawn))
                            continue;

                        var simulated = BuildSimulatedPortalCells(remaining, spawn);
                        var damage = FindProjectedDamageChoice(
                            ctx,
                            actions,
                            target,
                            simulated,
                            Math.Max(0, ctx.Fighter.AP - 1),
                            moveCell,
                            allowMovement: false,
                            budget: budget);
                        var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, moveCell);
                        if (damage == null && projectedDistance == int.MaxValue)
                            continue;

                        var score = (damage != null ? 10000d + damage.Score : 0d)
                            - (projectedDistance < int.MaxValue ? projectedDistance * 100d : 100000d)
                            - plan.MovementCost * 30d;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestCell = moveCell;
                        }
                    }
                }
            }

            if (bestCell == null)
            {
                var currentTargetDistance = (int)new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(target.Position.Point);
                var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
                foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
                {
                    if (BudgetExceeded(budget) || point == null || point.CellId == ctx.Fighter.Cell.Id)
                        break;

                    var moveCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                    if (moveCell == null
                        || !IsSafePortalNetworkMove(ctx, portalCells, moveCell)
                        || actions.MovePathUsesTeamActivePortal(moveCell)
                        || actions.MovePathRisksTackle(moveCell))
                        continue;

                    var targetDistance = (int)new MapPoint(moveCell).ManhattanDistanceTo(target.Position.Point);
                    if (targetDistance >= currentTargetDistance)
                        continue;

                    var path = pathfinder.FindPath(ctx.Fighter.Position.Point, point, false, ctx.Fighter.MP);
                    if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                        continue;

                    var score = -targetDistance * 100d
                        + DistanceToNearestEnemy(ctx, moveCell) * 10d
                        - path.MPCost * 20d;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCell = moveCell;
                    }
                }
            }

            if (bestCell == null)
            {
                var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
                foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
                {
                    if (BudgetExceeded(budget) || point == null || point.CellId == ctx.Fighter.Cell.Id)
                        break;

                    var moveCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                    if (moveCell == null
                        || !IsSafePortalNetworkMove(ctx, portalCells, moveCell)
                        || actions.MovePathUsesTeamActivePortal(moveCell)
                        || actions.MovePathRisksTackle(moveCell))
                        continue;

                    var path = pathfinder.FindPath(ctx.Fighter.Position.Point, point, false, ctx.Fighter.MP);
                    if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                        continue;

                    var damage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        target,
                        portalCells,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        moveCell,
                        allowMovement: false,
                        budget: budget);
                    var projectedDistance = BestProjectedTargetDistance(ctx, target, portalCells, moveCell);
                    var improvesProjection = projectedDistance < int.MaxValue
                        && (currentDistance == int.MaxValue || projectedDistance < currentDistance);
                    if (!improvesProjection && damage == null)
                        continue;

                    var score = (damage != null ? 10000d + damage.Score : 0d)
                        - (projectedDistance < int.MaxValue ? projectedDistance * 100d : 100000d)
                        + DistanceToNearestEnemy(ctx, moveCell) * 10d
                        - path.MPCost * 20d;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCell = moveCell;
                    }
                }
            }

            // No immediate projection improvement is possible from the
            // current cell. Still move to a safe cell from which Portal or
            // Flexible can target an existing portal on the next turn.
            if (bestCell == null)
            {
                var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
                foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
                {
                    if (BudgetExceeded(budget) || point == null || point.CellId == ctx.Fighter.Cell.Id)
                        break;

                    var moveCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                    if (moveCell == null
                        || !IsSafePortalNetworkMove(ctx, portalCells, moveCell)
                        || actions.MovePathUsesTeamActivePortal(moveCell)
                        || actions.MovePathRisksTackle(moveCell))
                        continue;

                    var path = pathfinder.FindPath(ctx.Fighter.Position.Point, point, false, ctx.Fighter.MP);
                    if (path == null || path.IsEmpty() || path.MPCost > ctx.Fighter.MP)
                        continue;

                    var bestFutureDistance = int.MaxValue;
                    var canRebuildNextTurn = false;
                    foreach (var spellId in PortalSpellIds)
                    {
                        if (!actions.IsSpellKnown(spellId))
                            continue;

                        foreach (var entry in portalCells)
                        {
                            if (!actions.CanCastOnCellFromCell(spellId, moveCell, entry))
                                continue;

                            var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                                ctx.Fighter,
                                moveCell,
                                entry,
                                entry,
                                portalCells);
                            if (!projection.IsCastedInPortal || projection.TargetedCell == null)
                                continue;

                            var remaining = portalCells.ToList();
                            if (remaining.Count >= MaxPortals)
                            {
                                var removed = GetServerRemovedPortal(ctx)?.CenterCell;
                                if (removed != null)
                                    remaining.RemoveAll(cell => cell.Id == removed.Id);
                            }

                            if (!IsFreeFuturePortalSpawnCell(ctx, remaining, projection.TargetedCell))
                                continue;

                            canRebuildNextTurn = true;
                            var simulated = BuildSimulatedPortalCells(remaining, projection.TargetedCell);
                            bestFutureDistance = Math.Min(
                                bestFutureDistance,
                                BestProjectedTargetDistance(ctx, target, simulated, moveCell));
                        }

                        foreach (var spawnCell in ctx.Fighter.Fight.Map.Cells
                            .Where(cell => cell != null)
                            .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                            .Take(48))
                        {
                            if (!IsFreeFuturePortalSpawnCell(ctx, portalCells, spawnCell)
                                || !actions.CanCastOnCellFromCell(spellId, moveCell, spawnCell))
                                continue;

                            canRebuildNextTurn = true;
                            var simulated = BuildSimulatedPortalCells(portalCells, spawnCell);
                            bestFutureDistance = Math.Min(
                                bestFutureDistance,
                                BestProjectedTargetDistance(ctx, target, simulated, moveCell));
                        }
                    }

                    if (!canRebuildNextTurn)
                        continue;

                    var score = (bestFutureDistance < int.MaxValue
                            ? 3000d - bestFutureDistance * 100d
                            : 0d)
                        + DistanceToNearestEnemy(ctx, moveCell) * 10d
                        - path.MPCost * 20d;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCell = moveCell;
                    }
                }
            }

            if (bestCell == null)
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format(
                        "portal rebuild reposition unavailable candidates={0} mp={1} currentProjectionDistance={2}",
                        candidateCount,
                        ctx.Fighter.MP,
                        currentDistance));
                return false;
            }

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal rebuild reposition cell={0} score={1:0} currentProjectionDistance={2}",
                    bestCell.Id,
                    bestScore,
                    currentDistance));
            return actions.TryMoveToCell(
                bestCell,
                "eliotrope_rebuild_position",
                allowTackleRiskWithRemainingAp: false);
        }

        private static bool TryCloseNearestPortal(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Portal> portals,
            bool recovery = false)
        {
            if (ctx?.Fighter?.Cell == null
                || actions == null
                || ctx.Fighter.AP <= 0
                || !actions.IsSpellKnown(Neutral))
                return false;

            var activePortalCount = (portals ?? Array.Empty<Portal>())
                .Count(portal => portal?.CenterCell != null
                    && portal.IsActive
                    && !portal.IsNeutral);
            if (!recovery
                && !EliotropePortalRules.ShouldClosePortalAtTurnEnd(
                    ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true,
                    activePortalCount))
            {
                return false;
            }

            if (recovery && CountPortalSetupDecisionsThisTurn(ctx) > 0)
                return false;

            if (ctx.Trace?.HasMarker(AdventurerDecisionMarker.EliotropePortalSafetyClosed) == true)
                return false;

            var target = actions.SelectBestEnemy();
            var network = EliotropePortalNetworkState.Capture(ctx);
            var combatMemory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            var targetId = target?.Id ?? 0d;

            var ownedPortals = (portals ?? Array.Empty<Portal>())
                .Where(portal => portal?.CenterCell != null
                    && portal.IsActive
                    && !portal.IsNeutral
                    && portal.Caster == ctx.Fighter
                    && ctx.Fighter.Fight.GetOneFighter(portal.CenterCell) == null
                    && (combatMemory == null
                        || combatMemory.CanNeutralizePortal(
                            targetId,
                            network.Signature,
                            portal.CenterCell.Id)))
                .OrderBy(portal => new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(portal.CenterCell))
                .ThenBy(portal => portal.Id)
                .ToList();
            if (ownedPortals.Count == 0)
                return false;

            // Defensive arbitration: prefer a portal the enemies can actually
            // exploit (reach + threat delta above threshold + threat dominating
            // the portal's remaining offensive value) over the plain nearest
            // one. The recovery path keeps the historic nearest-first order.
            Portal neutralTarget;
            if (recovery)
            {
                neutralTarget = ownedPortals[0];
            }
            else
            {
                neutralTarget = ownedPortals[0];
                foreach (var portal in ownedPortals)
                {
                    var differential = EliotropeDefensiveNeutralRules.EvaluateThreatDifferential(
                        ctx,
                        ctx.Fighter,
                        portal);
                    var opportunity = OffensiveOpportunityThroughPortal(ctx, actions, portal, network);
                    if (EliotropeDefensiveNeutralRules.ShouldNeutralizePortal(
                            differential,
                            opportunity))
                    {
                        neutralTarget = portal;
                        ctx.Trace.Info(
                            "Eliotrope",
                            string.Format(
                                "defensive neutral selected portal={0} threat={1:0} without={2:0} opportunity={3:0}",
                                portal.CenterCell.Id,
                                differential.ThreatWithPortal,
                                differential.ThreatWithoutPortal,
                                opportunity));
                        break;
                    }
                }
            }

            var nearest = neutralTarget;
            if (!actions.CanCastOnCellFromCell(Neutral, ctx.Fighter.Cell, nearest.CenterCell))
            {
                ctx.Trace.Info(
                    "Eliotrope",
                    string.Format("portal safety close unavailable portal={0} reason=range_or_los", nearest.CenterCell.Id));
                return false;
            }

            if (!actions.TryCastOnCell(Neutral, nearest.CenterCell, "advisor: neutral closest portal at end turn"))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format("portal safety closed portal={0} finalCell={1}", nearest.CenterCell.Id, ctx.Fighter.Cell.Id));
            combatMemory?.RecordNeutralization(
                targetId,
                network.Signature,
                nearest.CenterCell.Id);
            ctx.Trace.Mark(AdventurerDecisionMarker.EliotropePortalSafetyClosed);
            return true;
        }

        /// <summary>
        /// Offensive opportunity still carried by one owned portal: the
        /// projected routed damage the Eliotrope could deal through the
        /// network on its next turn, measured from the best known portal
        /// damage plan against the current tactical target. This is the
        /// "keep the sniping line" term of the defensive arbitration.
        /// </summary>
        private static double OffensiveOpportunityThroughPortal(
            AdventurerContext ctx,
            AdventurerActions actions,
            Portal portal,
            EliotropePortalNetworkState network)
        {
            if (ctx?.Fighter == null || actions == null || portal == null)
                return 0d;

            var target = actions.SelectBestEnemy();
            if (target?.Cell == null)
                return 0d;

            var best = 0d;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || facts.Semantic.TotalAverageDamage <= 0
                    || facts.Spell?.CurrentSpellLevel == null
                    || facts.Spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                {
                    continue;
                }

                foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
                {
                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan == null)
                        continue;

                    // Only plans that actually route through the network
                    // depend on this portal — a direct cast is not an
                    // opportunity the portal carries. A routed plan needs a
                    // portal cell on the cast path (cast cell occupied by an
                    // active owned portal); a plan whose movement cost is zero
                    // and whose range covers the target from the current cell
                    // is direct.
                    var routed = PortalRoutingCoversPlan(ctx, plan, facts.SpellId);
                    if (!routed)
                        continue;

                    var casts = Math.Max(1, ctx.Fighter.AP / Math.Max(1, (int)facts.Spell.CurrentSpellLevel.ApCost));
                    best = Math.Max(
                        best,
                        facts.Semantic.TotalAverageDamage * Math.Min(casts, 3));
                }
            }

            return best;
        }

        private static bool PortalRoutingCoversPlan(
            AdventurerContext ctx,
            AdventurerCastPlan plan,
            int spellId)
        {
            if (ctx?.Fighter?.Fight == null || plan?.CastCell == null)
                return false;

            return ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Any(portal => portal != null
                    && portal.Caster == ctx.Fighter
                    && portal.IsActive
                    && portal.CenterCell != null
                    && portal.CenterCell.Id == plan.CastCell.Id);
        }

        private static Portal GetServerRemovedPortal(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight?.GetTriggers()
                ?.OfType<Portal>()
                .FirstOrDefault(portal => portal?.Caster != null
                    && portal.Caster.Team == ctx.Fighter.Team);
        }

        private static IReadOnlyList<Cell> GetPortalCellsAfterServerRemoval(
            AdventurerContext ctx,
            IReadOnlyList<Portal> portals)
        {
            var active = (portals ?? Array.Empty<Portal>())
                .Where(portal => portal?.CenterCell != null)
                .ToList();

            if (active.Count >= MaxPortals)
            {
                var removed = GetServerRemovedPortal(ctx);
                if (removed?.CenterCell != null)
                    active.RemoveAll(portal => portal.CenterCell.Id == removed.CenterCell.Id);
            }

            return active.Select(portal => portal.CenterCell).ToList();
        }

        private static IEnumerable<PortalPlacementChoice> EnumeratePortalPlacementOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Portal> portals,
            FightActor target)
        {
            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                var directCells = ctx.Fighter.Fight.Map.Cells.AsEnumerable();
                var portalCount = portals?.Count ?? 0;
                if (target?.Cell != null)
                {
                    var targetPoint = target.Position.Point;
                    var selfPoint = ctx.Fighter.Position.Point;
                    var portalPoints = portals
                        .Where(portal => portal?.CenterCell != null)
                        .Select(portal => new MapPoint(portal.CenterCell))
                        .ToList();

                    // Always keep castable cells only. When Portail has already
                    // hit MaxCastPerTurn the enumerator correctly returns empty.
                    directCells = directCells.Where(cell =>
                        cell != null
                        && actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, cell));

                    directCells = directCells
                        .Where(cell => cell != null)
                        .OrderBy(cell =>
                        {
                            var point = new MapPoint(cell);
                            var targetDistance = point.ManhattanDistanceTo(targetPoint);
                            var selfDistance = point.ManhattanDistanceTo(selfPoint);
                            var portalDistance = portalPoints.Count == 0
                                ? 0
                                : portalPoints.Min(portalPoint => point.ManhattanDistanceTo(portalPoint));
                            return EliotropePortalRules.ScoreOpeningCandidateOrder(
                                portalCount,
                                selfDistance,
                                targetDistance,
                                portalDistance);
                        })
                        .ThenBy(cell => cell.Id)
                    .Take(portalCount <= 1 ? 48 : portalCount >= MaxPortals ? 48 : 32);
                }

                foreach (var cell in directCells)
                {
                    if (!IsFreePortalSpawnCell(ctx, cell))
                        continue;

                    var plan = actions.FindCastPlanOnCell(spellId, cell);
                    if (plan != null)
                        yield return new PortalPlacementChoice(spellId, cell, cell, false, plan.MoveCell, plan.MovementCost);
                }

                if (portals.Count < 1)
                    continue;

                var portalCells = portals
                    .Where(portal => portal?.CenterCell != null)
                    .OrderBy(portal => portal.Id)
                    .Select(portal => portal.CenterCell)
                    .ToList();
                foreach (var portal in portals.Where(portal => portal?.CenterCell != null))
                {
                    var entry = portal.CenterCell;
                    foreach (var plan in actions.FindCastPlansOnCell(spellId, entry))
                    {
                        var simulatedCasterCell = plan.MoveCell ?? ctx.Fighter.Cell;
                        var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                            ctx.Fighter,
                            simulatedCasterCell,
                            entry,
                            entry,
                            portalCells);
                        var spawn = projection.TargetedCell;
                        if (!projection.IsCastedInPortal || !IsFreePortalSpawnCell(ctx, spawn))
                            continue;

                        yield return new PortalPlacementChoice(spellId, entry, spawn, true, plan.MoveCell, plan.MovementCost);
                    }
                }
            }
        }

        private static PortalPlacementChoice ScorePortalPlacement(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            IReadOnlyList<Cell> existingPortalCells,
            PortalPlacementChoice option,
            double baselineScore,
            Stopwatch budget)
        {
            if (ctx?.Fighter != null
                && ctx.Fighter.AP > 1
                && portals != null
                && portals.Count > 0
                && option.MoveCell != null
                && actions.MovePathRisksTackle(option.MoveCell))
            {
                return null;
            }

            var simulated = BuildSimulatedPortalCells(existingPortalCells, option.SpawnCell);
            var remainingAp = Math.Max(0, ctx.Fighter.AP - 1);
            var postPlacementCell = option.MoveCell ?? ctx.Fighter.Cell;
            // Opening (and any placement with MP left) must score walk-to-entry
            // shots. A no-movement search parks a two-portal network that the
            // caster cannot fire through from the current cell.
            var openingNetwork = (portals?.Count ?? 0) < 2;
            var searchWithMovement = openingNetwork || ctx.Fighter.MP > 0;
            // An opening network cannot fire the same turn by server rule: the
            // freshly placed portal stays inactive until the next placement.
            // Scoring a two-cell simulation unlocked same-turn shots that the
            // runtime always rejects, so the opening kept spending both setup
            // casts on a payoff it can never collect this turn.
            var immediateDamage = simulated.Count >= 3
                ? FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    simulated,
                    remainingAp,
                    searchWithMovement ? null : postPlacementCell,
                    allowMovement: searchWithMovement,
                    budget: budget)
                : null;
            // Opening pairs often need a short walk that FindCastPlanOnCell
            // misses while a reachable standing cell already opens the lane.
            if (immediateDamage == null
                && openingNetwork
                && simulated.Count >= 2
                && ctx.Fighter.MP > 0
                && !BudgetExceeded(budget))
            {
                immediateDamage = FindProjectedDamageAfterReposition(
                    ctx,
                    actions,
                    target,
                    simulated,
                    remainingAp,
                    budget);
            }
            var nextTurnDamage = simulated.Count >= 2
                ? FindProjectedDamageChoice(ctx, actions, target, simulated, ctx.Fighter.AP, budget: budget)
                : null;
            var futureDamage = simulated.Count >= 2 && simulated.Count < MaxPortals
                ? FindBestFuturePortalDamage(ctx, actions, target, simulated, budget)
                : null;
            var projectedLineHitsTarget = simulated.Count >= 2
                && ProjectedPortalLineHitsTarget(ctx, actions, target, simulated);
            var currentProjectedDistance = existingPortalCells.Count >= 2
                ? BestProjectedTargetDistance(ctx, target, existingPortalCells, ctx.Fighter.Cell)
                : int.MaxValue;
            var simulatedProjectedDistance = simulated.Count >= 2
                ? BestProjectedTargetDistance(ctx, target, simulated, postPlacementCell)
                : int.MaxValue;
            var projectionGain = currentProjectedDistance < int.MaxValue && simulatedProjectedDistance < int.MaxValue
                ? currentProjectedDistance - simulatedProjectedDistance
                : 0;
            var currentNearestPortalDistance = (existingPortalCells ?? Array.Empty<Cell>())
                .Where(cell => cell != null)
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            var targetDistanceGain = currentNearestPortalDistance < int.MaxValue
                ? currentNearestPortalDistance
                    - (int)new MapPoint(option.SpawnCell).ManhattanDistanceTo(target.Position.Point)
                : 0;
            var improvesProjection = projectionGain > 0;

            var acceptsRoutedExtension = portals != null
                && portals.Count >= 2
                && portals.Count < MaxPortals
                // These gains are calculated above for the simulated network.
                // Do not read the option fields here: they are only copied
                // after the acceptance check and are still zero at this point.
                && (option.CastThroughPortal || targetDistanceGain > 0 || projectionGain > 0)
                && option.SpawnCell != null;
            if (!acceptsRoutedExtension
                && !AcceptsPortalPlacement(
                    portals,
                    option,
                    baselineScore,
                    immediateDamage,
                    nextTurnDamage,
                    futureDamage,
                    projectedLineHitsTarget,
                    projectionGain,
                    targetDistanceGain))
                return null;

            option.ImmediateDamage = immediateDamage;
            option.NextTurnDamage = nextTurnDamage;
            option.FutureDamage = futureDamage;
            option.ProjectedLineHitsTarget = projectedLineHitsTarget;
            option.ImprovesProjection = improvesProjection;
            option.ProjectionGain = projectionGain;
            option.TargetDistanceGain = targetDistanceGain;
            option.Score = ScorePortalPlacementShape(ctx, actions, target, existingPortalCells, option, immediateDamage, nextTurnDamage, futureDamage, projectedLineHitsTarget, currentProjectedDistance, simulatedProjectedDistance);
            return option;
        }

        private static DamageChoice FindBestFuturePortalDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> currentPortalCells,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null || actions == null || currentPortalCells == null)
                return null;

            var portalCells = DistinctCells(currentPortalCells).ToList();
            if (portalCells.Count < 2 || portalCells.Count >= MaxPortals)
                return null;

            DamageChoice best = null;
            var options = RankFuturePortalOptions(ctx, target, portalCells, EnumerateSimulatedFuturePortalOptions(ctx, actions, portalCells))
                .Take(24)
                .ToList();

            foreach (var option in options)
            {
                if (BudgetExceeded(budget))
                    break;

                var futureCells = BuildSimulatedPortalCells(portalCells, option.SpawnCell);
                var damage = FindProjectedDamageChoice(ctx, actions, target, futureCells, Math.Max(0, ctx.Fighter.AP - 1), budget: budget);
                if (damage == null && futureCells.Count < MaxPortals)
                    damage = FindBestProjectedDamageAfterOneMorePortal(ctx, actions, target, futureCells, option, budget);

                if (damage == null)
                    continue;

                var adjustedScore = damage.Score - option.MovementCost * 35d + (option.CastThroughPortal ? 90d : 0d);
                if (best == null || adjustedScore > best.Score)
                {
                    best = new DamageChoice(
                        damage.SpellId,
                        damage.EntryCell,
                        damage.MoveCell,
                        damage.MovementCost,
                        damage.ApCost,
                        damage.EstimatedDamage,
                        adjustedScore,
                        damage.CastDistance,
                        damage.PortalMultiplier);
                }
            }

            return best;
        }

        private static DamageChoice FindBestProjectedDamageAfterOneMorePortal(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            PortalPlacementChoice firstFutureOption,
            Stopwatch budget)
        {
            DamageChoice best = null;
            var options = RankFuturePortalOptions(ctx, target, portalCells, EnumerateSimulatedFuturePortalOptions(ctx, actions, portalCells))
                .Take(18)
                .ToList();

            foreach (var option in options)
            {
                if (BudgetExceeded(budget))
                    break;

                var futureCells = BuildSimulatedPortalCells(portalCells, option.SpawnCell);
                var damage = FindProjectedDamageChoice(ctx, actions, target, futureCells, Math.Max(0, ctx.Fighter.AP - 2), budget: budget);
                if (damage == null)
                    continue;

                var adjustedScore = damage.Score
                    - firstFutureOption.MovementCost * 30d
                    - option.MovementCost * 25d
                    + (firstFutureOption.CastThroughPortal ? 70d : 0d)
                    + (option.CastThroughPortal ? 70d : 0d)
                    - 120d;

                if (best == null || adjustedScore > best.Score)
                {
                    best = new DamageChoice(
                        damage.SpellId,
                        damage.EntryCell,
                        damage.MoveCell,
                        damage.MovementCost,
                        damage.ApCost,
                        damage.EstimatedDamage,
                        adjustedScore,
                        damage.CastDistance,
                        damage.PortalMultiplier);
                }
            }

            return best;
        }

        private static IEnumerable<PortalPlacementChoice> RankFuturePortalOptions(
            AdventurerContext ctx,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            IEnumerable<PortalPlacementChoice> options)
        {
            if (ctx?.Fighter?.Cell == null || target?.Cell == null || portalCells == null)
                return options ?? Enumerable.Empty<PortalPlacementChoice>();

            var targetPoint = target.Position.Point;
            return (options ?? Enumerable.Empty<PortalPlacementChoice>())
                .OrderBy(option =>
                {
                    var simulated = BuildSimulatedPortalCells(portalCells, option.SpawnCell);
                    var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, option.MoveCell ?? ctx.Fighter.Cell);
                    var targetDistance = new MapPoint(option.SpawnCell).ManhattanDistanceTo(targetPoint);
                    return Math.Min(projectedDistance, targetDistance * 2);
                })
                .ThenByDescending(option => option.CastThroughPortal)
                .ThenBy(option => option.MovementCost)
                .ThenBy(option => option.SpawnCell.Id);
        }

        private static IEnumerable<PortalPlacementChoice> EnumerateSimulatedFuturePortalOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Cell> portalCells)
        {
            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var cell in ctx.Fighter.Fight.Map.Cells)
                {
                    if (!IsFreeFuturePortalSpawnCell(ctx, portalCells, cell))
                        continue;

                    var plan = actions.FindCastPlanOnCell(spellId, cell);
                    if (plan != null)
                        yield return new PortalPlacementChoice(spellId, cell, cell, false, plan.MoveCell, plan.MovementCost);
                }

                foreach (var entry in portalCells)
                {
                    var plan = actions.FindCastPlanOnCell(spellId, entry);
                    if (plan == null)
                        continue;

                    var simulatedCasterCell = plan.MoveCell ?? ctx.Fighter.Cell;
                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        simulatedCasterCell,
                        entry,
                        entry,
                        portalCells);
                    var spawn = projection.TargetedCell;
                    if (!projection.IsCastedInPortal || !IsFreeFuturePortalSpawnCell(ctx, portalCells, spawn))
                        continue;

                    yield return new PortalPlacementChoice(spellId, entry, spawn, true, plan.MoveCell, plan.MovementCost);
                }
            }
        }

        private static double ScorePortalPlacementShape(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> existingPortalCells,
            PortalPlacementChoice option,
            DamageChoice immediateDamage,
            DamageChoice nextTurnDamage,
            DamageChoice futureDamage,
            bool projectedLineHitsTarget,
            int currentProjectedDistance,
            int simulatedProjectedDistance)
        {
            var simulated = BuildSimulatedPortalCells(existingPortalCells, option.SpawnCell);
            var map = ctx.Fighter.Fight.Map;
            var casterCell = option.MoveCell ?? ctx.Fighter.Cell;
            double score = 0d;

            // --- Core: distance-to-target scoring (calibrated, ticket #10) ---
            var topology = PortalNetworkTopology.Build(simulated);
            var targetPoint = target.Position.Point;
            var bestProjectionDistance = int.MaxValue;
            var exactHitEntries = 0;

            if (topology != null && topology.CanProject)
            {
                var coverage = PortalCoverage.Compute(topology, casterCell, map);
                if (coverage != null)
                {
                    // Find the closest projection to the target
                    foreach (var eid in topology.PortalCellIds)
                    {
                        var projected = coverage.GetProjectedCell(eid);
                        if (projected == null)
                            continue;

                        var dist = (int)new MapPoint(projected).ManhattanDistanceTo(targetPoint);
                        if (dist < bestProjectionDistance)
                            bestProjectionDistance = dist;

                        if (dist == 0)
                        {
                            exactHitEntries++;
                            // Bonus: projection distance for exact hits
                            var chain = topology.GetChain(eid);
                            score += Math.Min(200d, (chain.Count - 1) * 50d);
                        }
                    }

                    if (bestProjectionDistance == 0)
                    {
                        // Exact hit on priority target — massive bonus
                        score += 2000d;
                        // Redundancy bonus
                        if (exactHitEntries > 1)
                            score += (exactHitEntries - 1) * 120d;
                        // Secondary target coverage
                        foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
                        {
                            if (enemy?.Cell == null || !enemy.IsAlive() || enemy.Cell.Id == target.Cell.Id)
                                continue;
                            if (coverage.IsCellCovered(enemy.Cell.Id))
                                score += 150d;
                        }
                    }
                    else if (bestProjectionDistance < int.MaxValue)
                    {
                        // Close miss — score decreases with distance
                        // This gives a gradient for the optimizer to climb
                        score += 2000d - bestProjectionDistance * 300d;
                    }
                }
            }

            // The real server projection is the final authority. Keep the
            // topology score as a small tie-breaker, but make the choice follow
            // the distance returned by PreviewPortalProjection.
            if (simulatedProjectedDistance < int.MaxValue)
                score += 4000d - simulatedProjectedDistance * 250d;
            else
                score -= 3000d;

            if (currentProjectedDistance < int.MaxValue
                && simulatedProjectedDistance < int.MaxValue)
            {
                score += (currentProjectedDistance - simulatedProjectedDistance) * 600d;
            }

            // --- Fallback: use damage estimates only when no projection at all ---
            if (bestProjectionDistance == int.MaxValue && score < 1d)
            {
                if (immediateDamage != null)
                    score += 1500d + immediateDamage.Score;
                else if (nextTurnDamage != null)
                    score += 800d + nextTurnDamage.Score;
                else if (futureDamage != null)
                    score += 420d + futureDamage.Score;
            }

            // Opening must prefer a second portal that unlocks a real shot now.
            // Without this bias the search accepts any near/far pair and leaves
            // the turn with projected_miss only.
            if (existingPortalCells.Count <= 1 && immediateDamage != null)
                score += 8000d + immediateDamage.Score;
            else if (existingPortalCells.Count == 1 && immediateDamage == null)
                score -= 2500d;

            if (projectedLineHitsTarget)
                score += 250d;
            else if (simulatedProjectedDistance < int.MaxValue)
            {
                if (currentProjectedDistance < int.MaxValue && simulatedProjectedDistance < currentProjectedDistance)
                    score += (currentProjectedDistance - simulatedProjectedDistance) * 120d;
                score -= simulatedProjectedDistance * 18d;
            }

            var targetDistance = new MapPoint(option.SpawnCell).ManhattanDistanceTo(target.Position.Point);
            var selfDistance = ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(option.SpawnCell));
            if (existingPortalCells.Count == 0)
            {
                // The first portal is the far anchor. The second portal will
                // advance toward the target, maximizing the opening chain.
                score += 200d;
                score -= selfDistance * 3d;
                score += EliotropePortalRules.ScoreOpeningAnchor(
                    existingPortalCells.Count,
                    targetDistance);
            }
            else
            {
                score += existingPortalCells.Count <= 1
                    ? EliotropePortalRules.ScoreOpeningAnchor(
                        existingPortalCells.Count,
                        targetDistance)
                    : -targetDistance * 8d;
            }

            score += Math.Min(8, DistanceToNearestEnemy(ctx, option.SpawnCell)) * 4d;

            if (selfDistance >= 2 && selfDistance <= 5)
                score += 45d;

            if (option.CastThroughPortal)
                score += 120d;

            if (option.SpellId == FlexiblePortal)
                score += 15d;

            score -= option.MovementCost * 35d;

            return score;
        }

        private static bool ProjectedPortalLineHitsTarget(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> portalCells)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null || actions == null || target?.Cell == null || portalCells == null)
                return false;

            foreach (var entry in portalCells)
            {
                var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                    ctx.Fighter,
                    ctx.Fighter.Cell,
                    entry,
                    entry,
                    portalCells);
                if (!projection.IsCastedInPortal || projection.TargetedCell == null)
                    continue;

                foreach (var spell in GetPortalDamageSpells(ctx, actions))
                {
                    if (actions.WouldDamageHitTarget(spell.SpellId, target, projection.TargetedCell))
                        return true;
                }
            }

            return false;
        }

        private static int BestProjectedTargetDistance(
            AdventurerContext ctx,
            FightActor target,
            IReadOnlyList<Cell> portalCells,
            Cell casterCell)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null || target?.Cell == null || portalCells == null || casterCell == null)
                return int.MaxValue;

            var targetPoint = target.Position.Point;
            var best = int.MaxValue;
            foreach (var entry in portalCells)
            {
                if (entry == null)
                    continue;

                var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                    ctx.Fighter,
                    casterCell,
                    entry,
                    entry,
                    portalCells);
                if (!projection.IsCastedInPortal || projection.TargetedCell == null)
                    continue;

                var distance = (int)new MapPoint(projection.TargetedCell).ManhattanDistanceTo(targetPoint);
                if (distance < best)
                    best = distance;
            }

            return best;
        }

        private static bool AcceptsPortalPlacement(
            IReadOnlyList<Portal> portals,
            PortalPlacementChoice option,
            double baselineScore,
            DamageChoice immediateDamage,
            DamageChoice nextTurnDamage,
            DamageChoice futureDamage,
            bool projectedLineHitsTarget,
            int projectionGain,
            int targetDistanceGain)
        {
            var count = portals?.Count ?? 0;

            // 0-3 portals: keep building toward a full chain. Scoring still
            // ranks verified shots first; acceptance must not block the 3rd/4th
            // portal when the current pair cannot fire.
            var hasVerifiedPayoff = EliotropePortalRules.ShouldAcceptVerifiedPortalSetup(
                immediateDamage != null,
                nextTurnDamage != null,
                futureDamage != null,
                projectedLineHitsTarget);
            if (count < 4)
                return EliotropePortalRules.ShouldAcceptPortalSetup(count, hasVerifiedPayoff);

            // 4 portals: replacing requires clear improvement.
            if (immediateDamage != null
                && immediateDamage.Score >= Math.Max(1d, baselineScore) * ImmediatePortalGainRatio)
            {
                return true;
            }

            return nextTurnDamage != null
                && nextTurnDamage.Score >= Math.Max(1d, baselineScore) * NextTurnPortalGainRatio;
        }

        private static IReadOnlyList<Cell> BuildSimulatedPortalCells(
            IReadOnlyList<Cell> existingCells,
            Cell spawnCell)
        {
            return (existingCells ?? Array.Empty<Cell>())
                .Concat(new[] { spawnCell })
                .Where(cell => cell != null)
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .ToList();
        }

        private static IReadOnlyList<Cell> BuildSimulatedPortalCellsAfterServerPlacement(
            IReadOnlyList<Cell> existingCells,
            Cell spawnCell)
        {
            var ordered = DistinctCells(existingCells).ToList();
            if (ordered.Count >= MaxPortals)
                ordered.RemoveAt(0);

            if (spawnCell != null && ordered.All(cell => cell.Id != spawnCell.Id))
                ordered.Add(spawnCell);

            return ordered;
        }

        private static FuturePortalProgress FindBestFollowingPortalProgress(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> currentPortalCells,
            Cell casterCell,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || actions == null
                || target?.Cell == null
                || currentPortalCells == null
                || currentPortalCells.Count < 2)
            {
                return null;
            }

            var portalCells = DistinctCells(currentPortalCells).ToList();
            var serverNetwork = EliotropePortalNetworkState.Capture(ctx);
            if (portalCells.Count >= MaxPortals
                && !serverNetwork.CanRemoveTeamPortalAtCell(portalCells[0].Id))
            {
                return null;
            }

            var planningCell = casterCell ?? ctx.Fighter.Cell;
            var baselineDistance = BestProjectedTargetDistance(ctx, target, portalCells, planningCell);
            var baselineNearest = portalCells
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            FuturePortalProgress best = null;
            var evaluated = 0;

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var entry in portalCells)
                {
                    if (BudgetExceeded(budget) || evaluated >= 24)
                        return best;
                    if (!actions.CanCastOnCellFromCell(spellId, planningCell, entry))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        planningCell,
                        entry,
                        entry,
                        portalCells);
                    if (!projection.IsCastedInPortal || projection.TargetedCell == null)
                        continue;

                    ScoreFollowingPlacement(projection.TargetedCell, true);
                }

                foreach (var spawn in ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null)
                    .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .ThenBy(cell => new MapPoint(cell).ManhattanDistanceTo(new MapPoint(planningCell)))
                    .Take(24))
                {
                    if (BudgetExceeded(budget) || evaluated >= 24)
                        return best;
                    if (!actions.CanCastOnCellFromCell(spellId, planningCell, spawn))
                        continue;

                    ScoreFollowingPlacement(spawn, false);
                }
            }

            return best;

            void ScoreFollowingPlacement(Cell spawnCell, bool castThroughPortal)
            {
                evaluated++;
                var cellsKeptByServer = portalCells.Count >= MaxPortals
                    ? portalCells.Skip(1).ToList()
                    : portalCells;
                if (!IsFreeFuturePortalSpawnCell(ctx, cellsKeptByServer, spawnCell))
                    return;

                var simulated = BuildSimulatedPortalCellsAfterServerPlacement(portalCells, spawnCell);
                var damage = FindProjectedDamageChoice(
                    ctx,
                    actions,
                    target,
                    simulated,
                    Math.Max(0, ctx.Fighter.AP - 1),
                    planningCell,
                    allowMovement: false,
                    budget: budget);
                var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, planningCell);
                var nearest = simulated
                    .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                var projectionGain = projectedDistance < int.MaxValue
                    && (baselineDistance == int.MaxValue || projectedDistance < baselineDistance);
                var targetGain = nearest < int.MaxValue
                    && (baselineNearest == int.MaxValue || nearest < baselineNearest);
                var improves = projectionGain || targetGain;
                if (damage == null && !improves)
                    return;

                var score = (damage != null ? 16000d + damage.Score : 0d)
                    + (projectionGain ? 4000d + Math.Max(0, baselineDistance - projectedDistance) * 250d : 0d)
                    + (targetGain ? 1500d + Math.Max(0, baselineNearest - nearest) * 100d : 0d)
                    + (castThroughPortal ? 150d : 0d);
                if (best == null || score > best.Score)
                    best = new FuturePortalProgress(damage != null, improves, score);
            }
        }

        private static double EstimateBestDirectDamageScore(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target?.Cell == null)
                return 0d;

            var best = 0d;
            foreach (var spell in GetPortalDamageSpells(ctx, actions))
            {
                if (spell.ApCost > ctx.Fighter.AP)
                    continue;

                var plan = actions.FindCastPlan(spell.SpellId, target);
                if (plan == null)
                    continue;

                var usefulDamage = target.LifePoints > 0
                    ? Math.Min(spell.EstimatedDamage, target.LifePoints)
                    : spell.EstimatedDamage;
                var score = usefulDamage
                    + BreedElementPriorityRegistry.GetBonus(ctx, spell.SpellId) * 3d
                    - plan.MovementCost * 45d;
                if (score > best)
                    best = score;
            }

            return best;
        }

        private static IEnumerable<PortalDamageSpell> GetPortalDamageSpells(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var ordered = BreedElementPriorityRegistry.GetOrderedSpells(ctx).ToList();
            return actions.GetKnownSpellFacts()
                .Where(facts => facts != null && facts.Spell != null)
                .Where(facts => BreedElementPriorityRegistry.GetBonus(ctx, facts.SpellId) > 0d
                    || RoutedPayloadSpells.Contains(facts.SpellId))
                // Therapie pulls the target; through a portal it lands enemies on
                // portal cells, collapses the network, then stalls the turn.
                .Where(facts => facts.SpellId != Therapie)
                .Select(facts => new PortalDamageSpell(
                    facts.SpellId,
                    facts.Spell.CurrentSpellLevel != null ? (int)facts.Spell.CurrentSpellLevel.ApCost : 0,
                    EstimateDamage(facts)))
                .Where(spell => spell.EstimatedDamage > 0 || spell.SpellId == Aplomb)
                .OrderBy(spell => spell.SpellId == Aplomb
                    ? 0
                    : RoutedPayloadSpells.Contains(spell.SpellId) ? 1 : 2)
                .ThenBy(spell =>
                {
                    var index = ordered.IndexOf(spell.SpellId);
                    return index < 0 ? int.MaxValue : index;
                })
                .ThenByDescending(spell => spell.EstimatedDamage)
                .ThenBy(spell => spell.SpellId);
        }

        private static int EstimateDamage(AdventurerSpellFacts facts)
        {
            if (facts?.Semantic == null)
                return facts != null && facts.SpellId == Aplomb ? 34 : 0;

            if (facts.SpellId == Aplomb && facts.Semantic.TotalAverageDamage <= 0)
                return 34;

            return facts.Semantic.TotalAverageDamage;
        }

        private static IEnumerable<Portal> GetTeamActivePortals(AdventurerContext ctx)
        {
            return GetTeamPortals(ctx)
                .Where(portal => portal.IsActive
                    && !portal.IsNeutral
                    && portal.CenterCell != null
                    && ctx.Fighter.Fight.GetOneFighter(portal.CenterCell) == null)
                .OrderBy(portal => portal.Id)
                .ToList();
        }

        private static IEnumerable<Portal> GetTeamPortals(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight == null)
                return Enumerable.Empty<Portal>();

            return ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster != null
                    && portal.Caster.Team == ctx.Fighter.Team
                    && !portal.IsNeutral
                    && portal.CenterCell != null)
                .OrderBy(portal => portal.Id)
                .ToList();
        }

        private static IEnumerable<Cell> DistinctCells(IEnumerable<Cell> cells)
        {
            return (cells ?? Enumerable.Empty<Cell>())
                .Where(cell => cell != null)
                .GroupBy(cell => cell.Id)
                .Select(group => group.First());
        }

        private static bool IsFreePortalSpawnCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return false;

            return cell.Walkable
                && !cell.NonWalkableDuringFight
                && ctx.Fighter.Fight.IsCellFree(cell)
                && !ctx.Fighter.Fight.GetTriggers()
                    .OfType<Portal>()
                    .Any(portal => portal.CenterCell != null && portal.CenterCell.Id == cell.Id);
        }

        private static bool IsFreeFuturePortalSpawnCell(AdventurerContext ctx, IReadOnlyList<Cell> simulatedPortals, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null
                || cell == null
                || !cell.Walkable
                || cell.NonWalkableDuringFight
                || ctx.Fighter.Fight.GetOneFighter(cell) != null)
                return false;

            if ((simulatedPortals ?? Array.Empty<Cell>())
                .Any(portalCell => portalCell != null && portalCell.Id == cell.Id))
                return false;

            var existingPortal = ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .FirstOrDefault(portal => portal?.CenterCell != null && portal.CenterCell.Id == cell.Id);
            if (existingPortal == null)
                return true;

            // Only the portal that the server removes first may be reused
            // while the team is full. Neutral or active other portals remain
            // occupied cells.
            var removed = GetServerRemovedPortal(ctx);
            return removed != null && removed.Id == existingPortal.Id;
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }

        // --- Coverage & Repositioning (tickets #6, #7) ---

        /// <summary>
        /// Checks whether the priority target is covered by the current portal network.
        /// Used for reactive repositioning detection.
        /// </summary>
        private static bool IsTargetCoveredByNetwork(
            AdventurerContext ctx,
            FightActor target,
            IReadOnlyList<Cell> portalCells)
        {
            if (ctx?.Fighter?.Fight?.Map == null || target?.Cell == null || portalCells == null || portalCells.Count < 2)
                return false;

            var topology = PortalNetworkTopology.Build(portalCells);
            if (topology == null || !topology.CanProject)
                return false;

            var coverage = PortalCoverage.Compute(topology, ctx.Fighter.Cell, ctx.Fighter.Fight.Map);
            return coverage != null && coverage.IsCellCovered(target.Cell.Id);
        }

        /// <summary>
        /// Reactive portal repositioning: replace the least useful portal when the
        /// priority target is no longer covered by the network.
        /// </summary>
        private static bool TryRepositionPortalFast(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || actions == null
                || target?.Cell == null
                || portals == null
                || portals.Count < 2
                || CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx)
                || !CanPlaceWithoutBreakingAllyPortal(ctx, portals))
                return false;

            // Anti-spiral lock: two consecutive turns placed portals without a
            // routed shot while the network was already full. One more
            // replacement would be the measured spiral; fire-or-move only.
            var combatMemory = ctx.Brain?.GetOrCreateFightState(
                "eliotrope.combat-memory",
                () => new EliotropeCombatMemory());
            var isAtServerLimit = EliotropePortalNetworkState.Capture(ctx).IsAtServerLimit;
            if (combatMemory != null && combatMemory.ShouldLockChainAgainstSpiral(isAtServerLimit))
            {
                ctx.Trace.Info("Eliotrope", "portal reposition rejected reason=chain_spiral_lock");
                return false;
            }

            var removed = GetServerRemovedPortal(ctx);
            if (removed?.CenterCell == null || removed.Caster != ctx.Fighter)
                return false;

            var activeCells = portals
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();
            var remaining = activeCells
                .Where(cell => cell.Id != removed.CenterCell.Id)
                .ToList();
            var baselineProjectedDistance = BestProjectedTargetDistance(
                ctx,
                target,
                activeCells,
                ctx.Fighter.Cell);
            PortalPlacementChoice best = null;
            var bestScore = double.MinValue;
            var futureSearches = 0;

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var entry in activeCells)
                {
                    if (!actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, entry))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        ctx.Fighter.Cell,
                        entry,
                        entry,
                        activeCells);
                    var spawn = projection.TargetedCell;
                    if (!projection.IsCastedInPortal
                        || spawn == null
                        || !IsFreeFuturePortalSpawnCell(ctx, remaining, spawn))
                        continue;

                    var simulated = BuildSimulatedPortalCells(remaining, spawn);
                    var damage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        target,
                        simulated,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        ctx.Fighter.Cell,
                        allowMovement: false,
                        budget: budget);
                    var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, ctx.Fighter.Cell);
                    var projectedLineHitsTarget = ProjectedPortalLineHitsTarget(
                        ctx,
                        actions,
                        target,
                        simulated);
                    var improvesProjection = projectedDistance < int.MaxValue
                        && (baselineProjectedDistance == int.MaxValue
                            || projectedDistance < baselineProjectedDistance);
                    FuturePortalProgress followingProgress = null;
                    if (damage == null
                        && !projectedLineHitsTarget
                        && !improvesProjection
                        && futureSearches < 8
                        && !BudgetExceeded(budget))
                    {
                        futureSearches++;
                        followingProgress = FindBestFollowingPortalProgress(
                            ctx,
                            actions,
                            target,
                            simulated,
                            ctx.Fighter.Cell,
                            budget);
                    }
                    // NOTE: accepting a projection-only gain here is deliberate.
                    // A stricter shot-promise gate was tried and regressed the
                    // runtime (17 setup casts, zero routed damage): without a
                    // replacement lane the controller falls into the extension
                    // branch and spams placements. The projection gain keeps
                    // the network marching toward the target while a shot is
                    // pending.
                    if (!EliotropePortalRules.ShouldReplaceFullNetworkPortal(
                        damage != null,
                        projectedLineHitsTarget,
                        followingProgress != null && followingProgress.HasShot)
                        && !improvesProjection)
                        continue;

                    var score = (projectedDistance < int.MaxValue ? 5000d - projectedDistance * 250d : -1000d)
                        + (damage != null ? 10000d + damage.Score : 2000d)
                        + (improvesProjection ? 2500d : 0d)
                        + (followingProgress != null ? followingProgress.Score : 0d);
                    if (score <= bestScore)
                        continue;

                    bestScore = score;
                    best = new PortalPlacementChoice(spellId, entry, spawn, true, null, 0);
                }

                // A full network may also need a direct replacement. Keep the
                // search bounded and accept it only when the real server
                // projection becomes closer to the tactical target.
                foreach (var spawn in ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null)
                    .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                    .Where(cell => IsFreeFuturePortalSpawnCell(ctx, remaining, cell)
                        && actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, cell))
                    .Take(48))
                {
                    if (BudgetExceeded(budget))
                        continue;

                    var simulated = BuildSimulatedPortalCells(remaining, spawn);
                    var damage = FindProjectedDamageChoice(
                        ctx,
                        actions,
                        target,
                        simulated,
                        Math.Max(0, ctx.Fighter.AP - 1),
                        ctx.Fighter.Cell,
                        allowMovement: false,
                        budget: budget);
                    var projectedDistance = BestProjectedTargetDistance(ctx, target, simulated, ctx.Fighter.Cell);
                    var projectedLineHitsTarget = ProjectedPortalLineHitsTarget(
                        ctx,
                        actions,
                        target,
                        simulated);
                    var improvesProjection = projectedDistance < int.MaxValue
                        && (baselineProjectedDistance == int.MaxValue
                            || projectedDistance < baselineProjectedDistance);
                    FuturePortalProgress followingProgress = null;
                    if (damage == null
                        && !projectedLineHitsTarget
                        && !improvesProjection
                        && futureSearches < 8
                        && !BudgetExceeded(budget))
                    {
                        futureSearches++;
                        followingProgress = FindBestFollowingPortalProgress(
                            ctx,
                            actions,
                            target,
                            simulated,
                            ctx.Fighter.Cell,
                            budget);
                    }
                    // Same note as the routed-entry branch: projection-only
                    // acceptance is what keeps the full network usable while
                    // the shot is pending; a stricter gate regressed runtime.
                    if (!EliotropePortalRules.ShouldReplaceFullNetworkPortal(
                        damage != null,
                        projectedLineHitsTarget,
                        followingProgress != null && followingProgress.HasShot)
                        && !improvesProjection)
                        continue;

                    var score = (projectedDistance < int.MaxValue ? 7000d - projectedDistance * 250d : -1000d)
                        + (damage != null ? 10000d + damage.Score : 0d)
                        + (improvesProjection ? 2500d : 0d)
                        + (followingProgress != null ? followingProgress.Score : 0d);
                    if (score <= bestScore)
                        continue;

                    bestScore = score;
                    best = new PortalPlacementChoice(spellId, spawn, spawn, false, null, 0);
                }
            }

            if (best == null)
                return false;

            if (!actions.Execute(new AdventurerCandidate
            {
                SpellId = best.SpellId,
                CastCell = best.CastCell,
                IsSetup = true,
                AllowLowPayoffMove = true,
                ApCost = 1,
                FollowUpScore = 30d,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 30d,
                MechanicPayoffReason = "full-network replacement was scored against a target-directed projection",
                AbandonCondition = "replacement no longer improves a safe target-directed portal projection",
                Reason = "advisor: fast full-network rebuild"
            }))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal reposition_fast replaced={0} entry={1} spawn={2} score={3:0}",
                    removed.CenterCell.Id,
                    best.CastCell.Id,
                    best.SpawnCell.Id,
                    bestScore));

            // The replacement search already burned the shared planning clock.
            // Without a budget-free damage probe here, the turn ends on the
            // placement and the next pass scores a changed topology, which is
            // the measured loop behind 14-18 placements for 2-6 routed shots.
            // The network was already full here (replacement precondition), so
            // the probe never competes with an unfinished chain build.
            if (ctx.Fighter.AP > 0
                && TryExploitActivePortalNetwork(ctx, actions, target, budget: null))
            {
                ctx.Trace.Info("Eliotrope", "portal reposition_fast immediate shot executed");
                return true;
            }

            return true;
        }

        private static bool TryRepositionPortals(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            Stopwatch budget)
        {
            if (ctx?.Fighter?.Fight?.Map == null
                || target?.Cell == null
                || portals == null
                || portals.Count < 2
                || ctx.Fighter.AP < 1)
                return false;

            if (CountPortalSetupDecisionsThisTurn(ctx) >= GetPortalSetupCastLimit(ctx))
                return false;

            if (!CanPlaceWithoutBreakingAllyPortal(ctx, portals))
                return false;

            var portalCells = portals
                .Where(p => p?.CenterCell != null)
                .Select(p => p.CenterCell)
                .ToList();

            if (portalCells.Count < 2)
                return false;

            // Compute current network score as baseline
            var currentTopology = PortalNetworkTopology.Build(portalCells);
            double currentScore = 0d;
            if (currentTopology != null && currentTopology.CanProject)
            {
                var currentCoverage = PortalCoverage.Compute(currentTopology, ctx.Fighter.Cell, ctx.Fighter.Fight.Map);
                if (currentCoverage != null)
                {
                    currentScore = ScoreCoverageCloseness(currentCoverage, currentTopology, target);
                }
            }

            var currentDamage = FindProjectedDamageChoice(
                ctx,
                actions,
                target,
                portalCells,
                Math.Max(0, ctx.Fighter.AP - 1),
                ctx.Fighter.Cell,
                allowMovement: false,
                budget: budget);
            var networkNeedsRebuild = currentDamage == null;

            // The server always removes its first portal when the team is full.
            // Simulate that exact portal only; testing another removal produces
            // a network that differs from the one used by the real fight.
            var portalToReplace = GetServerRemovedPortal(ctx);
            PortalPlacementChoice bestReplacement = null;
            var bestScore = networkNeedsRebuild ? double.MinValue : currentScore;

            if (portalToReplace != null)
            {
                var remaining = portalCells
                    .Where(c => portalToReplace.CenterCell == null || c.Id != portalToReplace.CenterCell.Id)
                    .ToList();

                // Directly enumerate and score replacement options
                var repositionOptions = EnumerateRepositionOptions(ctx, actions, target, remaining, portals, budget).ToList();
                foreach (var replacement in repositionOptions)
                {
                    var isTargetDirected = replacement.ImmediateDamage != null
                        || replacement.ProjectedLineHitsTarget
                        || replacement.ProjectionGain > 0
                        || replacement.TargetDistanceGain > 0;
                    if ((isTargetDirected || networkNeedsRebuild)
                        && replacement.Score > bestScore)
                    {
                        bestScore = replacement.Score;
                        bestReplacement = replacement;
                    }
                }
            }

            if (portalToReplace == null || bestReplacement == null)
            {
                ctx.Trace.Info("Eliotrope",
                    string.Format("portal reposition no_better_option currentScore={0:0}", currentScore));
                return false;
            }

            // Execute the replacement
            var candidate = new AdventurerCandidate
            {
                SpellId = bestReplacement.SpellId,
                CastCell = bestReplacement.CastCell,
                MoveCell = bestReplacement.MoveCell,
                MovementCost = bestReplacement.MovementCost,
                IsSetup = true,
                AllowLowPayoffMove = true,
                ApCost = 1,
                FollowUpScore = 30d,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 30d,
                MechanicPayoffReason = "replacement restores target coverage in the portal network",
                AbandonCondition = "target is covered again or replacement no longer improves the route",
                Reason = "advisor: reposition portal (target uncovered)"
            };

            if (!actions.Execute(candidate))
                return false;

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "portal reposition replaced={0} spell#{1} spawnCell={2} score={3:0} prevScore={4:0}",
                    portalToReplace.CenterCell.Id,
                    bestReplacement.SpellId,
                    bestReplacement.SpawnCell.Id,
                    bestReplacement.Score,
                    currentScore));

            if (bestReplacement.ImmediateDamage != null && ctx.Fighter.AP > 0)
            {
                var updatedPortals = GetTeamActivePortals(ctx).ToList();
                var updatedCells = updatedPortals.Select(portal => portal.CenterCell).ToList();
                var damage = FindProjectedDamageChoice(
                    ctx, actions, target, updatedCells, ctx.Fighter.AP, ctx.Fighter.Cell,
                    allowMovement: false, budget: budget);
                if (damage != null && TryCastDamageThroughPortal(ctx, actions, target, damage))
                    return true;
            }

            return true;
        }

        /// <summary>
        /// Deadlock breaker: when the current network is useless (score 0) and
        /// no better replacement was found, replace the oldest portal with a
        /// fresh placement near the target to jolt the network out of stasis.
        /// </summary>
        private static bool TryDeadlockReposition(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Portal> portals,
            IReadOnlyList<Cell> portalCells,
            Stopwatch budget)
        {
            // Remove the oldest portal (lowest Id ≈ earliest placed)
            var oldest = GetServerRemovedPortal(ctx);
            if (oldest == null || oldest.CenterCell == null)
                return false;

            // Preview the replacement against the topology that remains after
            // the server evicts the oldest team portal. Treating that cell as
            // occupied here rejects every valid deadlock escape before the
            // cast reaches the runtime.
            var replacementBase = (portalCells ?? Array.Empty<Cell>())
                .Where(cell => cell != null && cell.Id != oldest.CenterCell.Id)
                .ToList();

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                foreach (var entry in portalCells)
                {
                    if (BudgetExceeded(budget))
                        return false;

                    var plan = actions.FindCastPlanOnCell(spellId, entry);
                    if (plan == null || !IsSafePortalNetworkMove(ctx, portalCells, plan.MoveCell))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter, plan.MoveCell ?? ctx.Fighter.Cell, entry, entry, portalCells);
                    var spawn = projection.TargetedCell;
                    if (!projection.IsCastedInPortal
                        || spawn == null
                        || !IsFreeFuturePortalSpawnCell(ctx, replacementBase, spawn))
                        continue;

                    if (actions.Execute(new AdventurerCandidate
                    {
                        SpellId = spellId,
                        CastCell = entry,
                        MoveCell = plan.MoveCell,
                        MovementCost = plan.MovementCost,
                        IsSetup = true,
                        FollowUpScore = 24d,
                        MechanicPayoffEvaluated = true,
                        MechanicPayoffScore = 24d,
                        MechanicPayoffReason = "deadlock replacement frees a verified network rebuild path",
                        AbandonCondition = "network is no longer deadlocked or replacement path becomes invalid",
                        ApCost = 1,
                        Reason = "advisor: deadlock reposition through portal"
                    }))
                    {
                        ctx.Trace.Info("Eliotrope",
                            string.Format("portal deadlock_reposition replaced={0} spawnCell={1}",
                                oldest.CenterCell.Id, spawn.Id));
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Score how close a coverage gets to the priority target.
        /// Returns a gradient: exact hit = high, close miss = medium, far = low.
        /// </summary>
        private static double ScoreCoverageCloseness(
            PortalCoverage coverage,
            PortalNetworkTopology topology,
            FightActor target)
        {
            if (coverage == null || target?.Cell == null)
                return 0d;

            var targetPoint = target.Position.Point;
            var bestDist = int.MaxValue;
            var exactHits = 0;

            foreach (var eid in topology.PortalCellIds)
            {
                var projected = coverage.GetProjectedCell(eid);
                if (projected == null) continue;

                var dist = (int)new MapPoint(projected).ManhattanDistanceTo(targetPoint);
                if (dist < bestDist) bestDist = dist;
                if (dist == 0) exactHits++;
            }

            if (bestDist == 0)
                return 2000d + (exactHits > 1 ? (exactHits - 1) * 120d : 0d);

            if (bestDist < int.MaxValue)
                return Math.Max(0d, 600d - bestDist * 60d);

            return 0d;
        }

        /// <summary>
        /// Enumerate and score replacement options directly, without
        /// going through AcceptsPortalPlacement thresholds.
        /// </summary>
        private static IEnumerable<PortalPlacementChoice> EnumerateRepositionOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> remainingPortalCells,
            IReadOnlyList<Portal> originalPortals,
            Stopwatch budget)
        {
            var activePortalCells = originalPortals
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => portal.CenterCell)
                .ToList();

            foreach (var spellId in PortalSpellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                // Rebuild through the active network from the current cell.
                foreach (var entry in activePortalCells)
                {
                    if (BudgetExceeded(budget))
                        yield break;

                    foreach (var plan in actions.FindCastPlansOnCell(spellId, entry))
                    {
                        if (plan?.MoveCell != null
                            && ctx.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) == true)
                            continue;

                        if (!IsSafePortalNetworkMove(ctx, activePortalCells, plan.MoveCell))
                            continue;

                        var simulatedCasterCell = plan.MoveCell ?? ctx.Fighter.Cell;
                        var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                            ctx.Fighter, simulatedCasterCell, entry, entry, activePortalCells);
                        var spawn = projection.TargetedCell;

                        if (!projection.IsCastedInPortal || spawn == null
                            || !IsFreeFuturePortalSpawnCell(ctx, remainingPortalCells, spawn))
                            continue;

                        var simulated = BuildSimulatedPortalCells(remainingPortalCells, spawn);
                        var choice = ScoreRepositionOption(ctx, actions, target, activePortalCells, remainingPortalCells,
                            spellId, entry, spawn, true, plan.MoveCell, plan.MovementCost, simulated, budget);
                        if (choice != null) yield return choice;
                    }
                }
            }
        }

        /// <summary>
        /// Score a single repositioning option using the distance-based
        /// coverage gradient. No acceptance threshold — any improvement
        /// over the current network is valid.
        /// </summary>
        private static PortalPlacementChoice ScoreRepositionOption(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            IReadOnlyList<Cell> currentPortalCells,
            IReadOnlyList<Cell> existingPortalCells,
            int spellId,
            Cell castCell,
            Cell spawnCell,
            bool castThroughPortal,
            Cell moveCell,
            int movementCost,
            IReadOnlyList<Cell> simulatedPortalCells,
            Stopwatch budget)
        {
            var map = ctx.Fighter.Fight.Map;
            var casterCell = moveCell ?? ctx.Fighter.Cell;
            double score = 0d;

            var topology = PortalNetworkTopology.Build(simulatedPortalCells);
            if (topology != null && topology.CanProject)
            {
                var coverage = PortalCoverage.Compute(topology, casterCell, map);
                if (coverage != null)
                {
                    score = ScoreCoverageCloseness(coverage, topology, target);
                }
            }

            var currentServerDistance = BestProjectedTargetDistance(
                ctx,
                target,
                currentPortalCells,
                ctx.Fighter.Cell);
            var replacementServerDistance = BestProjectedTargetDistance(
                ctx,
                target,
                simulatedPortalCells,
                casterCell);
            if (replacementServerDistance < int.MaxValue)
                score += 4000d - replacementServerDistance * 250d;
            else
                score -= 3000d;

            if (currentServerDistance < int.MaxValue
                && replacementServerDistance < int.MaxValue)
            {
                score += (currentServerDistance - replacementServerDistance) * 600d;
            }

            var immediateDamage = FindProjectedDamageChoice(
                ctx,
                actions,
                target,
                simulatedPortalCells,
                Math.Max(0, ctx.Fighter.AP - 1),
                casterCell,
                allowMovement: false,
                budget: budget);
            if (immediateDamage != null)
                score += 2500d + immediateDamage.Score;

            // Positional adjustments
            var targetDistance = new MapPoint(spawnCell).ManhattanDistanceTo(target.Position.Point);
            score -= targetDistance * 6d;

            if (castThroughPortal)
                score += 100d;

            if (spellId == FlexiblePortal)
                score += 15d;

            score -= movementCost * 35d;

            var currentProjectedDistance = BestProjectedTargetDistance(
                ctx,
                target,
                currentPortalCells,
                ctx.Fighter.Cell);
            var replacementProjectedDistance = BestProjectedTargetDistance(
                ctx,
                target,
                simulatedPortalCells,
                casterCell);
            var projectionGain = currentProjectedDistance < int.MaxValue
                && replacementProjectedDistance < int.MaxValue
                ? currentProjectedDistance - replacementProjectedDistance
                : 0;
            var currentNearestPortalDistance = (currentPortalCells ?? Array.Empty<Cell>())
                .Where(cell => cell != null)
                .Select(cell => (int)new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            var targetDistanceGain = currentNearestPortalDistance < int.MaxValue
                ? currentNearestPortalDistance
                    - (int)new MapPoint(spawnCell).ManhattanDistanceTo(target.Position.Point)
                : 0;
            var projectedLineHitsTarget = ProjectedPortalLineHitsTarget(
                ctx,
                actions,
                target,
                simulatedPortalCells);

            if (projectionGain > 0)
                score += 500d + projectionGain * 100d;
            if (targetDistanceGain > 0)
                score += targetDistanceGain * 80d;

            if (score <= 0d
                && !projectedLineHitsTarget
                && immediateDamage == null
                && projectionGain <= 0
                && targetDistanceGain <= 0)
                return null;

            var result = new PortalPlacementChoice(spellId, castCell, spawnCell, castThroughPortal, moveCell, movementCost);
            result.ImmediateDamage = immediateDamage;
            result.ProjectedLineHitsTarget = projectedLineHitsTarget;
            result.ProjectionGain = projectionGain;
            result.TargetDistanceGain = targetDistanceGain;
            result.Score = score;
            return result;
        }

        // --- Emergency Escape (ticket #4) ---

        /// <summary>
        /// Threat assessment: is the Eliotrope surrounded or threatened by a boss?
        /// Returns (isSurrounded, isBossThreat).
        /// </summary>
        private static (bool isSurrounded, bool isBossThreat) IsSurrounded(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null || ctx.Enemies == null)
                return (false, false);

            var selfPoint = new MapPoint(ctx.Fighter.Cell);
            var adjacentEnemies = 0;
            var bossAdjacent = false;

            foreach (var enemy in ctx.Enemies)
            {
                if (enemy?.Cell == null || !enemy.IsAlive())
                    continue;

                if (selfPoint.ManhattanDistanceTo(enemy.Position.Point) != 1)
                    continue;

                adjacentEnemies++;

                // Boss detection: significantly higher level than the adventurer
                if (enemy.Level >= ctx.Fighter.Level + 30)
                    bossAdjacent = true;
            }

            var isSurrounded = adjacentEnemies >= 2;
            var isBossThreat = bossAdjacent && adjacentEnemies >= 1;

            return (isSurrounded, isBossThreat);
        }

        internal static bool IsMeleeDangerDistance(int distance)
        {
            return distance >= 0 && distance <= 2;
        }

        internal static bool IsImprovingEmergencyPortalExit(
            int currentEnemyDistance,
            int exitEnemyDistance)
        {
            return exitEnemyDistance > currentEnemyDistance;
        }

        internal static bool ShouldCloseOwnedPortalAtEnd(
            int remainingAp,
            int ownedActivePortals)
        {
            // Never spend Neutral when it would drop the network below the
            // two-portal minimum required for routed casts.
            return remainingAp >= 1 && ownedActivePortals >= 3;
        }

        internal bool TryFinalizeTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            var portals = GetTeamActivePortals(ctx).ToList();
            var ownedActivePortals = portals.Count(portal => portal?.Caster == ctx.Fighter);
            return ShouldCloseOwnedPortalAtEnd(ctx.Fighter.AP, ownedActivePortals)
                && TryCloseNearestPortal(ctx, actions, portals);
        }

        private static EliotropeEmergencyTraversalStatus ObserveEmergencyTraversal(
            AdventurerContext ctx,
            EliotropePortalNetworkState network,
            IReadOnlyList<Portal> activePortals,
            EliotropeCombatMemory memory)
        {
            var intent = memory?.EmergencyTraversal;
            if (intent == null || ctx?.Fighter?.Fight?.Map == null)
                return EliotropeEmergencyTraversalStatus.None;

            var exitCell = ctx.Fighter.Fight.Map.GetCell(intent.ExitCellId);
            var threat = GetNearestEnemy(ctx, ctx.Fighter.Cell);
            return memory.ObserveEmergencyTraversal(
                ctx.Fighter.Cell.Id,
                network?.Signature,
                threat?.Id ?? 0d,
                (activePortals ?? Array.Empty<Portal>())
                    .Where(portal => portal?.CenterCell != null)
                    .Select(portal => portal.CenterCell.Id),
                DistanceToNearestEnemy(ctx, ctx.Fighter.Cell),
                DistanceToNearestEnemy(ctx, exitCell));
        }

        private static bool TryContinueEmergencyTraversal(
            AdventurerContext ctx,
            AdventurerActions actions,
            EliotropeCombatMemory memory)
        {
            var intent = memory?.EmergencyTraversal;
            if (intent == null
                || ctx?.Fighter?.Fight?.Map == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || !ctx.Fighter.CanMove()
                || actions == null)
            {
                return false;
            }

            var entryCell = ctx.Fighter.Fight.Map.GetCell(intent.EntryCellId);
            if (entryCell == null)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(
                ctx.Fighter.Fight,
                ctx.Fighter,
                allowTeamPortalTraversal: true));
            var path = pathfinder.FindPath(
                ctx.Fighter.Cell.Id,
                entryCell.Id,
                false,
                ctx.Fighter.MP);
            var moveCell = path == null || path.IsEmpty()
                ? null
                : path.EndCell;
            if (moveCell == null || moveCell.Id == ctx.Fighter.Cell.Id)
                return false;

            var reachesEntry = moveCell.Id == entryCell.Id;
            if (!actions.TryMoveToCell(
                    moveCell,
                    reachesEntry ? "escape through portal" : "escape toward portal",
                    allowTackleRiskWithRemainingAp: true,
                    allowTeamPortalTraversal: true))
            {
                return false;
            }

            ctx.Trace.Info(
                "Eliotrope",
                string.Format(
                    "emergency portal escape planned entry={0} exit={1} move={2}",
                    intent.EntryCellId,
                    intent.ExitCellId,
                    moveCell.Id));
            return true;
        }

        private static FightActor GetNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return null;

            var point = new MapPoint(cell);
            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => point.ManhattanDistanceTo(enemy.Position.Point))
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();
        }

         /// <summary>
         /// Emergency portal escape: walk onto a friendly portal to teleport away.
         /// Priority: existing portal in range → place portal + walk → defensive move.
         /// </summary>
        // Short-kit approach: walk into dominant-kit range when the foe stands
        // beyond it and no routed shot exists. Uses TryMoveNear so the band
        // keeps clear of contact tackle.
        private static bool TryApproachDominantKitRange(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target?.Cell == null)
                return false;
            if (ctx.Fighter.Cell == null || !ctx.Fighter.CanMove() || ctx.Fighter.MP <= 0)
                return false;
            var foeDist = (int)new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(target.Position.Point);
            var kitRange = DominantKitMaxRange(ctx, actions);
            if (!ShouldApproachShortKit(foeDist, kitRange))
                return false;
            if (!actions.TryMoveNear(target, Math.Max(2, kitRange - 2), kitRange))
                return false;
            ctx.Trace.Info("Eliotrope", $"short kit approach foeDist={foeDist} kitRange={kitRange}");
            return true;
        }

        internal static bool ShouldApproachShortKit(int foeDist, int kitRange)
        {
            return kitRange > 0 && foeDist > kitRange;
        }

        private static int DominantKitMaxRange(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx == null || actions == null)
                return 0;
            var dominant = new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(ctx) ?? Enumerable.Empty<int>());
            var max = 0;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null || !dominant.Contains(facts.SpellId))
                    continue;
                if (!AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                    continue;
                max = Math.Max(max, facts.Semantic.Range);
            }
            return max;
        }

        private static bool TryEmergencyEscape(
            AdventurerContext ctx,
            AdventurerActions actions,
            IReadOnlyList<Portal> portals,
            EliotropePortalNetworkState network)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            ctx.Trace.Info("Eliotrope", "emergency_escape triggered");

            // Gravity/lock states make every movement candidate fail at the
            // runtime even when the map path is otherwise legal. Skip the
            // movement proposals in that state and let the controller try a
            // cast (Neutral or a legal hit) from the current cell instead.
            var canMove = ctx.Fighter.CanMove();

            var activePortals = (portals ?? Array.Empty<Portal>())
                .Where(p => p?.CenterCell != null && p.IsActive)
                .ToList();

            // Priority 1: walk onto an existing portal only when the real
            // linked exit is safer than the current cell.
            var currentEnemyDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var threat = GetNearestEnemy(ctx, ctx.Fighter.Cell);
            var safeEscapes = activePortals
                .Select(portal => new
                {
                    Portal = portal,
                    Exit = GetPortalExitCell(ctx, portal, activePortals),
                    ExitEnemyDistance = DistanceToNearestEnemy(
                        ctx,
                        GetPortalExitCell(ctx, portal, activePortals))
                })
                .Where(escape => canMove
                    && escape.Exit != null
                    && escape.Exit.Id != escape.Portal.CenterCell.Id
                    && IsImprovingEmergencyPortalExit(
                        currentEnemyDistance,
                        escape.ExitEnemyDistance))
                .OrderByDescending(escape => escape.ExitEnemyDistance)
                .ThenBy(escape => escape.Portal.Id)
                .ToList();
            var escapeOption = safeEscapes.FirstOrDefault();
            if (escapeOption != null && threat != null && network != null)
            {
                var decision = s_decisionModule.Plan(new EliotropeTurnSnapshot
                {
                    EmergencyPortalEntryCellId = escapeOption.Portal.CenterCell.Id
                });
                if (decision.Kind == EliotropeTurnDecisionKind.TraversePortalEscape
                    && decision.DestinationCellId == escapeOption.Portal.CenterCell.Id)
                {
                    var memory = ctx.Brain?.GetOrCreateFightState(
                        "eliotrope.combat-memory",
                        () => new EliotropeCombatMemory());
                    if (memory != null)
                    {
                        memory.PlanEmergencyTraversal(
                            escapeOption.Portal.CenterCell.Id,
                            escapeOption.Exit.Id,
                            network.Signature,
                            threat.Id,
                            escapeOption.ExitEnemyDistance);
                        // Planning is not completion. A later controller call
                        // confirms success only after the fighter is really on
                        // the linked exit cell.
                        return TryContinueEmergencyTraversal(ctx, actions, memory);
                    }
                }
            }

            // Priority 2: place first. The next controller call re-reads the
            // network and performs the movement only if the new exit is safe.
            if (ctx.Fighter.AP >= 1
                && activePortals.Count >= 1
                && network != null
                && !network.IsAtServerLimit
                && CountPortalSetupDecisionsThisTurn(ctx) < GetPortalSetupCastLimit(ctx))
            {
                foreach (var spellId in PortalSpellIds)
                {
                    if (!actions.IsSpellKnown(spellId))
                        continue;

                    foreach (var cell in ctx.Fighter.Fight.Map.Cells
                        .Where(c => c != null
                            && c.Walkable
                            && !c.NonWalkableDuringFight
                            && ctx.Fighter.Fight.IsCellFree(c)
                            && new MapPoint(c).ManhattanDistanceTo(ctx.Fighter.Position.Point) == 1))
                    {
                        if (!actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, cell))
                            continue;

                        if (actions.Execute(new AdventurerCandidate
                        {
                            SpellId = spellId,
                            CastCell = cell,
                            IsSetup = true,
                            AllowLowPayoffMove = true,
                            ApCost = 1,
                            FollowUpScore = 36d,
                            MechanicPayoffEvaluated = true,
                            MechanicPayoffScore = 36d,
                            MechanicPayoffReason = "emergency portal creates a concrete escape route from melee danger",
                            AbandonCondition = "escape is no longer needed or the placed portal cannot provide a safe exit",
                            Reason = "advisor: emergency portal placement for escape"
                        }))
                        {
                            ctx.Trace.Info("Eliotrope",
                                string.Format("portal opening_fast emergency_escape cell={0} pending_safe_exit", cell.Id));
                            return true;
                        }
                    }
                }
            }

            // Priority 3: defensive movement — move away from threats
            if (canMove)
            {
                var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
                var safeCell = pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP)
                    .Where(point => point != null && point.CellId != ctx.Fighter.Cell.Id)
                    .Select(point => ctx.Fighter.Fight.Map.Cells[point.CellId])
                    .Where(cell => cell != null
                        && DistanceToNearestEnemy(ctx, cell) > currentEnemyDistance
                        && AdventurerMovementPolicy.IsCellSafeFromEnemyAttackNextTurn(ctx, cell))
                    .OrderByDescending(cell => DistanceToNearestEnemy(ctx, cell))
                    .ThenBy(cell => cell.Id)
                    .FirstOrDefault();

                if (safeCell != null && actions.TryMoveToCell(safeCell, "eliotrope_emergency_move", allowTackleRiskWithRemainingAp: true))
                {
                    ctx.Trace.Info("Eliotrope", string.Format("emergency defensive move cell={0}", safeCell.Id));
                    return true;
                }
            }

            ctx.Trace.Info("Eliotrope", "emergency_escape unavailable reason=no_viable_option");
            return false;
        }

        private static Cell GetPortalExitCell(
            AdventurerContext ctx,
            Portal entry,
            IReadOnlyList<Portal> activePortals)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || entry?.CenterCell == null
                || activePortals == null
                || activePortals.Count < 2)
                return null;

            var points = activePortals
                .Where(portal => portal?.CenterCell != null)
                .Select(portal => new MapPoint(portal.CenterCell))
                .ToList();
            var links = ctx.Fighter.Fight.PortalsManager.GetLinks(new MapPoint(entry.CenterCell), points);
            if (links == null || links.Count < 2)
                return null;

            return ctx.Fighter.Fight.Map.Cells[links[links.Count - 1]];
        }

        // --- Helpers for portal-only enforcement ---

        /// <summary>
        /// Whitelist of spell IDs that are exempt from portal routing.
        /// These are never offensive and don't need to go through portals.
        /// </summary>
        private static readonly HashSet<int> s_portalRoutingExemptSpells = new HashSet<int>
        {
            14574, // Portail (placement)
            14604, // Portail Flexible (placement)
            14591, // Focus (buff personnel)
            14596, // Entraide (buff + soin)
            14587, // Cicatrisation (soin pur)
            14615, // Paume Curative (soin)
            14629, // Parasite child spell, inherits the parent's portal route
            14598, // Entraide child spell, inherits the support parent's route
            29098, // Affliction child spell, inherits the parent's portal route
            26193, // Affliction triggered child, inherits the routed parent chain
            // DenyAlways spells (never cast by AI)
            14577, 14580, 14585, 14616, 14617, 14621, 14614,
        };

        /// <summary>
        /// Returns true if a spell is exempt from portal routing.
        /// </summary>
        internal static bool IsPortalRoutingExempt(int spellId)
        {
            return s_portalRoutingExemptSpells.Contains(spellId);
        }

        private sealed class PortalDamageSpell
        {
            public PortalDamageSpell(int spellId, int apCost, int estimatedDamage)
            {
                SpellId = spellId;
                ApCost = apCost;
                EstimatedDamage = estimatedDamage;
            }

            public int SpellId { get; private set; }
            public int ApCost { get; private set; }
            public int EstimatedDamage { get; private set; }
        }

        private sealed class FuturePortalProgress
        {
            public FuturePortalProgress(bool hasShot, bool improvesNetwork, double score)
            {
                HasShot = hasShot;
                ImprovesNetwork = improvesNetwork;
                Score = score;
            }

            public bool HasShot { get; private set; }
            public bool ImprovesNetwork { get; private set; }
            public double Score { get; private set; }
        }

        private sealed class PortalRouteNode
        {
            public PortalRouteNode(
                IReadOnlyList<Cell> portalCells,
                PortalPlacementChoice firstPlacement,
                int heuristic)
            {
                PortalCells = portalCells;
                FirstPlacement = firstPlacement;
                Heuristic = heuristic;
            }

            public IReadOnlyList<Cell> PortalCells { get; private set; }
            public PortalPlacementChoice FirstPlacement { get; private set; }
            public int Heuristic { get; private set; }
        }

        private sealed class PortalRouteChoice
        {
            public PortalRouteChoice(
                PortalPlacementChoice firstPlacement,
                int castsToShot,
                double damageScore,
                int heuristic)
            {
                FirstPlacement = firstPlacement;
                CastsToShot = castsToShot;
                DamageScore = damageScore;
                Heuristic = heuristic;
            }

            public PortalPlacementChoice FirstPlacement { get; private set; }
            public int CastsToShot { get; private set; }
            public double DamageScore { get; private set; }
            public int Heuristic { get; private set; }
        }

        private sealed class DamageChoice
        {
            public DamageChoice(
                int spellId,
                Cell entryCell,
                Cell moveCell,
                int movementCost,
                int apCost,
                int estimatedDamage,
                double score,
                int castDistance,
                double portalMultiplier)
            {
                SpellId = spellId;
                EntryCell = entryCell;
                MoveCell = moveCell;
                MovementCost = movementCost;
                ApCost = apCost;
                EstimatedDamage = estimatedDamage;
                Score = score;
                CastDistance = castDistance;
                PortalMultiplier = portalMultiplier;
            }

            public int SpellId { get; private set; }
            public Cell EntryCell { get; private set; }
            public Cell MoveCell { get; private set; }
            public int MovementCost { get; private set; }
            public int ApCost { get; private set; }
            public int EstimatedDamage { get; private set; }
            public double Score { get; private set; }
            public int CastDistance { get; private set; }
            public double PortalMultiplier { get; private set; }
        }

        private sealed class PortalPlacementChoice
        {
            public PortalPlacementChoice(int spellId, Cell castCell, Cell spawnCell, bool castThroughPortal, Cell moveCell, int movementCost)
            {
                SpellId = spellId;
                CastCell = castCell;
                SpawnCell = spawnCell;
                CastThroughPortal = castThroughPortal;
                MoveCell = moveCell;
                MovementCost = movementCost;
            }

            public int SpellId { get; private set; }
            public Cell CastCell { get; private set; }
            public Cell SpawnCell { get; private set; }
            public bool CastThroughPortal { get; private set; }
            public Cell MoveCell { get; private set; }
            public int MovementCost { get; private set; }
            public DamageChoice ImmediateDamage { get; set; }
            public DamageChoice NextTurnDamage { get; set; }
            public DamageChoice FutureDamage { get; set; }
            public bool ProjectedLineHitsTarget { get; set; }
            public bool ImprovesProjection { get; set; }
            public int ProjectionGain { get; set; }
            public int TargetDistanceGain { get; set; }
            public double Score { get; set; }
        }
    }
}
