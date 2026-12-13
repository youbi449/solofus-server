using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public abstract class BreedRotationBook
    {
        private const int MinimumReplanAttempts = 3;
        private const int MaximumReplanAttempts = 8;

        public abstract string Name { get; }

        internal static int CalculateReplanBudget(int startAp, int startMp)
        {
            // Cap the churn: past ~8 rebuilds per turn the planner is
            // thrashing, and every extra rebuild costs fight latency for no
            // decision quality.
            return Math.Min(
                MaximumReplanAttempts,
                Math.Max(
                    MinimumReplanAttempts,
                    Math.Max(0, startAp) + Math.Max(0, startMp) + 1));
        }

        internal static bool ShouldUsePlannerDeadlineFallback(
            bool forceFallback,
            bool hasPlannerDeadline,
            bool plannerBudgetExpired,
            bool fallbackAlreadyUsed)
        {
            return !fallbackAlreadyUsed
                && (forceFallback || (hasPlannerDeadline && plannerBudgetExpired));
        }

        internal static bool ShouldStopAfterPositionOnlyMove(
            bool planHasActions,
            bool positioned,
            bool hasCurrentCellDirectDamage = false)
        {
            return !planHasActions && positioned && !hasCurrentCellDirectDamage;
        }

        internal static bool ShouldStopAfterEliotropePortalMove(
            bool planHasActions,
            bool moved,
            bool hasCurrentCellDirectDamage,
            int remainingAp)
        {
            return !planHasActions
                && moved
                && !hasCurrentCellDirectDamage
                && remainingAp <= 0;
        }

        internal static bool ShouldProtectDirectDamageBeforeEliotropeMovement(
            bool isEliotrope,
            bool planHasExecutableActions,
            bool hasMovement,
            bool hasCurrentCellDirectDamage,
            int usablePortalCount,
            int remainingAp)
        {
            // Portal-only: never spend remaining AP on a direct hit before a
            // portal movement or setup plan.
            return false;
        }

        internal static bool ShouldSpendDirectDamageAfterEliotropeMovement(
            bool movementOnly,
            bool hasCurrentCellDirectDamage,
            int remainingAp)
        {
            // Portal-only: movement may open a portal angle, but damage still
            // has to come from a routed cast on the next controller pass.
            return false;
        }

        internal static bool ShouldSkipRepeatedEndTurnPositioning(
            int attempts,
            bool requiredContactEscape = false)
        {
            return attempts > 0 && !requiredContactEscape;
        }

        internal static bool ShouldApplyRequiredFinalPositioning(
            bool requiredContactEscape,
            int remainingAp,
            int remainingMp)
        {
            // AP are intentionally not a gate: a Cra that spent its last AP
            // can still use the remaining MP to leave close contact.
            return requiredContactEscape && remainingMp > 0;
        }

        internal static bool ShouldCollectMechanicIntent(
            int replans,
            bool isEliotrope,
            bool neutralAlreadyCast,
            bool isReplanSafeMechanicAdvisor = false)
        {
            return replans == 0
                || isReplanSafeMechanicAdvisor
                || isEliotrope && !neutralAlreadyCast;
        }

        internal static int GetBreedReplanBudget(bool isEliotrope, int configuredBudget)
        {
            return isEliotrope
                ? Math.Max(5, configuredBudget)
                : configuredBudget;
        }

        internal static int GetPlannerBudgetMilliseconds(
            bool isEliotrope,
            int configuredBudget)
        {
            // Prod keeps a durable world_config.xml outside the release package.
            // A stale 150 ms value there used to discard smart plans; never allow
            // a configured budget below the intentional 5s floor.
            var budget = configuredBudget < 5000 ? 5000 : configuredBudget;
            return isEliotrope
                ? Math.Min(budget, 1200)
                : budget;
        }

        internal static bool ShouldStopAfterBoundedEliotropeSetup(
            bool isEliotrope,
            bool proposalsOnly,
            bool plannerBudgetExpired,
            int executedActionCount,
            bool planContainsDamage,
            int portalSetupCount)
        {
            return isEliotrope
                && proposalsOnly
                && plannerBudgetExpired
                && executedActionCount > 0
                && !planContainsDamage
                && portalSetupCount >= 2;
        }

        internal static bool CanProtectDirectOpportunityBeforeSetup(
            PlayableBreedEnum breed,
            SramCombatPhase sramPhase)
        {
            // Eniripsa Lapino / Mot Stimulant must not be cancelled by a
            // non-setup Mot Blessant. Sram keeps its preparation lock.
            return breed != PlayableBreedEnum.Eniripsa
                && (breed != PlayableBreedEnum.Sram
                    || sramPhase != SramCombatPhase.Preparation);
        }

        internal static bool ShouldProtectDirectOpportunityBeforeSummon(
            PlayableBreedEnum breed,
            bool planContainsSummon,
            bool directDamageIsLethal)
        {
            // Osamodas and Eniripsa own summon-first setups. A non-lethal
            // Mot Blessant must not cancel Lapino the same way a non-lethal
            // hit must not cancel a Tofu.
            return (breed != PlayableBreedEnum.Osamodas
                    && breed != PlayableBreedEnum.Eniripsa)
                || !planContainsSummon
                || directDamageIsLethal;
        }

        internal static bool ShouldExecuteBuiltPlanDespiteExpiredBudget(
            bool plannerBudgetExpired,
            bool planHasActions,
            bool planHasMovement)
        {
            // The plan already finished building. Discarding it turns a ready
            // invisibility/setup cast into an empty turn under tackle.
            return plannerBudgetExpired && (planHasActions || planHasMovement);
        }

        internal static bool ShouldProtectDirectOpportunityBeforeVerifiedSetup(
            bool planContainsVerifiedStrategicSetup,
            bool directDamageIsLethal)
        {
            return !planContainsVerifiedStrategicSetup || directDamageIsLethal;
        }

        public abstract void PlayTurn(AdventurerContext ctx, AdventurerActions actions);

        protected void PlayStandardTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            int endMinDistance,
            int endMaxDistance)
        {
            PlayPlannerTurn(ctx, actions, role, endMinDistance, endMaxDistance);
        }

        protected void PlayPlannerTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            int endMinDistance,
            int endMaxDistance,
            Action<AdventurerContext, AdventurerActions> mechanicCollector = null)
        {
            if (ctx?.Fighter == null || actions == null)
                return;

            var mechanicAdvisor = AdventurerMechanicRegistry.Instance.Resolve(ctx.Breed);

            var planner = new AdventurerPlanner();
            var executor = new AdventurerTurnPlanExecutor();
            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var movementPolicy = breedPolicy.MovementPolicy;
            var replans = 0;
            var configuredReplanBudget = CalculateReplanBudget(ctx.Fighter.AP, ctx.Fighter.MP);
            // Eliotrope already has a bounded portal search and must rebuild at
            // most a few times (setup -> attack -> safe end position). More
            // passes only repeat flood fills and can make one visible turn
            // slower without improving the chosen action.
            var replanBudget = GetBreedReplanBudget(
                ctx.Breed == PlayableBreedEnum.Eliotrope,
                configuredReplanBudget);
            var refusedSpells = new HashSet<int>();
            var endTurnPositioningAttempts = 0;

            bool RequiresContactEscape()
            {
                var nearestEnemyDistance = ctx.Fighter?.Cell != null && ctx.Enemies != null
                    ? ctx.Enemies
                        .Where(enemy => enemy != null && enemy.IsAlive())
                        .Select(enemy => (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                        .DefaultIfEmpty(-1)
                        .Min()
                    : -1;
                return breedPolicy != null
                    && breedPolicy.ShouldForceLeaveEnemyContact(
                        ctx,
                        nearestEnemyDistance,
                        ctx.Fighter?.MP ?? 0);
            }

            bool TryPositionAtEnd(FightActor target, bool forceActionOpening)
            {
                if (target == null || ctx.Fighter == null || !ctx.Fighter.CanMove())
                    return false;

                if (forceActionOpening
                    && ctx.Breed == PlayableBreedEnum.Eliotrope
                    && EliotropePortalController.ShouldSkipRepeatedPositionOnlyMove(ctx, target))
                {
                    ctx.Trace.Info(
                        "Eliotrope",
                        "position-only fallback skipped after a previous setup move on the same network");
                    return false;
                }

                if (ShouldSkipRepeatedEndTurnPositioning(
                        endTurnPositioningAttempts,
                        RequiresContactEscape()))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "end-turn positioning skipped after a previous attempt");
                    return false;
                }

                endTurnPositioningAttempts++;
                var beforeCell = ctx.Fighter.Cell?.Id ?? (short)-1;
                movementPolicy.ApplyEndTurn(
                    ctx,
                    actions,
                    target,
                    forceActionOpening);
                ctx.Refresh();
                var afterCell = ctx.Fighter?.Cell?.Id ?? (short)-1;
                if (forceActionOpening
                    && ctx.Breed == PlayableBreedEnum.Eliotrope
                    && afterCell != beforeCell)
                {
                    EliotropePortalController.RecordPositionOnlyMove(
                        ctx,
                        target,
                        beforeCell,
                        afterCell);
                }

                return afterCell != beforeCell;
            }

            ctx.Trace.Info(
                Name,
                $"role={role} planner=whole-turn movement={movementPolicy.Name} replanBudget={replanBudget}");
            // Portal projection has its own search clock. Keep a smaller
            // whole-turn budget for Eliotrope so several bounded replans plus
            // message execution cannot push one visible turn past 300 ms.
            // Other breeds keep the shared configured budget unchanged.
            var plannerBudgetMilliseconds = GetPlannerBudgetMilliseconds(
                ctx.Breed == PlayableBreedEnum.Eliotrope,
                Settings.AdventurerPlannerBudgetMilliseconds);
            var plannerDeadline = plannerBudgetMilliseconds > 0
                ? System.Diagnostics.Stopwatch.StartNew()
                : null;
            var deadlineFallbackUsed = false;

            bool IsPlannerBudgetExpired()
            {
                return plannerDeadline != null
                    && plannerDeadline.ElapsedMilliseconds >= plannerBudgetMilliseconds;
            }

            bool TryUsePlannerDeadlineFallback(bool forceFallback = false)
            {
                if (!ShouldUsePlannerDeadlineFallback(
                    forceFallback,
                    plannerDeadline != null,
                    IsPlannerBudgetExpired(),
                    deadlineFallbackUsed))
                {
                    return false;
                }

                if (ctx.Breed == PlayableBreedEnum.Roublard
                    && RoublardAdventurerPolicy.ShouldReserveRoublabotSetup(ctx)
                    && RoublardAdventurerPolicy.IsRoublabotTemporarilyUnavailable(ctx))
                {
                    ctx.Trace.Info("TurnPlan", "Roublabot wall setup reserved during planner deadline");
                    return false;
                }

                deadlineFallbackUsed = true;
                var fallbackUsed = TrySpendRemainingApAfterDeadline(ctx, actions);
                var fallback = fallbackUsed ? "direct_damage" : "none";
                if (!fallbackUsed)
                {
                    var target = actions.SelectBestEnemy();
                    fallbackUsed = TryPositionAtEnd(target, forceActionOpening: true);
                    if (fallbackUsed)
                        fallback = "positioning";
                }

                ctx.Trace.Info(
                    "TurnPlan",
                    $"{(forceFallback ? "eliotrope_portal_timeout" : "planner_timeout")} "
                    + $"planner time budget exhausted={IsPlannerBudgetExpired().ToString().ToLowerInvariant()} "
                    + $"planner time budget={plannerBudgetMilliseconds}ms, "
                    + $"elapsed_ms={plannerDeadline?.ElapsedMilliseconds ?? 0} "
                    + $"fallback={fallback}");
                return fallbackUsed;
            }

            while (ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && replans < replanBudget)
            {
                if (IsPlannerBudgetExpired())
                {
                    TryUsePlannerDeadlineFallback();
                    break;
                }

                var startAp = ctx.Fighter.AP;
                var startMp = ctx.Fighter.MP;
                var startCell = ctx.Fighter.Cell?.Id ?? (short)-1;
                actions.ClearProposedCandidates();
                var advisorClock = System.Diagnostics.Stopwatch.StartNew();
                // A mechanic module owns one proposal pass at the start of the
                // turn. Replans must read the new fighter state through the
                // common planner, but must not invoke a stateful advisor again
                // and duplicate or conflict with its original intention.
                if (ShouldCollectMechanicIntent(
                        replans,
                        ctx.Breed == PlayableBreedEnum.Eliotrope,
                        ctx.Trace?.HasMarker(AdventurerDecisionMarker.EliotropePortalSafetyClosed) == true,
                        mechanicAdvisor is IReplanSafeMechanicAdvisor))
                {
                    using (actions.BeginIntentCollection())
                    {
                        if (mechanicCollector != null)
                        {
                            using (actions.BeginIntentSource(ctx.Breed + ":controller"))
                                mechanicCollector(ctx, actions);
                        }

                        // Advisors are intentionally queried in proposal mode. The
                        // result joins the normal spell candidates below; no class
                        // module may cast or move before the common ranking pass.
                        if (mechanicAdvisor != null
                            && !(mechanicAdvisor is IBreedMechanicCandidateAdvisor)
                            && ctx.Breed != Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope)
                        {
                            using (actions.BeginIntentSource(ctx.Breed + ":" + mechanicAdvisor.GetType().Name))
                                mechanicAdvisor.TryContribute(ctx, actions);
                        }

                        // A controller may intentionally choose movement and stop
                        // before it has a spell to bind to that move. Do not drop
                        // that decision when the proposal scope closes.
                        actions.FlushPendingIntentMovement();
                    }
                }
                advisorClock.Stop();

                // The Eliotrope advisor owns a separate 180 ms search clock.
                // A route search can cross that limit just before returning,
                // so checking only at the next controller entry is too late:
                // the generic planner would add another expensive flood fill
                // to the same turn.  Read the existing turn state without
                // creating a new one and close this replan immediately.
                if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope)
                {
                    var eliotropeTurnPlan = ctx.GetOrCreateTurnState(
                        "eliotrope.turn-plan",
                        () => (EliotropeTurnPlan)null);
                    if (eliotropeTurnPlan?.PlanningClock != null
                        && EliotropePortalController.IsPlanningBudgetExceeded(
                            eliotropeTurnPlan.PlanningClock.ElapsedMilliseconds))
                    {
                        ctx.Trace.Mark(AdventurerDecisionMarker.EliotropePlanningBudgetExhausted);
                        ctx.Trace.Info(
                            "Eliotrope",
                            "shared planning budget exhausted after controller pass");
                    }
                }

                // Eliotrope owns a separate portal-search clock.  Once that
                // clock is exhausted, rebuilding the generic planner only
                // adds another expensive scan on a state where the portal
                // advisor already proved that it has no safe action.  Stop
                // this replan immediately and keep the timeout visible in the
                // trace instead of turning a 180 ms search into a 300+ ms turn.
                var proposalsOnly = ctx.Trace?.HasMarker(
                    AdventurerDecisionMarker.EliotropePlanningBudgetExhausted) == true;
                if (!proposalsOnly
                    && ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && actions.ProposedCandidates.Count > 0
                    && actions.ProposedCandidates.All(candidate => candidate != null
                        && candidate.IntentSource != null
                        && candidate.IntentSource.IndexOf("Eliotrope", StringComparison.OrdinalIgnoreCase) >= 0)
                    // A setup proposal never outranks a legal direct hit. If
                    // one is available from the current cell, keep the full
                    // common candidate scan so the damage priority remains
                    // authoritative.
                    && !new AdventurerActions(ctx).HasCurrentCellDirectDamage()
                    // A portal cast can be projected successfully and still be
                    // refused by live legality after movement. Re-scan the
                    // common spellbook in that case so direct recovery is not
                    // hidden behind the stale portal proposal.
                    && ctx.Trace?.HasMarker(
                        AdventurerDecisionMarker.EliotropeRuntimePortalCastRefused) != true)
                {
                    proposalsOnly = true;
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope portal proposal-only ranking (no current-cell direct damage)");
                }
                if (proposalsOnly)
                {
                    if (actions.ProposedCandidates.Count == 0)
                    {
                        ctx.Trace.Info(
                            "TurnPlan",
                            "eliotrope controller budget exhausted; no proposal to execute");
                        // The portal search timed out without a proposal. Try
                        // the already bounded direct/positioning safety path
                        // so the turn cannot become an unexplained pass.
                        TryUsePlannerDeadlineFallback(forceFallback: true);
                        break;
                    }

                    // Keep the common owner in charge, but rank only the
                    // intentions already produced by the bounded portal
                    // search. This avoids a second full spell scan after a
                    // controller timeout.
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope controller budget exhausted; ranking proposals only");
                }

                var intentConflicts = AdventurerIntentConflictDetector.Find(actions.ProposedCandidates);
                if (intentConflicts.Count > 0)
                {
                    foreach (var conflict in intentConflicts)
                    {
                        ctx.Trace.Info(
                            "Mechanics",
                            $"module_conflict key={conflict.Key} "
                            + $"sources={string.Join(",", conflict.Candidates.Select(candidate => candidate.IntentSource).Distinct())}");
                    }

                    // A conflicting proposal is not allowed to fall through to
                    // an arbitrary order. The runtime verdict will fail this
                    // turn and the trace keeps the exact competing intentions.
                    return;
                }
                ctx.Trace.Info(
                    "RuntimePhase",
                    $"advisor_ms={advisorClock.ElapsedMilliseconds} proposals={actions.ProposedCandidates.Count}");
                var buildClock = System.Diagnostics.Stopwatch.StartNew();
                var plan = planner.BuildTurnPlan(
                    ctx,
                    actions,
                    role,
                    breedPolicy,
                    refusedSpells,
                    // Once the Eliotrope controller has returned a bounded
                    // proposal, rank only that small list even if its search
                    // clock just expired. Rechecking the expired deadline in
                    // the ranker would turn a valid movement/attack intent
                    // into an unscored idle turn.
                    proposalsOnly ? (System.Func<bool>)null : IsPlannerBudgetExpired,
                    actions.ProposedCandidates,
                    proposalsOnly);
                buildClock.Stop();
                ctx.Trace.Info(
                    "RuntimePhase",
                    $"plan_build_ms={buildClock.ElapsedMilliseconds}");
                if (!proposalsOnly
                    && IsPlannerBudgetExpired()
                    && !ShouldExecuteBuiltPlanDespiteExpiredBudget(
                        true,
                        plan != null && plan.HasActions,
                        plan != null && plan.HasMovement))
                {
                    TryUsePlannerDeadlineFallback();
                    break;
                }

                if (ctx.Breed == PlayableBreedEnum.Roublard
                    && RoublardAdventurerPolicy.ShouldReserveRoublabotSetup(ctx)
                    && RoublardAdventurerPolicy.IsRoublabotTemporarilyUnavailable(ctx)
                    && (plan == null || !plan.HasActions))
                {
                    ctx.Trace.Info("TurnPlan", "Roublabot wall setup held during initial summon cooldown");
                    break;
                }

                if (ctx.Breed == PlayableBreedEnum.Roublard
                    && RoublardAdventurerPolicy.ShouldReserveRoublabotSetup(ctx)
                    && RoublardAdventurerPolicy.IsRoublabotTemporarilyUnavailable(ctx)
                    && !plan.Actions.Any(action => action != null && action.SpellId == 13429)
                    && (plan.HasMovement || plan.Actions.Any(action => action != null && action.IsDamage)))
                {
                    var protection = plan.Actions.FirstOrDefault(action =>
                        action != null && action.SpellId == 13441 && action.MoveCell == null);
                    if (protection == null)
                    {
                        var protectedBomb = ctx.Fighter.Bombs
                            .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                            .OrderByDescending(bomb => bomb.Walls.Count)
                            .ThenBy(bomb => bomb.Id)
                            .FirstOrDefault();
                        if (protectedBomb != null
                            && actions.TryCast(
                                13441,
                                protectedBomb,
                                "protect Roublabot wall during summon cooldown"))
                        {
                            replans++;
                            continue;
                        }

                        ctx.Trace.Info(
                            "TurnPlan",
                            "Roublabot wall setup held during initial summon cooldown");
                        break;
                    }

                    plan = new AdventurerTurnPlan(
                        null,
                        new[] { protection },
                        protection.ApCost,
                        0,
                        protection.Score,
                        estimatedDamage: 0d,
                        searchTruncated: plan.SearchTruncated);
                    ctx.Trace.Info(
                        "TurnPlan",
                        "Roublabot wall setup protected with Poudre during summon cooldown");
                }

                if (plan == null)
                {
                    ctx.Trace.Info(Name, "whole-turn planner found no positive plan");
                    break;
                }

                if (plan.HasActions)
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        $"phase=normal_plan selected actions={string.Join(",", plan.Actions.Select(candidate => candidate.SpellId))} "
                        + $"moveCell={plan.MoveCell?.Id ?? -1} ap={plan.PlannedApCost} mp={plan.PlannedMpCost} "
                        + $"estimatedDamage={plan.EstimatedDamage:0.0} score={plan.Score:0.0}");
                }
                else
                {
                    ctx.Trace.Info("TurnPlan", "selected positioning-only plan");

                }

                // A setup-only plan must leave enough PA for a direct hit that
                // is already legal from the current state.  Without this guard
                // a controller could spend its last seven PA on utilities,
                // leave three PA, and lose a four-PA attack opportunity.
                var planHasExecutableActionsBeforeExecution = plan.Actions.Any(
                    action => action != null && action.SpellId > 0);
                var directDamageBeforeEliotropeMovement = ctx.Breed == PlayableBreedEnum.Eliotrope
                    && new AdventurerActions(ctx).HasCurrentCellDirectDamage();
                var usablePortalCountBeforeMovement = ctx.Breed == PlayableBreedEnum.Eliotrope
                    ? EliotropePortalNetworkState.Capture(ctx).UsablePortals.Count
                    : 0;
                if (ShouldProtectDirectDamageBeforeEliotropeMovement(
                        ctx.Breed == PlayableBreedEnum.Eliotrope,
                        planHasExecutableActionsBeforeExecution,
                        plan.HasMovement,
                        directDamageBeforeEliotropeMovement,
                        usablePortalCountBeforeMovement,
                        ctx.Fighter.AP)
                    && TrySpendRemainingAp(ctx, actions))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope direct fallback used before portal movement");
                    replans++;
                    continue;
                }

                if (TryProtectDirectOpportunityBeforeSetup(ctx, actions, plan))
                {
                    replans++;
                    continue;
                }

                var positioningTarget = actions.SelectBestEnemy();
                var hasBoundAction = plan.Actions.Any(action => action != null && action.MoveCell != null);
                var hasDamageAction = plan.Actions.Any(action => action != null && action.IsDamage);
                var isEliotropeNeutralizationPlan = ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && plan.Actions.Any(action => action != null && EliotropePortalController.IsNeutralSpell(action.SpellId));
                var allowTeamPortalTraversal = plan.Actions.Any(action => action != null
                    && action.MoveCell != null
                    && action.AllowTeamPortalTraversal);
                var skipEliotropePositioningAfterBudget = ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && proposalsOnly
                    && IsPlannerBudgetExpired()
                    && !plan.HasMovement
                    && !plan.Actions.Any(action => action != null && action.SpellId > 0);
                // A setup/control spell changes the state that the next plan
                // must read (for example a Zobal mask unlocks Furia). Do not
                // spend the replan on an end-positioning move first: let the
                // common owner rebuild from the new state and use the newly
                // legal attack. Pure control/debuff actions still get their
                // usual end positioning.
                var hasPostActionPositioning = !isEliotropeNeutralizationPlan
                    && !skipEliotropePositioningAfterBudget
                    && (!plan.HasActions
                    || hasDamageAction
                    || plan.Actions.Any(action => action != null
                        && (action.IsControl || action.IsDebuff)
                        && !action.IsSetup));
                if (skipEliotropePositioningAfterBudget)
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope positioning skipped after bounded controller budget; no actionable proposal");
                }
                Func<bool> endPositioning = null;
                if (hasPostActionPositioning)
                {
                    endPositioning = () => TryPositionAtEnd(
                        positioningTarget,
                        forceActionOpening: !plan.HasActions);
                }
                var enemyLifeBeforePlan = TotalEnemyLife(ctx);

                var beforeExecutionState = AdventurerStateFingerprint.Capture(ctx);
                var executeClock = System.Diagnostics.Stopwatch.StartNew();
                AdventurerTurnPlanExecutionResult result;
                using (actions.BeginExecution())
                {
                    result = executor.Execute(
                        plan,
                        cell => actions.TryMoveToCell(
                            cell,
                            "whole-turn planned move",
                            allowTackleRiskWithRemainingAp: plan.AllowUnsafeMovement,
                            allowTacticalDamageMove: hasDamageAction,
                            allowBoundAction: hasBoundAction,
                            allowTeamPortalTraversal: allowTeamPortalTraversal,
                            // An exact Xelor Telefrag setup cannot be safely
                            // rebased after a partial route: its symmetric
                            // geometry and follow-up legality are tied to the
                            // planned source cell.
                            allowPartialMove: !(ctx.Breed == PlayableBreedEnum.Xelor
                                && plan.Actions.Any(action => action != null
                                    && action.IsSetup
                                    && action.MoveCell != null))),
                        candidate =>
                        {
                            var executed = actions.Execute(candidate);
                            if (executed)
                            {
                                ctx.Refresh();
                            }
                            else if (candidate != null && candidate.SpellId > 0)
                            {
                                if (actions.LastExecutionResult
                                    == AdventurerActionExecutionResult.RuntimeRejected)
                                {
                                    refusedSpells.Add(candidate.SpellId);
                                    ctx.Trace.Info(
                                        "TurnPlan",
                                        $"phase=runtime_replan runtime refused planned spell#{candidate.SpellId}; excluded from next replan");
                                }
                                else
                                {
                                    ctx.Trace.Info(
                                        "TurnPlan",
                                        $"phase=replan policy rejected planned spell#{candidate.SpellId}; kept for next replan");
                                }
                            }
                            return executed;
                        },
                         endPositioning,
                        candidate =>
                        {
                            if (candidate.Target != null && !candidate.Target.IsAlive())
                            {
                                ctx.Trace.Info(
                                    "TurnPlan",
                                    $"runtime divergence: target of spell#{candidate.SpellId} is no longer alive");
                                return false;
                            }

                            string canExecuteReason;
                            if (!actions.CanExecutePlannedCandidate(candidate, out canExecuteReason))
                            {
                                ctx.Trace.Info(
                                    "TurnPlan",
                                    $"stale_plan_rejected spell#{candidate.SpellId} reason={canExecuteReason}");
                                return false;
                            }

                            return true;
                        },
                        actions.RebaseCandidateAfterPlannedMovement);
                }
                ctx.Refresh();
                var stateChanged = !string.Equals(
                    beforeExecutionState,
                    AdventurerStateFingerprint.Capture(ctx),
                    StringComparison.Ordinal);
                executeClock.Stop();
                var actualDamage = Math.Max(0, enemyLifeBeforePlan - TotalEnemyLife(ctx));
                ctx.Trace.Info(
                    "TurnPlan",
                    $"plan_result estimatedDamage={plan.EstimatedDamage:0.0} actualDamage={actualDamage} "
                    + $"ap={plan.PlannedApCost} mp={plan.PlannedMpCost} search_truncated={plan.SearchTruncated.ToString().ToLowerInvariant()}");
                ctx.Trace.Info(
                    "RuntimePhase",
                    $"plan_execute_ms={executeClock.ElapsedMilliseconds}");
                ctx.Trace.Info(
                    "TurnPlan",
                    $"execution_outcome={result.Outcome} reason={result.Reason ?? "none"} state_changed={stateChanged.ToString().ToLowerInvariant()}");

                if (ctx.Breed == PlayableBreedEnum.Eliotrope
                    && result.Outcome == AdventurerTurnPlanExecutionOutcome.RuntimeRejected
                    && result.ExecutedActionCount == 0
                    && !stateChanged
                    && string.Equals(
                        result.Reason,
                        "planned movement was refused by runtime",
                        StringComparison.Ordinal)
                    && plan.MoveCell != null)
                {
                    var rejectedPortalAction = plan.Actions.FirstOrDefault(action => action != null
                        && action.IsPortalRouted
                        && action.MoveCell != null
                        && action.MoveCell.Id == plan.MoveCell.Id
                        && action.Target != null);
                    if (rejectedPortalAction != null)
                    {
                        var networkSignature = EliotropePortalNetworkState.Capture(ctx).Signature;
                        ctx.Brain?.GetOrCreateFightState(
                            "eliotrope.combat-memory",
                            () => new EliotropeCombatMemory())
                            ?.RecordRejectedMovement(
                                rejectedPortalAction.Target.Id,
                                networkSignature,
                                plan.MoveCell.Id);
                        ctx.Trace.Info(
                            "Eliotrope",
                            $"portal damage move rejected by runtime destination={plan.MoveCell.Id}; excluded for current target/network");
                    }
                }

                var roublardWallPreparation = ctx.Breed == PlayableBreedEnum.Roublard
                    ? plan.Actions.FirstOrDefault(action => action != null
                        && RoublardAdventurerPolicy.ShouldEndTurnAfterWallPreparation(
                            result.Moved,
                            result.ExecutedActionCount,
                            action.MechanicPayoffReason))
                    : null;
                if (roublardWallPreparation != null)
                {
                    ctx.Trace.Info(
                        "Roublard",
                        $"verified wall-control position reached cell={ctx.Fighter?.Cell?.Id ?? (short)-1}; preserving AP for next turn");
                    break;
                }

                // Neutral disables an owned portal and is deliberately the
                // final Eliotrope action. Do not append a flee/reposition
                // move or rebuild another plan after the cast: that would
                // make the portal action non-final and could spend the next
                // turn's route setup in the same turn.
                if (isEliotropeNeutralizationPlan && result.ExecutedActionCount > 0)
                {
                    ctx.Trace.Info(
                        "Eliotrope",
                        "portal neutralisation completed; ending turn after final action");
                    break;
                }

                var planHasExecutableActions = plan.Actions.Any(action => action != null && action.SpellId > 0);
                var eliotropeMovementOnly = ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && !planHasExecutableActions
                    && (result.Moved || result.Positioned);
                var eliotropeCurrentCellDirect = eliotropeMovementOnly
                    && new AdventurerActions(ctx).HasCurrentCellDirectDamage();
                if (eliotropeMovementOnly)
                {
                    ctx.Trace.Info(
                        "Eliotrope",
                        $"portal movement result moved={result.Moved.ToString().ToLowerInvariant()} "
                        + $"positioned={result.Positioned.ToString().ToLowerInvariant()} "
                        + $"current_cell_direct={eliotropeCurrentCellDirect.ToString().ToLowerInvariant()}");
                    var eliotropeTurnPlan = ctx.GetOrCreateTurnState(
                        "eliotrope.turn-plan",
                        () => (EliotropeTurnPlan)null);
                    eliotropeTurnPlan?.RestartPlanningClock();
                }
                else if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && !planHasExecutableActions)
                {
                    ctx.Trace.Info(
                        "Eliotrope",
                        $"portal movement not classified planMovement={plan.HasMovement.ToString().ToLowerInvariant()} "
                        + $"plannedMp={plan.PlannedMpCost} moved={result.Moved.ToString().ToLowerInvariant()} "
                        + $"positioned={result.Positioned.ToString().ToLowerInvariant()} outcome={result.Outcome}");
                }

                if (ShouldSpendDirectDamageAfterEliotropeMovement(
                        eliotropeMovementOnly,
                        eliotropeCurrentCellDirect,
                        ctx.Fighter.AP)
                    && TrySpendRemainingAp(ctx, actions))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope direct fallback used after portal movement");
                    replans++;
                    continue;
                }

                // A bounded Eliotrope controller proposal already consumed
                // the portal-search budget. If that proposal executed a real
                // setup/route action and the new cell still has no direct hit,
                // finish the turn here. Re-entering the generic planner only
                // repeats flood fills and creates a false timeout after useful
                // portal preparation.
                if (ShouldStopAfterBoundedEliotropeSetup(
                        ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope,
                        proposalsOnly,
                        IsPlannerBudgetExpired(),
                        result.ExecutedActionCount,
                        plan.Actions.Any(action => action != null && action.IsDamage),
                        EliotropePortalController.CountPortalSetupDecisionsThisTurn(ctx)))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope bounded portal action completed; no direct damage from final cell");
                    break;
                }

                // A planned move can make its bound spell stale (portals and
                // blockers are the common case). The move already happened,
                // but no action succeeded, so the next plan must be allowed
                // to request a fresh action/movement pair instead of being
                // blocked forever by the old "movement awaits action" flag.
                if (result.Moved
                    && result.ExecutedActionCount == 0
                    && result.Outcome == AdventurerTurnPlanExecutionOutcome.RuntimeRejected)
                {
                    ctx.TurnCoordinator.PreparePositionOnlyReplan();
                    ctx.Trace.PreparePositionOnlyReplan();
                    ctx.Trace.Info(
                        "TurnPlan",
                        "stale moved plan reset movement gate for runtime replan");
                }

                if (!proposalsOnly && IsPlannerBudgetExpired())
                {
                    if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                        && result.Outcome == AdventurerTurnPlanExecutionOutcome.RuntimeRejected
                        && result.ExecutedActionCount == 0
                        && !new AdventurerActions(ctx).HasCurrentCellDirectDamage())
                    {
                        ctx.Trace.Info(
                            "TurnPlan",
                            "eliotrope route action rejected; no direct damage from current cell");
                        break;
                    }

                    if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                        && ShouldStopAfterEliotropePortalMove(
                            planHasExecutableActions,
                            result.Moved || result.Positioned,
                            eliotropeCurrentCellDirect,
                            ctx.Fighter.AP))
                    {
                        ctx.Trace.Info(
                            "TurnPlan",
                            "eliotrope portal movement completed after deadline; no direct damage from final cell");
                        break;
                    }

                    TryUsePlannerDeadlineFallback();
                    break;
                }

                if (!result.ReplanRequired && !stateChanged)
                {
                    if (ctx.Fighter != null
                        && ctx.Fighter.AP > 0
                        && plan.Actions.Any(AdventurerTurnPlanner.ChangesActorPosition))
                    {
                        replans++;
                        ctx.Trace.Info(
                            "TurnPlan",
                            $"rebuilding after position-changing spell attempt={replans}");
                        continue;
                    }

                    break;
                }

                replans++;
                ctx.Trace.Info(
                    "TurnPlan",
                    $"diverged after {result.ExecutedActionCount} action(s); rebuilding from runtime state attempt={replans}");

                var progressed = ctx.Fighter.AP < startAp
                    || ctx.Fighter.MP < startMp
                    || (ctx.Fighter.Cell?.Id ?? (short)-1) != startCell;
                if ((result.Positioned || eliotropeMovementOnly)
                    && !planHasExecutableActions
                    && progressed)
                {
                    // An Eliotrope emergency escape is a position-only plan
                    // even when the portal traversal reports Moved rather
                    // than Positioned. Re-arm the next planner pass so it can
                    // request the required cast-cell movement and attack.
                    ctx.TurnCoordinator.PreparePositionOnlyReplan();
                    ctx.Trace.PreparePositionOnlyReplan();
                }

                // A positioning-only plan is a last resort: it must not burn the
                // remaining AP while a legal damage cast is available. Once the
                // reposition is done, spend leftover AP on damage instead of
                // ending the turn idle (e.g. a summoner that finished summoning).
                var directDamageAfterPositioning = !plan.HasActions
                    && result.Positioned
                    && new AdventurerActions(ctx).HasCurrentCellDirectDamage();
                if (ShouldStopAfterPositionOnlyMove(
                        plan.HasActions,
                        result.Positioned,
                        directDamageAfterPositioning))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "positioning-only move completed; ending turn planning");
                    break;
                }

                if (result.Positioned && !plan.HasActions && directDamageAfterPositioning)
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "positioning-only move completed; direct attack now legal, rebuilding");
                }

                if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                    && ShouldStopAfterEliotropePortalMove(
                        planHasExecutableActions,
                        result.Moved || result.Positioned,
                        eliotropeCurrentCellDirect,
                        ctx.Fighter.AP))
                {
                    ctx.Trace.Info(
                        "TurnPlan",
                        "eliotrope portal movement completed; no direct damage from final cell");
                    break;
                }

                if (!progressed)
                {
                    // A stale movement-only proposal can leave a legal direct
                    // hit on the current cell. Spend that attack before
                    // trying another route; otherwise the planner can repeat
                    // the same blocked move with all PA still available.
                    if (ctx.Fighter != null
                        && ctx.Fighter.AP > 0
                        && new AdventurerActions(ctx).HasCurrentCellDirectDamage()
                        && TrySpendRemainingAp(ctx, actions))
                    {
                        ctx.Trace.Info("TurnPlan", "direct fallback used after no-progress movement refusal");
                        replans++;
                        continue;
                    }

                    // No actionable plan executed (e.g. every planned cast was
                    // refused at runtime). Do not sit idle with AP/MP left: force
                    // progress toward the fight so the next turn starts from a cell
                    // where the spells actually cast.
                    if (ctx.Fighter != null
                        && ctx.Fighter.AP > 0
                        && ctx.Fighter.MP > 0
                        && positioningTarget != null
                        && ctx.Fighter.CanMove())
                    {
                        if (TryPositionAtEnd(positioningTarget, forceActionOpening: true))
                        {
                            ctx.Trace.Info("TurnPlan", "forced progress move after no actionable plan");
                            replans++;

                            // The portal controller may reject a stale
                            // movement-only destination (usually a loop cell)
                            // and then move to a fresh route cell. That move is
                            // already the safe decision for this turn. Do not
                            // enter a second expired planner pass unless a
                            // real direct hit is now legal from the new cell.
                            if (ctx.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                                && !planHasExecutableActions)
                            {
                                var directAfterProgress = new AdventurerActions(ctx).HasCurrentCellDirectDamage();
                                ctx.Trace.Info(
                                    "Eliotrope",
                                    $"forced portal progress completed current_cell_direct={directAfterProgress.ToString().ToLowerInvariant()}");
                                if (!directAfterProgress)
                                    break;
                            }

                            continue;
                        }
                    }

                    ctx.Trace.Info("TurnPlan", "replan stopped because runtime state did not progress");
                    break;
                }

                if (!proposalsOnly && IsPlannerBudgetExpired())
                {
                    TryUsePlannerDeadlineFallback();
                    break;
                }
            }

            var requiredFinalContactEscape = RequiresContactEscape();
            if (ShouldApplyRequiredFinalPositioning(
                    requiredFinalContactEscape,
                    ctx.Fighter?.AP ?? 0,
                    ctx.Fighter?.MP ?? 0))
            {
                var moved = TryPositionAtEnd(
                    actions.SelectBestEnemy(),
                    forceActionOpening: false);
                ctx.Trace.Info(
                    "TurnPlan",
                    moved
                        ? "required contact escape completed at planner close"
                        : "required contact escape unavailable at planner close");
            }

        }

        private static bool TrySpendRemainingAp(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || ctx.Fighter.AP <= 0 || actions == null)
                return false;

            if (ctx.Breed == PlayableBreedEnum.Eliotrope)
            {
                // Portal-only lock release (spec #159): the lock holds while
                // the network is viable (a routed shot exists, or a placement/
                // move this turn could open one). When the network is declared
                // non viable for this turn, the AP fall on the best direct
                // dominant hit instead of a tour blanc.
                var directFallbackAllowed = EliotropePortalController.AllowsDirectFallback(ctx);
                var viable = !directFallbackAllowed && IsEliotropeNetworkViable(ctx, actions);
                if (viable)
                {
                    ctx.Trace.Info("TurnPlan", "direct fallback skipped; Eliotrope portal network still viable");
                    return false;
                }

                ctx.Trace.Info(
                    "TurnPlan",
                    directFallbackAllowed
                        ? "direct fallback unlocked; controller proved no safe portal action this turn"
                        : "direct fallback unlocked; Eliotrope portal network non viable this turn");
            }

            if (ctx.Breed == PlayableBreedEnum.Roublard
                && RoublardAdventurerPolicy.ShouldReserveRoublabotSetup(ctx)
                && RoublardAdventurerPolicy.IsRoublabotTemporarilyUnavailable(ctx))
            {
                ctx.Trace.Info("TurnPlan", "direct fallback skipped to preserve Roublabot wall setup");
                return false;
            }

            if (TrySpendRemainingApWithSummon(ctx, actions))
                return true;

            var startAp = ctx.Fighter.AP;
            var startMp = ctx.Fighter.MP;
            var startCell = ctx.Fighter.Cell?.Id ?? (short)-1;
            var cast = ctx.Breed == PlayableBreedEnum.Roublard
                ? actions.TrySpendRemainingLegalDamage(
                    "avoid_empty_turn specialized direct fallback")
                : actions.TryCastBestLegalDamage("avoid_empty_turn direct fallback");
            if (!cast)
                return false;

            ctx.Refresh();
            var progressed = ctx.Fighter != null
                && (ctx.Fighter.AP < startAp
                    || ctx.Fighter.MP < startMp
                    || (ctx.Fighter.Cell?.Id ?? (short)-1) != startCell);
            if (progressed)
                ctx.Trace.Info("TurnPlan", "direct fallback used remaining action points");

            return progressed;
        }

        private static bool TryProtectDirectOpportunityBeforeSetup(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerTurnPlan plan)
        {
            var sramPhase = ctx?.Breed == PlayableBreedEnum.Sram
                ? SramPhaseController.GetPhase(ctx)
                : SramCombatPhase.Direct;
            if (ctx?.Fighter == null
                || actions == null
                || plan == null
                || !plan.HasActions
                || !CanProtectDirectOpportunityBeforeSetup(ctx.Breed, sramPhase)
                || plan.Actions.Any(action => action != null && action.IsDamage)
                || (ctx.Breed == PlayableBreedEnum.Roublard
                    && plan.Actions.Any(action => action != null
                        && action.Priority == AdventurerCandidatePriority.BombWall
                        && action.MechanicPayoffScore > 0d))
                || ctx.Fighter.AP <= 0)
            {
                return false;
            }

            var direct = actions.FindBestLegalDirectDamageOpportunity();
            if (direct?.Spell?.CurrentSpellLevel == null)
                return false;

            var planContainsSummon = plan.Actions.Any(action => action != null && action.IsSummon);
            var directDamageIsLethal = direct.Target != null
                && direct.Target.LifePoints > 0
                && direct.EstimatedDamage >= direct.Target.LifePoints;
            var planContainsVerifiedStrategicSetup = plan.Actions.Any(action =>
                action != null
                && action.MechanicPayoffEvaluated
                && action.MechanicPayoffScore > 0d
                && action.MechanicPriority >= AdventurerCandidatePriority.StrategicSetup);
            if (!ShouldProtectDirectOpportunityBeforeVerifiedSetup(
                    planContainsVerifiedStrategicSetup,
                    directDamageIsLethal))
            {
                return false;
            }

            if (!ShouldProtectDirectOpportunityBeforeSummon(
                    ctx.Breed,
                    planContainsSummon,
                    directDamageIsLethal))
            {
                return false;
            }

            var directApCost = (int)direct.Spell.CurrentSpellLevel.ApCost;
            if (plan.PlannedApCost + directApCost <= ctx.Fighter.AP)
                return false;

            ctx.Trace.Info(
                "TurnPlan",
                $"direct opportunity reserved before setup spell#{direct.Spell.Id} "
                + $"direct_ap={directApCost} setup_ap={plan.PlannedApCost} "
                + $"available_ap={ctx.Fighter.AP}");
            return actions.TryCastBestLegalDamage("direct opportunity before setup");
        }

        /// <summary>
        /// Viability probe behind the portal-only lock: counts the routed-shot
        /// opportunities through the current network, the portal placements
        /// that could open one this turn, and the movement-unlocked direct
        /// shots. The caller has already run its movement phase, so "can't
        /// advance two cells" never releases the lock by itself — the move
        /// simulation is what proves the line cannot be opened.
        /// </summary>
        private static bool IsEliotropeNetworkViable(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null || ctx.Enemies == null)
                return true;

            var routedShotOptions = 0;
            var placementOptions = 0;
            var movementDirectOptions = 0;

            var fight = ctx.Fighter.Fight;
            var ownedPortals = fight == null
                ? new List<Portal>()
                : fight.GetTriggers()
                    .OfType<Portal>()
                    .Where(portal => portal != null
                        && portal.Caster == ctx.Fighter
                        && portal.IsActive
                        && !portal.IsNeutral
                        && portal.CenterCell != null)
                    .ToList();

            var target = actions.SelectBestEnemy();

            // 1. Routed shots through the current network: a cast whose cast
            // cell sits on an active owned portal and can hit an enemy.
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || facts.Semantic.TotalAverageDamage <= 0
                    || facts.Spell?.CurrentSpellLevel == null
                    || facts.Spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                {
                    continue;
                }

                foreach (var enemy in ctx.Enemies.Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
                {
                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan?.CastCell == null)
                        continue;

                    var routed = ownedPortals.Any(portal => portal.CenterCell.Id == plan.CastCell.Id);
                    if (routed)
                    {
                        routedShotOptions++;
                        break;
                    }
                }

                if (routedShotOptions > 0)
                    break;
            }

            // 2. Portal placements that could open a routed shot this turn:
            // remaining setup casts and an activable network (two active
            // portals after this placement make the projection live).
            var remainingSetups = CountPortalSetupDecisionsThisTurnFor(ctx) < 2
                && ownedPortals.Count >= 1
                && ctx.Fighter.AP > 1;
            var placementExhausted = EliotropePortalController.IsCurrentNetworkPlacementExhausted(ctx, ownedPortals);
            placementOptions = EliotropePortalRules.CountPlacementOptionsForDirectFallback(
                remainingSetups,
                placementExhausted);

            // 3. Movement-unlocked dominant direct shots: a dominant spell
            // that needs more MP than we have to close the range gap... the
            // movement phase has already been simulated by the caller, so any
            // remaining direct opportunity from the CURRENT cell counts.
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    || facts.Spell?.CurrentSpellLevel == null
                    || facts.Spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                {
                    continue;
                }

                foreach (var enemy in ctx.Enemies.Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
                {
                    if (actions.FindCastPlan(facts.SpellId, enemy) != null)
                    {
                        movementDirectOptions++;
                        break;
                    }
                }

                if (movementDirectOptions > 0)
                    break;
            }

            ctx.Trace?.Info(
                "Eliotrope",
                $"network viability routed={routedShotOptions} placement={placementOptions} moveDirect={movementDirectOptions} placementExhausted={placementExhausted}");

            return EliotropePortalRules.IsNetworkNonViableForDirectFallback(
                routedShotOptions,
                placementOptions,
                movementDirectOptions,
                ctx.Fighter.AP) == false;
        }

        private static int CountPortalSetupDecisionsThisTurnFor(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.SpellHistory == null || ctx.Fighter.Fight?.TimeLine == null)
                return 0;

            var round = ctx.Fighter.Fight.TimeLine.RoundNumber;
            return ctx.Fighter.SpellHistory.GetEntries(entry => entry != null
                    && entry.Spell != null
                    && EliotropePortalController.IsPortalSpell((int)entry.Spell.Id)
                    && entry.CastRound == round)
                .Count();
        }

        private static bool TrySpendRemainingApWithSummon(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx?.Breed != PlayableBreedEnum.Osamodas
                || ctx.Fighter == null
                || !ctx.Fighter.CanSummon()
                || actions == null)
            {
                return false;
            }

            var summon = new AdventurerPlanner().ChooseSummon(
                ctx,
                actions,
                AdventurerCombatRole.Summoner);
            if (summon == null || summon.SpellId <= 0)
                return false;

            if (summon.MoveCell != null
                && !actions.TryMoveToCell(
                    summon.MoveCell,
                    "avoid_empty_turn summon approach",
                    allowTackleRiskWithRemainingAp: false,
                    allowTacticalDamageMove: false,
                    allowBoundAction: false))
            {
                return false;
            }

            var cast = summon.CastCell != null
                ? actions.TryCastOnCell(
                    summon.SpellId,
                    summon.CastCell,
                    "avoid_empty_turn summon fallback")
                : summon.Target != null
                    && actions.TryCast(
                        summon.SpellId,
                        summon.Target,
                        "avoid_empty_turn summon fallback");
            if (!cast)
                return false;

            ctx.Refresh();
            ctx.Trace?.Info("TurnPlan", $"avoid_empty_turn summon fallback spell#{summon.SpellId}");
            return true;
        }

        private static bool TrySpendRemainingApAfterDeadline(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var used = false;
            var attempts = 0;

            // The full planner is out of time, but one direct cast is not always
            // enough. Keep using cheap legal dominant damage while AP actually
            // decreases. The bound prevents a bad spell definition from looping.
            while (ctx?.Fighter != null
                && ctx.Fighter.AP > 0
                && attempts++ < 6
                && TrySpendRemainingAp(ctx, actions))
            {
                used = true;
            }

            return used;
        }

        private static int TotalEnemyLife(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Sum(enemy => Math.Max(0, enemy.LifePoints));
        }
    }
}
