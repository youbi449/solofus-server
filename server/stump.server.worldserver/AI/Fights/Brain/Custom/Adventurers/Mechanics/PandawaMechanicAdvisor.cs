using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class PandawaMechanicAdvisor : IReplanSafeMechanicAdvisor, ISelectiveWholeTurnMechanicAdvisor
    {
        internal const string TeamCarryIntentSource = "PandawaTeamCarry";
        public const int Karcham = 12787;
        public const int Chamrak = 12810;
        public const int Stabilisation = 12789;
        public const int Bombance = 12804;
        public const int Picole = 12780;
        public const int Pandanlku = 12798;

        private const int SoberState = 3531;
        private const int DrunkState = 498;
        private const int CarryingState = (int)SpellStatesEnum.PORTEUR_3;
        private const string TurnIntentKey = "pandawa.turn-intent";

        private static readonly HashSet<int> StateGatedAirDamageSpells = new HashSet<int>
        {
            12782, // Schnaps
            12784, // Souffle Alcoolisé
            12807, // Engourdissement
            12814  // Nausée
        };

        internal static bool IsStateGatedAirDamageReady(
            AdventurerContext ctx,
            int spellId)
        {
            return !StateGatedAirDamageSpells.Contains(spellId)
                || ctx?.Fighter == null
                || ctx.Fighter.HasState(SoberState)
                || ctx.Fighter.HasState(DrunkState);
        }

        public PlayableBreedEnum Breed => PlayableBreedEnum.Pandawa;

        public bool IsWholeTurnProposal(AdventurerCandidate proposal)
        {
            return proposal != null
                && string.Equals(
                    proposal.IntentSource,
                    TeamCarryIntentSource,
                    StringComparison.Ordinal);
        }

        public bool ShouldUseWholeTurnProposal(
            AdventurerCandidate proposal,
            AdventurerTurnPlan bestSimplePlan)
        {
            if (!IsWholeTurnProposal(proposal)
                || !proposal.MechanicPayoffEvaluated)
                return false;

            var simpleLethal = bestSimplePlan?.Actions.Any(action =>
                action != null
                && action.IsDamage
                && (action.MechanicLethal
                    || action.Priority == AdventurerCandidatePriority.Kill
                    || action.TargetLifePoints > 0
                    && action.EstimatedDamage >= action.TargetLifePoints)) == true;
            var proposalLethal = proposal.MechanicLethal
                || proposal.Priority == AdventurerCandidatePriority.Kill
                || proposal.TargetLifePoints > 0
                && proposal.EstimatedDamage >= proposal.TargetLifePoints;
            if (simpleLethal && !proposalLethal)
                return false;

            // Pandawa advisor proposals carry two distinct values:
            // MechanicPayoffScore is the incremental gain used by ordinary
            // candidate scoring, while ExpectedPayoff is the verified absolute
            // macro value.  Compare the latter against the generic planner's
            // already-built mixed-action damage plan so both sides use the same
            // units.  This avoids promoting the carry by stuffing an absolute
            // turn value into an additive candidate bonus.
            var simpleDamage = Math.Max(0d, bestSimplePlan?.EstimatedDamage ?? 0d);
            return proposal.ExpectedPayoff > simpleDamage + 0.001d;
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            var intent = ctx.GetOrCreateTurnState(
                TurnIntentKey,
                () => new PandawaTurnIntent());
            if (ctx.Fighter.IsCarrying())
                return TryContributePendingThrow(ctx, actions, intent);

            if (intent.Active && TryContributePendingFollowUp(ctx, actions, intent))
                return true;

            var decision = EvaluateRuntime(ctx, actions);
            if (decision == null)
                return false;

            var selectedCarry = decision.Evaluation != null
                && decision.Evaluation.Accepted
                && decision.Evaluation.Kind == PandawaTacticalIntentKind.Carry;
            var rejectedCarryContributed = false;
            if (!selectedCarry
                && actions.IsCollectingIntents
                && decision.CarryExposureCandidate != null)
            {
                rejectedCarryContributed = actions.Execute(decision.CarryExposureCandidate);
            }

            if (decision.Evaluation == null || !decision.Evaluation.Accepted)
                return rejectedCarryContributed;

            AdventurerCandidate candidate;
            if (selectedCarry)
            {
                candidate = decision.CarryExposureCandidate;
                if (candidate == null)
                    return rejectedCarryContributed;

                CopyIntent(
                    CreatePendingThrowIntent(decision.Evaluation, decision.CarryPlan),
                    intent);
            }
            else
            {
                candidate = BuildSetupProposal(
                    actions,
                    decision.Evaluation,
                    decision.SetupPlan,
                    decision.CastPlan,
                    ctx.Fighter);
                if (candidate == null)
                    return rejectedCarryContributed;
            }

            var contributed = actions.Execute(candidate);
            if (contributed)
            {
                ctx.Trace.Info(
                    "Pandawa",
                    $"mechanic={decision.Evaluation.Kind} payoff={decision.Evaluation.Advantage:0.0} reason={decision.Evaluation.Reason}");
            }
            else if (decision.Evaluation.Kind == PandawaTacticalIntentKind.Carry)
            {
                intent.Active = false;
            }

            return contributed || rejectedCarryContributed;
        }

        private static bool TryContributePendingThrow(
            AdventurerContext ctx,
            AdventurerActions actions,
            PandawaTurnIntent intent)
        {
            var carried = ctx.Fighter.GetCarriedActor();
            var carrySpellId = intent?.CarrySpellId > 0 ? intent.CarrySpellId : Karcham;
            var throwCell = intent != null && intent.ThrowCellId >= 0
                ? ctx.Fighter.Fight.Map.GetCell(intent.ThrowCellId)
                : null;
            var free = throwCell != null && ctx.Fighter.Fight.IsCellFree(throwCell);
            var safe = free && IsThrowCellSafe(ctx, actions, throwCell, intent.FollowUpSpellId);
            var legal = throwCell != null
                && actions.CanCastOnCellFromCurrentCell(carrySpellId, throwCell)
                && actions.CanCastByHistory(carrySpellId, throwCell);
            var castPlan = legal ? actions.FindCastPlanOnCell(carrySpellId, throwCell) : null;
            if (castPlan != null && castPlan.MovementCost != 0)
                castPlan = null;

            var candidate = BuildPendingThrowProposal(
                actions,
                new PandawaPendingThrowSnapshot
                {
                    Intent = intent,
                    AvailableAp = Math.Max(0, ctx.Fighter.AP),
                    IsCarrying = carried != null,
                    CarriedTargetId = carried?.Id ?? 0d,
                    IsThrowLegal = legal && castPlan != null,
                    IsThrowCellFree = free,
                    IsThrowCellSafe = safe,
                    BoardSignature = CaptureBoardSignature(ctx, carried?.Id ?? 0d)
                },
                castPlan);
            if (candidate == null)
            {
                ctx.Trace.Info(
                    "Pandawa",
                    "pending throw invalidated because target, cell, safety or network changed");
                return false;
            }

            var contributed = actions.Execute(candidate);
            if (contributed)
            {
                ctx.Trace.Info(
                    "Pandawa",
                    $"throw target={intent.TargetId} cell={intent.ThrowCellId} followup=#{intent.FollowUpSpellId}");
            }
            return contributed;
        }

        private static bool TryContributePendingFollowUp(
            AdventurerContext ctx,
            AdventurerActions actions,
            PandawaTurnIntent intent)
        {
            var movedTarget = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .FirstOrDefault(enemy => enemy != null && enemy.IsAlive() && enemy.Id == intent.TargetId);
            var followUpTarget = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .FirstOrDefault(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.Cell.Id == intent.FollowUpCellId);
            if (movedTarget?.Cell == null
                || movedTarget.Cell.Id != intent.ThrowCellId
                || followUpTarget == null)
            {
                intent.Active = false;
                return false;
            }

            var castPlan = actions.FindCastPlan(intent.FollowUpSpellId, followUpTarget);
            if (castPlan == null || castPlan.MovementCost != 0)
            {
                intent.Active = false;
                return false;
            }

            var candidate = BuildPendingFollowUpProposal(
                actions,
                intent,
                followUpTarget,
                castPlan);
            if (candidate == null)
            {
                intent.Active = false;
                return false;
            }

            var contributed = actions.Execute(candidate);
            if (contributed)
            {
                ctx.Trace.Info(
                    "Pandawa",
                    $"followup spell=#{intent.FollowUpSpellId} cell={intent.FollowUpCellId} after throw");
            }
            return contributed;
        }

        private static PandawaRuntimeDecision EvaluateRuntime(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var decisions = new List<PandawaRuntimeDecision>();
            var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => enemy.Id)
                .ToArray();
            foreach (var target in enemies)
            {
                var simple = ProjectDamage(
                    ctx,
                    actions,
                    target,
                    Math.Max(0, ctx.Fighter.AP),
                    null,
                    0);
                if (target.LifePoints > 0 && simple.Damage >= target.LifePoints)
                    return null;
            }

            var teamCarry = BuildTeamCarryDecision(ctx, actions, enemies);
            if (teamCarry != null)
                decisions.Add(teamCarry);

            foreach (var target in enemies)
            {
                var simple = ProjectDamage(
                    ctx,
                    actions,
                    target,
                    Math.Max(0, ctx.Fighter.AP),
                    null,
                    0);

                var carryPlans = BuildCarryPlans(ctx, actions, target).ToArray();
                var setupPlans = BuildSetupPlans(ctx, actions, target).ToArray();
                var snapshot = new PandawaTacticalSnapshot
                {
                    AvailableAp = Math.Max(0, ctx.Fighter.AP),
                    TargetLife = Math.Max(0, target.LifePoints),
                    BestSimpleSpellId = simple.SpellId,
                    BestSimpleDamage = simple.Damage,
                    CarryPlans = carryPlans,
                    SetupPlans = setupPlans
                };
                var carryEvaluation = PandawaTacticalEvaluator.EvaluateCarry(snapshot);
                var evaluation = PandawaTacticalEvaluator.Evaluate(snapshot);

                var carry = carryPlans.FirstOrDefault(entry =>
                    entry.TargetId == carryEvaluation.TargetId
                    && entry.ThrowCellId == carryEvaluation.ThrowCellId
                    && entry.FollowUpSpellId == carryEvaluation.FollowUpSpellId);
                var carryCastPlan = carry != null
                    ? actions.FindCastPlan(carry.CarrySpellId, target)
                    : null;
                if (carryCastPlan != null && carryCastPlan.MovementCost != 0)
                    carryCastPlan = null;
                var carryExposureCandidate = BuildCarryExposureProposal(
                    actions,
                    carryEvaluation,
                    carry,
                    carryCastPlan);
                if (!evaluation.Accepted && carryExposureCandidate == null)
                    continue;

                var setup = setupPlans.FirstOrDefault(entry =>
                    entry.SpellId == evaluation.SetupSpellId
                    && entry.FollowUpSpellId == evaluation.FollowUpSpellId);
                var castPlan = !evaluation.Accepted
                    ? null
                    : evaluation.Kind == PandawaTacticalIntentKind.Carry
                        ? carryCastPlan
                        : actions.FindCastPlan(evaluation.SetupSpellId, ctx.Fighter);
                if (evaluation.Accepted
                    && (castPlan == null || castPlan.MovementCost != 0))
                {
                    if (carryExposureCandidate == null || carryEvaluation.Accepted)
                        continue;

                    evaluation = null;
                }

                decisions.Add(new PandawaRuntimeDecision
                {
                    Evaluation = evaluation,
                    Target = target,
                    CarryPlan = carry,
                    SetupPlan = setup,
                    CastPlan = castPlan,
                    CarryExposureCandidate = carryExposureCandidate
                });
            }

            return decisions
                .OrderByDescending(entry => entry.Evaluation?.Accepted == true ? 1 : 0)
                .ThenByDescending(entry => entry.Evaluation?.Advantage ?? 0d)
                .ThenByDescending(entry => entry.Evaluation?.SelectedDamage ?? 0d)
                .ThenBy(entry => entry.Target?.Id ?? double.MaxValue)
                .FirstOrDefault();
        }

        private static PandawaRuntimeDecision BuildTeamCarryDecision(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor[] enemies)
        {
            if (ctx?.Fighter == null || actions == null || enemies == null || enemies.Length < 2)
                return null;

            var availableAp = Math.Max(0, ctx.Fighter.AP);
            var baseline = ProjectTeamDamage(ctx, actions, enemies, availableAp, null, null);
            var plans = new List<PandawaCarryPlan>();
            var plansByKey = new Dictionary<string, PandawaCarryPlan>();
            foreach (var target in enemies)
            {
                foreach (var plan in BuildCarryPlans(ctx, actions, target))
                {
                    var remainingAp = Math.Max(0, availableAp - plan.CarryApCost - plan.ThrowApCost);
                    var throwCell = ctx.Fighter.Fight.Map.GetCell(plan.ThrowCellId);
                    var projected = ProjectTeamDamage(
                        ctx,
                        actions,
                        enemies,
                        remainingAp,
                        target,
                        throwCell);
                    if (projected.SpellId <= 0 || projected.Damage <= 0d)
                        continue;

                    var boardSignature = CaptureBoardSignature(ctx, target.Id);
                    var teamPlan = new PandawaCarryPlan
                    {
                        TargetId = plan.TargetId,
                        CarrySpellId = plan.CarrySpellId,
                        ThrowCellId = plan.ThrowCellId,
                        CarryApCost = plan.CarryApCost,
                        ThrowApCost = plan.ThrowApCost,
                        FollowUpSpellId = projected.SpellId,
                        FollowUpCellId = projected.CastCell.Id,
                        FollowUpApCost = projected.ApCost,
                        FollowUpDamage = projected.Damage,
                        TeamTurnValue = projected.Damage,
                        BoardSignature = boardSignature,
                        IsCarryLegal = plan.IsCarryLegal,
                        IsThrowLegal = plan.IsThrowLegal,
                        IsThrowCellFree = plan.IsThrowCellFree,
                        IsThrowCellSafe = plan.IsThrowCellSafe,
                        IsCasterSafe = true,
                        AreAlliesSafe = !actions.WouldHitAlly(projected.SpellId, projected.CastCell)
                    };
                    plans.Add(teamPlan);
                    plansByKey[TeamCarryKey(teamPlan)] = teamPlan;
                }
            }

            var evaluation = PandawaTacticalEvaluator.EvaluateTeamCarry(
                new PandawaTeamCarrySnapshot
                {
                    BoardSignature = CaptureBoardSignature(ctx, 0d),
                    BestTeamTurnValue = baseline.Damage,
                    CarryPlans = plans.ToArray()
                });
            var bestPlan = plans
                .OrderByDescending(plan => plan.TeamTurnValue)
                .ThenBy(plan => plan.ThrowCellId)
                .FirstOrDefault();
            ctx.Trace.Info(
                "Pandawa",
                $"team_carry baseline={baseline.Damage:0.0} plans={plans.Count} "
                + $"best={bestPlan?.TeamTurnValue ?? 0d:0.0} cell={bestPlan?.ThrowCellId ?? (short)-1} "
                + $"accepted={evaluation.Accepted} value={evaluation.SelectedDamage:0.0} "
                + $"reason={evaluation.Reason}");
            if (!evaluation.Accepted)
                return null;

            PandawaCarryPlan selected;
            if (!plansByKey.TryGetValue(TeamCarryKey(evaluation), out selected))
                return null;

            var targetActor = enemies.FirstOrDefault(enemy => enemy.Id == selected.TargetId);
            var castPlan = targetActor != null ? actions.FindCastPlan(selected.CarrySpellId, targetActor) : null;
            if (castPlan == null || castPlan.MovementCost != 0)
                return null;

            return new PandawaRuntimeDecision
            {
                Evaluation = evaluation,
                Target = targetActor,
                CarryPlan = selected,
                CastPlan = castPlan,
                CarryExposureCandidate = BuildTeamCarryProposal(actions, evaluation, selected, castPlan)
            };
        }

        private static PandawaTeamDamageProjection ProjectTeamDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor[] enemies,
            int availableAp,
            FightActor movedTarget,
            Cell movedTargetCell)
        {
            var best = new PandawaTeamDamageProjection();
            if (ctx?.Fighter?.Cell == null
                || actions == null
                || enemies == null
                || availableAp <= 0)
            {
                return best;
            }

            var dominant = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var projectedCells = enemies.ToDictionary(
                enemy => enemy.Id,
                enemy => movedTarget != null && enemy.Id == movedTarget.Id
                    ? movedTargetCell
                    : enemy.Cell);
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null
                    && facts.Semantic != null
                    && dominant.Contains(facts.SpellId)
                    && IsStateGatedAirDamageReady(ctx, facts.SpellId)
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)))
            {
                var level = facts.Spell.CurrentSpellLevel;
                var cost = (int)level.ApCost;
                if (cost <= 0 || cost > availableAp)
                    continue;

                var maxCasts = availableAp / cost;
                if (level.MaxCastPerTurn > 0)
                {
                    maxCasts = Math.Min(
                        maxCasts,
                        Math.Max(0, (int)level.MaxCastPerTurn
                            - CountCastsThisRound(ctx.Fighter, facts.SpellId, null)));
                }
                if (maxCasts <= 0)
                    continue;

                foreach (var castCell in projectedCells.Values
                    .Where(cell => cell != null)
                    .GroupBy(cell => cell.Id)
                    .Select(group => group.First()))
                {
                    if (!actions.CanCastOnCellFromCurrentCell(facts.SpellId, castCell)
                        || !actions.CanCastByHistory(facts.SpellId, castCell)
                        || actions.WouldHitAlly(facts.SpellId, castCell))
                    {
                        continue;
                    }

                    var affectedCellIds = GetDamageZoneCellIds(
                        ctx,
                        facts.SpellId,
                        castCell,
                        ctx.Fighter.Cell);
                    var total = enemies.Sum(enemy =>
                    {
                        Cell projectedCell;
                        if (!projectedCells.TryGetValue(enemy.Id, out projectedCell)
                            || projectedCell == null
                            || !affectedCellIds.Contains(projectedCell.Id))
                        {
                            return 0d;
                        }

                        var perCast = AdventurerDamageEstimator.Estimate(
                            facts.Semantic,
                            ctx.Fighter,
                            enemy);
                        return Math.Min(Math.Max(0, enemy.LifePoints), perCast * maxCasts);
                    });
                    if (total <= best.Damage)
                        continue;

                    best = new PandawaTeamDamageProjection
                    {
                        SpellId = facts.SpellId,
                        ApCost = cost,
                        Damage = total,
                        CastCell = castCell
                    };
                }
            }

            return best;
        }

        private static HashSet<short> GetDamageZoneCellIds(
            AdventurerContext ctx,
            int spellId,
            Cell castCell,
            Cell originCell)
        {
            var result = new HashSet<short>();
            var spell = ctx?.Fighter?.GetSpell(spellId);
            var map = ctx?.Fighter?.Fight?.Map;
            if (spell?.CurrentSpellLevel == null || map == null || castCell == null)
                return result;

            var center = new MapPoint(castCell);
            foreach (var effect in spell.CurrentSpellLevel.Effects ?? Enumerable.Empty<EffectBase>())
            {
                if (effect == null
                    || !EffectCategoryMapper.IsDamage(EffectCategoryMapper.GetCategory(effect.EffectId)))
                {
                    continue;
                }

                if (effect.ZoneSize == 0)
                {
                    result.Add(castCell.Id);
                    continue;
                }
                if (effect.ZoneSize >= 10)
                    continue;

                var origin = originCell != null ? new MapPoint(originCell) : ctx.Fighter.Position.Point;
                var zone = new Zone(
                    effect.ZoneShape,
                    (byte)effect.ZoneSize,
                    (byte)effect.ZoneMinSize,
                    origin.OrientationTo(center),
                    effect.ZoneEfficiencyPercent,
                    effect.ZoneMaxEfficiency);
                foreach (var cell in zone.GetCells(castCell, map).Where(cell => cell != null))
                    result.Add(cell.Id);
            }

            return result;
        }

        private static string CaptureBoardSignature(AdventurerContext ctx, double ignoredActorId)
        {
            if (ctx?.Fighter?.Fight?.Map == null || ctx.Fighter.Cell == null)
                return null;

            var actors = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Concat(ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null
                    && actor.IsAlive()
                    && actor.Id != ctx.Fighter.Id
                    && actor.Id != ignoredActorId)
                .OrderBy(actor => actor.Id)
                .Select(actor => $"{actor.Id:0}:{actor.Cell?.Id ?? (short)-1}");
            return $"map={ctx.Fighter.Fight.Map.Id}|pandawa={ctx.Fighter.Cell.Id}|actors={string.Join(",", actors)}";
        }

        private static string TeamCarryKey(PandawaCarryPlan plan)
        {
            return plan == null
                ? string.Empty
                : $"{plan.TargetId:0}|{plan.ThrowCellId}|{plan.FollowUpSpellId}";
        }

        private static string TeamCarryKey(PandawaTacticalEvaluation evaluation)
        {
            return evaluation == null
                ? string.Empty
                : $"{evaluation.TargetId:0}|{evaluation.ThrowCellId}|{evaluation.FollowUpSpellId}";
        }

        private static IEnumerable<PandawaCarryPlan> BuildCarryPlans(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var carrySpellId = ResolveCarrySpellId(actions);
            if (carrySpellId <= 0
                || target?.Cell == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point) != 1
                || !HasCarryCastsAvailable(ctx.Fighter, carrySpellId, 2))
            {
                yield break;
            }

            var carryPlan = actions.FindCastPlan(carrySpellId, target);
            var level = ctx.Fighter.GetSpell(carrySpellId)?.CurrentSpellLevel;
            if (carryPlan == null || carryPlan.MovementCost != 0 || level == null)
                yield break;

            var carryAp = (int)level.ApCost;
            var origin = ctx.Fighter.Position.Point;
            foreach (var cell in ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) == 1)
                .OrderBy(cell => cell.Id))
            {
                if (!actions.CanCastOnCellFromCellAfterState(
                        carrySpellId,
                        ctx.Fighter.Cell,
                        cell,
                        CarryingState))
                {
                    continue;
                }

                var followUp = ProjectDamage(
                    ctx,
                    actions,
                    target,
                    Math.Max(0, ctx.Fighter.AP - carryAp - carryAp),
                    cell,
                    0);
                if (followUp.SpellId <= 0
                    || followUp.ApCost <= 0
                    || !IsThrowCellSafe(ctx, actions, cell, followUp.SpellId))
                {
                    continue;
                }

                yield return new PandawaCarryPlan
                {
                    CarrySpellId = carrySpellId,
                    TargetId = target.Id,
                    ThrowCellId = cell.Id,
                    CarryApCost = carryAp,
                    ThrowApCost = carryAp,
                    FollowUpSpellId = followUp.SpellId,
                    FollowUpApCost = followUp.ApCost,
                    FollowUpDamage = followUp.Damage,
                    IsCarryLegal = true,
                    IsThrowLegal = true,
                    IsThrowCellFree = true,
                    IsThrowCellSafe = true
                };
            }
        }

        private static IEnumerable<PandawaSetupPlan> BuildSetupPlans(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var bombance = BuildStateSetupPlan(
                ctx,
                actions,
                target,
                Bombance,
                PandawaTacticalIntentKind.Bombance);
            if (bombance != null)
                yield return bombance;

            var picole = BuildStateSetupPlan(
                ctx,
                actions,
                target,
                Picole,
                PandawaTacticalIntentKind.Bombance);
            if (picole != null)
                yield return picole;

            var pandanlku = BuildPandanlkuPlan(ctx, actions, target);
            if (pandanlku != null)
                yield return pandanlku;
        }

        private static PandawaSetupPlan BuildStateSetupPlan(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int spellId,
            PandawaTacticalIntentKind kind)
        {
            var spell = ctx.Fighter.GetSpell(spellId);
            var level = spell?.CurrentSpellLevel;
            var castPlan = level == null ? null : actions.FindCastPlan(spellId, ctx.Fighter);
            if (level == null
                || castPlan == null
                || castPlan.MovementCost != 0
                || actions.HasBuffFromSpell(ctx.Fighter, spellId)
                || !actions.CanCastByHistory(spellId, ctx.Fighter.Cell))
            {
                return null;
            }

            var stateEffect = level.Effects?
                .OfType<EffectDice>()
                .FirstOrDefault(effect => effect.EffectId == EffectsEnum.Effect_AddState
                    && (effect.DiceNum > 0 ? effect.DiceNum : effect.Value) == DrunkState);
            var grantedAp = GuaranteedEffectValue(level.Effects?
                .FirstOrDefault(effect => effect.EffectId == EffectsEnum.Effect_AddAP_111));
            var power = (level.Effects ?? Enumerable.Empty<EffectBase>())
                .Where(effect => effect != null
                    && (effect.EffectId == EffectsEnum.Effect_IncreaseDamage_138
                        || effect.EffectId == EffectsEnum.Effect_AddDamageBonusPercent))
                .Sum(GuaranteedEffectValue);
            var setupAp = (int)level.ApCost;
            var projected = ProjectDamage(
                ctx,
                actions,
                target,
                Math.Max(0, ctx.Fighter.AP - setupAp + grantedAp),
                target.Cell,
                power,
                afterState: DrunkState);

            return new PandawaSetupPlan
            {
                Kind = kind,
                SpellId = spellId,
                ApCost = setupAp,
                EffectDuration = Math.Max(
                    stateEffect?.Duration ?? 0,
                    MaxRelevantEffectDuration(level.Effects)),
                GrantedAp = grantedAp,
                PowerBonus = power,
                ChangesState = stateEffect != null,
                FollowUpSpellId = projected.SpellId,
                FollowUpApCost = projected.ApCost,
                ProjectedDamage = projected.Damage,
                IsCastable = true
            };
        }

        private static PandawaSetupPlan BuildPandanlkuPlan(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var spell = ctx.Fighter.GetSpell(Pandanlku);
            var level = spell?.CurrentSpellLevel;
            var castPlan = level == null ? null : actions.FindCastPlan(Pandanlku, ctx.Fighter);
            if (level == null
                || castPlan == null
                || castPlan.MovementCost != 0
                || actions.HasBuffFromSpell(ctx.Fighter, Pandanlku)
                || !actions.CanCastByHistory(Pandanlku, ctx.Fighter.Cell))
            {
                return null;
            }

            var movementEffects = (level.Effects ?? Enumerable.Empty<EffectBase>())
                .Where(effect => effect != null
                    && (effect.EffectId == EffectsEnum.Effect_AddMP
                        || effect.EffectId == EffectsEnum.Effect_AddMP_128))
                .ToArray();
            var grantedMp = movementEffects.Sum(GuaranteedEffectValue);
            if (grantedMp <= 0)
                return null;

            var projected = ProjectDamageAfterAdditionalMovement(
                ctx,
                actions,
                target,
                Math.Max(0, ctx.Fighter.AP - (int)level.ApCost),
                grantedMp);
            return new PandawaSetupPlan
            {
                Kind = PandawaTacticalIntentKind.Pandanlku,
                SpellId = Pandanlku,
                ApCost = (int)level.ApCost,
                EffectDuration = movementEffects.Select(effect => effect.Duration).DefaultIfEmpty(0).Max(),
                GrantedMp = grantedMp,
                OpensSafeMovement = projected.OpensSafeMovement,
                FollowUpSpellId = projected.SpellId,
                FollowUpApCost = projected.ApCost,
                ProjectedDamage = projected.Damage,
                IsCastable = true
            };
        }

        private static PandawaDamageProjection ProjectDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int availableAp,
            Cell projectedTargetCell,
            int additionalPower,
            int? afterState = null)
        {
            var targetCell = projectedTargetCell ?? target?.Cell;
            if (targetCell == null || availableAp <= 0)
                return new PandawaDamageProjection();

            var dominant = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var options = new List<PandawaDamageOption>();
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null
                    && facts.Semantic != null
                    && dominant.Contains(facts.SpellId)
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)))
            {
                var level = facts.Spell.CurrentSpellLevel;
                var cost = (int)level.ApCost;
                var legal = cost > 0
                    && cost <= availableAp
                    && actions.CanCastByHistory(facts.SpellId, targetCell)
                    && !actions.WouldHitAlly(facts.SpellId, targetCell)
                    && (afterState.HasValue
                        ? actions.CanCastOnCellFromCellAfterState(
                            facts.SpellId,
                            ctx.Fighter.Cell,
                            targetCell,
                            afterState.Value)
                        : actions.CanCastOnCellFromCurrentCell(facts.SpellId, targetCell));
                if (!legal)
                    continue;

                var maxCasts = availableAp / cost;
                if (level.MaxCastPerTurn > 0)
                {
                    maxCasts = Math.Min(
                        maxCasts,
                        Math.Max(0, (int)level.MaxCastPerTurn
                            - CountCastsThisRound(ctx.Fighter, facts.SpellId, null)));
                }
                if (level.MaxCastPerTarget > 0)
                {
                    maxCasts = Math.Min(
                        maxCasts,
                        Math.Max(0, (int)level.MaxCastPerTarget
                            - CountCastsThisRound(ctx.Fighter, facts.SpellId, target)));
                }
                if (maxCasts <= 0)
                    continue;

                options.Add(new PandawaDamageOption
                {
                    SpellId = facts.SpellId,
                    ApCost = cost,
                    MaxCasts = maxCasts,
                    Damage = EstimateDamageWithAdditionalPower(
                        facts.Semantic,
                        ctx.Fighter,
                        target,
                        additionalPower)
                });
            }

            return BuildBestDamageSequence(options, availableAp);
        }

        private static PandawaDamageProjection BuildBestDamageSequence(
            IEnumerable<PandawaDamageOption> options,
            int availableAp)
        {
            var best = Enumerable.Range(0, Math.Max(0, availableAp) + 1)
                .Select(_ => new PandawaDamageProjection())
                .ToArray();
            foreach (var option in (options ?? Enumerable.Empty<PandawaDamageOption>())
                .Where(entry => entry != null
                    && entry.ApCost > 0
                    && entry.MaxCasts > 0
                    && entry.Damage > 0d)
                .OrderBy(entry => entry.SpellId))
            {
                var previous = best.Select(CloneProjection).ToArray();
                for (var ap = 0; ap <= availableAp; ap++)
                {
                    var maxCount = Math.Min(option.MaxCasts, ap / option.ApCost);
                    for (var count = 1; count <= maxCount; count++)
                    {
                        var prior = previous[ap - count * option.ApCost];
                        var damage = prior.Damage + count * option.Damage;
                        if (damage <= best[ap].Damage)
                            continue;

                        best[ap] = new PandawaDamageProjection
                        {
                            SpellId = prior.SpellId > 0 ? prior.SpellId : option.SpellId,
                            ApCost = prior.ApCost > 0 ? prior.ApCost : option.ApCost,
                            Damage = damage
                        };
                    }
                }
            }

            return best
                .OrderByDescending(entry => entry.Damage)
                .ThenBy(entry => entry.SpellId)
                .FirstOrDefault() ?? new PandawaDamageProjection();
        }

        private static PandawaDamageProjection CloneProjection(PandawaDamageProjection source)
        {
            return source == null
                ? new PandawaDamageProjection()
                : new PandawaDamageProjection
                {
                    SpellId = source.SpellId,
                    ApCost = source.ApCost,
                    Damage = source.Damage,
                    OpensSafeMovement = source.OpensSafeMovement
                };
        }

        private static int CountCastsThisRound(
            FightActor fighter,
            int spellId,
            FightActor target)
        {
            if (fighter?.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return 0;

            var round = fighter.Fight.TimeLine.RoundNumber;
            return fighter.SpellHistory.GetEntries(entry => entry?.Spell != null
                    && entry.Spell.SpellId == spellId
                    && entry.CastRound == round
                    && (target == null || entry.Target == target))
                .Count();
        }

        private static PandawaDamageProjection ProjectDamageAfterAdditionalMovement(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int availableAp,
            int additionalMovement)
        {
            var movementPolicy = AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Pandawa)?.MovementPolicy;
            if (movementPolicy == null || target?.Cell == null || availableAp <= 0)
                return new PandawaDamageProjection();

            return actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null
                    && facts.Semantic != null
                    && BreedElementPriorityRegistry.GetDominantElementSpells(ctx).Contains(facts.SpellId)
                    && IsStateGatedAirDamageReady(ctx, facts.SpellId)
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                .Select(facts =>
                {
                    if (actions.FindCastPlan(facts.SpellId, target) != null)
                        return null;
                    var plan = actions.FindCastPlanWithAdditionalMovement(
                        facts.SpellId,
                        target,
                        additionalMovement);
                    var cost = (int)facts.Spell.CurrentSpellLevel.ApCost;
                    double safety;
                    string reason;
                    var safe = plan?.MoveCell != null
                        && plan.MovementCost > ctx.Fighter.MP
                        && cost > 0
                        && cost <= availableAp
                        && !actions.WouldHitAlly(facts.SpellId, target.Cell, plan.MoveCell)
                        && !movementPolicy.IsUnsafeFinalCell(ctx, plan.MoveCell, out safety, out reason);
                    return new PandawaDamageProjection
                    {
                        SpellId = safe ? facts.SpellId : 0,
                        ApCost = safe ? cost : 0,
                        Damage = safe
                            ? AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, target)
                            : 0d,
                        OpensSafeMovement = safe
                    };
                })
                .Where(entry => entry != null && entry.SpellId > 0 && entry.Damage > 0d)
                .OrderByDescending(entry => entry.Damage)
                .ThenBy(entry => entry.SpellId)
                .FirstOrDefault() ?? new PandawaDamageProjection();
        }

        private static bool IsThrowCellSafe(
            AdventurerContext ctx,
            AdventurerActions actions,
            Cell cell,
            int followUpSpellId)
        {
            if (cell == null
                || followUpSpellId <= 0
                || actions.WouldHitAlly(followUpSpellId, cell))
            {
                return false;
            }

            var point = new MapPoint(cell);
            return !(ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.Id != ctx.Fighter.Id
                    && ally.Cell != null
                    && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static bool HasCarryCastsAvailable(FightActor fighter, int spellId, int required)
        {
            var level = fighter?.GetSpell(spellId)?.CurrentSpellLevel;
            if (level == null)
                return false;
            if (level.MaxCastPerTurn <= 0 || fighter.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return true;

            var round = fighter.Fight.TimeLine.RoundNumber;
            var used = fighter.SpellHistory.GetEntries(entry => entry?.Spell != null
                    && entry.Spell.SpellId == spellId
                    && entry.CastRound == round)
                .Count();
            return used + required <= level.MaxCastPerTurn;
        }

        private static int ResolveCarrySpellId(AdventurerActions actions)
        {
            if (actions?.IsSpellKnown(Karcham) == true)
                return Karcham;
            return actions?.IsSpellKnown(Chamrak) == true ? Chamrak : 0;
        }

        private static int GuaranteedEffectValue(EffectBase effect)
        {
            var dice = effect as EffectDice;
            if (dice != null)
                return Math.Max(0, dice.Min);
            return Math.Max(0, (effect as EffectInteger)?.Value ?? 0);
        }

        private static int MaxRelevantEffectDuration(IEnumerable<EffectBase> effects)
        {
            return (effects ?? Enumerable.Empty<EffectBase>())
                .Where(effect => effect != null)
                .Select(effect => effect.Duration)
                .DefaultIfEmpty(0)
                .Max();
        }

        private static double EstimateDamageWithAdditionalPower(
            SpellSemantic semantic,
            FightActor caster,
            FightActor target,
            int additionalPower)
        {
            return AdventurerDamageEstimator.Estimate(
                semantic,
                caster,
                target,
                Math.Max(0, additionalPower));
        }

        public static AdventurerCandidate BuildSetupProposal(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaSetupPlan setup,
            AdventurerCastPlan castPlan,
            FightActor caster)
        {
            if (evaluation == null
                || !evaluation.Accepted
                || setup == null
                || castPlan == null
                || evaluation.SetupSpellId != setup.SpellId
                || castPlan.SpellId != setup.SpellId)
            {
                return null;
            }

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                castPlan,
                caster,
                evaluation.Reason);
            ApplyVerifiedPayoff(
                candidate,
                evaluation,
                setup.SpellId,
                setup.ApCost,
                setup.FollowUpApCost,
                setup.FollowUpApCost);
            candidate.IsBuff = true;
            candidate.IsSetup = true;
            return candidate;
        }

        private static void CopyIntent(PandawaTurnIntent source, PandawaTurnIntent destination)
        {
            if (destination == null)
                return;
            if (source == null)
            {
                destination.Active = false;
                return;
            }

            destination.TargetId = source.TargetId;
            destination.CarrySpellId = source.CarrySpellId;
            destination.ThrowCellId = source.ThrowCellId;
            destination.ThrowApCost = source.ThrowApCost;
            destination.FollowUpSpellId = source.FollowUpSpellId;
            destination.FollowUpCellId = source.FollowUpCellId;
            destination.FollowUpApCost = source.FollowUpApCost;
            destination.SelectedDamage = source.SelectedDamage;
            destination.Advantage = source.Advantage;
            destination.BoardSignature = source.BoardSignature;
            destination.Active = source.Active;
        }

        public static AdventurerCandidate BuildCarryProposal(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaCarryPlan sequence,
            AdventurerCastPlan castPlan)
        {
            if (evaluation == null
                || !evaluation.Accepted
                || evaluation.Kind != PandawaTacticalIntentKind.Carry
                || sequence == null
                || castPlan == null
                || castPlan.SpellId != sequence.CarrySpellId
                || evaluation.TargetId != sequence.TargetId
                || evaluation.ThrowCellId != sequence.ThrowCellId)
            {
                return null;
            }

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                castPlan,
                castPlan.Target,
                evaluation.Reason);
            ApplyVerifiedPayoff(
                candidate,
                evaluation,
                sequence.CarrySpellId,
                sequence.CarryApCost,
                sequence.FollowUpApCost,
                sequence.ThrowApCost + sequence.FollowUpApCost);
            candidate.TargetId = evaluation.TargetId;
            candidate.IsControl = true;
            candidate.IsSetup = true;
            candidate.ExpectedTargetCellId = evaluation.ThrowCellId;
            candidate.AbandonCondition = "throw cell occupied or unsafe";
            return candidate;
        }

        internal static AdventurerCandidate BuildTeamCarryProposal(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaCarryPlan sequence,
            AdventurerCastPlan castPlan)
        {
            var candidate = BuildCarryProposal(actions, evaluation, sequence, castPlan);
            if (candidate != null)
                candidate.IntentSource = TeamCarryIntentSource;
            return candidate;
        }

        public static AdventurerCandidate BuildRejectedCarryProbe(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaCarryPlan sequence,
            AdventurerCastPlan castPlan)
        {
            if (evaluation == null
                || evaluation.Accepted
                || evaluation.Kind != PandawaTacticalIntentKind.Carry
                || string.IsNullOrWhiteSpace(evaluation.Reason)
                || sequence == null
                || castPlan == null
                || castPlan.SpellId != sequence.CarrySpellId
                || castPlan.MovementCost != 0)
            {
                return null;
            }

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                castPlan,
                castPlan.Target,
                evaluation.Reason);
            candidate.TargetId = sequence.TargetId;
            candidate.IsControl = true;
            candidate.IsSetup = true;
            return candidate;
        }

        public static AdventurerCandidate BuildCarryExposureProposal(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaCarryPlan sequence,
            AdventurerCastPlan castPlan)
        {
            if (evaluation == null || evaluation.Kind != PandawaTacticalIntentKind.Carry)
                return null;

            return evaluation.Accepted
                ? BuildCarryProposal(actions, evaluation, sequence, castPlan)
                : evaluation.Reason == "carry and throw do not improve damage"
                    ? BuildRejectedCarryProbe(actions, evaluation, sequence, castPlan)
                    : null;
        }

        public static PandawaTurnIntent CreatePendingThrowIntent(
            PandawaTacticalEvaluation evaluation,
            PandawaCarryPlan sequence)
        {
            if (evaluation == null
                || !evaluation.Accepted
                || evaluation.Kind != PandawaTacticalIntentKind.Carry
                || sequence == null
                || evaluation.TargetId != sequence.TargetId
                || evaluation.ThrowCellId != sequence.ThrowCellId)
            {
                return new PandawaTurnIntent();
            }

            return new PandawaTurnIntent
            {
                CarrySpellId = sequence.CarrySpellId,
                TargetId = sequence.TargetId,
                ThrowCellId = sequence.ThrowCellId,
                ThrowApCost = sequence.ThrowApCost,
                FollowUpSpellId = sequence.FollowUpSpellId,
                FollowUpCellId = sequence.FollowUpCellId,
                FollowUpApCost = sequence.FollowUpApCost,
                SelectedDamage = evaluation.SelectedDamage,
                Advantage = evaluation.Advantage,
                BoardSignature = evaluation.BoardSignature ?? sequence.BoardSignature,
                Active = true
            };
        }

        public static AdventurerCandidate BuildThrowProposal(
            AdventurerActions actions,
            PandawaTacticalEvaluation evaluation,
            PandawaTurnIntent intent,
            AdventurerCastPlan castPlan)
        {
            if (evaluation == null
                || !evaluation.Accepted
                || evaluation.Kind != PandawaTacticalIntentKind.Throw
                || intent == null
                || !intent.Active
                || castPlan == null
                || castPlan.SpellId != intent.CarrySpellId
                || castPlan.CastCell == null
                || castPlan.CastCell.Id != intent.ThrowCellId
                || evaluation.TargetId != intent.TargetId
                || evaluation.ThrowCellId != intent.ThrowCellId)
            {
                return null;
            }

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                castPlan,
                null,
                evaluation.Reason);
            ApplyVerifiedPayoff(
                candidate,
                evaluation,
                intent.CarrySpellId,
                intent.ThrowApCost,
                intent.FollowUpApCost,
                intent.FollowUpApCost);
            // Throw mode targets the empty destination cell. Keep the carried
            // actor only in PandawaTurnIntent; exposing it as Candidate.TargetId
            // makes the common per-target limiter mistake this for a second
            // carry on the same actor.
            candidate.TargetId = 0d;
            candidate.IsControl = true;
            candidate.IsSetup = true;
            // Carrying already changed the board. The verified throw is the
            // bound continuation of that accepted plan, not a fresh setup to
            // compare again with ordinary damage. A declared lethal hit may
            // still outrank Emergency in the common planner.
            candidate.MechanicPriority = AdventurerCandidatePriority.Emergency;
            candidate.ExpectedTargetCellId = intent.ThrowCellId;
            candidate.AbandonCondition = "throw cell occupied or unsafe";
            return candidate;
        }

        public static AdventurerCandidate BuildPendingThrowProposal(
            AdventurerActions actions,
            PandawaPendingThrowSnapshot snapshot,
            AdventurerCastPlan castPlan)
        {
            var evaluation = PandawaTacticalEvaluator.EvaluatePendingThrow(snapshot);
            if (!evaluation.Accepted)
            {
                if (evaluation.ShouldInvalidateIntent && snapshot?.Intent != null)
                    snapshot.Intent.Active = false;
                return null;
            }

            return BuildThrowProposal(actions, evaluation, snapshot.Intent, castPlan);
        }

        public static AdventurerCandidate BuildPendingFollowUpProposal(
            AdventurerActions actions,
            PandawaTurnIntent intent,
            FightActor target,
            AdventurerCastPlan castPlan)
        {
            if (intent == null
                || !intent.Active
                || intent.FollowUpSpellId <= 0
                || intent.FollowUpCellId < 0
                || castPlan == null
                || castPlan.SpellId != intent.FollowUpSpellId
                || castPlan.CastCell == null
                || castPlan.CastCell.Id != intent.FollowUpCellId)
            {
                return null;
            }

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                castPlan,
                target,
                "complete verified damage after Pandawa throw",
                isDamage: true);
            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = Math.Max(1d, intent.Advantage);
            candidate.MechanicPayoffReason = "complete verified damage after Pandawa throw";
            candidate.MechanicPriority = AdventurerCandidatePriority.Emergency;
            candidate.ExpectedPayoff = intent.SelectedDamage;
            candidate.PlannedFollowUpSpellId = intent.FollowUpSpellId;
            candidate.PlannedFollowUpApCost = intent.FollowUpApCost;
            return candidate;
        }

        private static void ApplyVerifiedPayoff(
            AdventurerCandidate candidate,
            PandawaTacticalEvaluation evaluation,
            int setupSpellId,
            int setupApCost,
            int followUpApCost,
            int reservedAp)
        {
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));

            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = evaluation.Advantage;
            candidate.MechanicPayoffReason = evaluation.Reason;
            candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
            candidate.ExpectedPayoff = evaluation.SelectedDamage;
            candidate.FollowUpScore = evaluation.SelectedDamage;
            candidate.PlannedSetupSpellId = setupSpellId;
            candidate.PlannedSetupApCost = setupApCost;
            candidate.PlannedFollowUpSpellId = evaluation.FollowUpSpellId;
            candidate.PlannedFollowUpApCost = followUpApCost;
            candidate.ReservedAp = reservedAp;
        }

        private sealed class PandawaRuntimeDecision
        {
            public PandawaTacticalEvaluation Evaluation { get; set; }

            public FightActor Target { get; set; }

            public PandawaCarryPlan CarryPlan { get; set; }

            public PandawaSetupPlan SetupPlan { get; set; }

            public AdventurerCastPlan CastPlan { get; set; }

            public AdventurerCandidate CarryExposureCandidate { get; set; }
        }

        private sealed class PandawaDamageProjection
        {
            public int SpellId { get; set; }

            public int ApCost { get; set; }

            public double Damage { get; set; }

            public bool OpensSafeMovement { get; set; }
        }

        private sealed class PandawaTeamDamageProjection
        {
            public int SpellId { get; set; }

            public int ApCost { get; set; }

            public double Damage { get; set; }

            public Cell CastCell { get; set; }
        }

        private sealed class PandawaDamageOption
        {
            public int SpellId { get; set; }

            public int ApCost { get; set; }

            public int MaxCasts { get; set; }

            public double Damage { get; set; }
        }
    }
}
