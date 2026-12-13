using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights;
using Stump.Server.WorldServer.AI.Fights.Planning;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SteamerTurretAdvisor : IReplanSafeMechanicAdvisor
    {
        private const int Embuscade = 13835;
        private const int Secourisme = 13836;
        private const int LongueVue = 13837;
        private const int Plongee = 13833;
        private const int Submersion = 14306;
        private const int Mortier = 29127;
        private const int MortierZoneRange = 2;
        private const int HarpoonerNaturalAttackRange = 7;
        private const int GuardianPayoffRange = 6;
        private const int TactirellePayoffRange = 6;
        private const double DecisiveZoneDamage = 400d;

        private static readonly int[] HarpoonerEarthSpells = { 3224, 3227, 3230 };
        private static readonly int[] HarpoonerWaterSpells = { 3223, 3226, 3229 };
        private static readonly int[] HarpoonerFireSpells = { 3222, 3225, 3228 };
        private static readonly int[] HarpoonerAirSpells = { 10082 };

        internal const int PlacementCastPlanBudgetMs = 100;

        public PlayableBreedEnum Breed => PlayableBreedEnum.Steamer;

        internal static AdventurerCandidate BuildEvolutionCandidate(
            AdventurerActions actions,
            AdventurerCastPlan plan,
            FightActor turret,
            string reason)
        {
            return AdventurerMechanicExecution.ToCandidate(actions, plan, turret, reason);
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            ctx.Refresh();
            var runtime = EvaluateRuntime(ctx, actions);
            var memory = ctx.GetOrCreateTurnState(
                SteamerTurnPlanMemory.FightStateKey,
                () => new SteamerTurnPlanMemory());
            if (runtime?.Evaluation == null || !runtime.Evaluation.UseMechanic)
            {
                memory?.ClearIntent();
                TraceDiagnostics(ctx, runtime);
                return false;
            }

            SteamerTacticalEvaluation evaluation;
            if (memory == null
                || !memory.TryGetIntent(runtime.BoardSignature, out evaluation))
            {
                evaluation = runtime.Evaluation;
                memory?.RememberIntent(runtime.BoardSignature, evaluation);
            }

            var selected = runtime.Options.FirstOrDefault(entry => Matches(entry.Option, evaluation));
            if (selected?.Candidate == null)
            {
                memory?.ClearIntent();
                return false;
            }

            SteamerTacticalCandidateAdapter.Apply(selected.Candidate, evaluation);
            var contributed = actions.Execute(selected.Candidate);
            if (contributed)
            {
                ctx.Trace?.Info(
                    "Steamer",
                    string.Format(
                        "mechanic={0} payoff={1:0.0} advantage={2:0.0} reason={3}",
                        evaluation.Kind,
                        evaluation.ProjectedValue,
                        evaluation.Advantage,
                        evaluation.Reason));
            }
            else
            {
                memory?.ClearIntent();
            }

            return contributed;
        }

        private static void TraceDiagnostics(AdventurerContext ctx, SteamerRuntimeDecision runtime)
        {
            if (ctx?.Trace == null || ctx.Fighter?.Summons == null)
                return;

            var turrets = ctx.Fighter.Summons
                .OfType<SummonedTurret>()
                .Where(entry => entry != null && entry.IsAlive())
                .ToArray();
            var tacticalLevel = turrets
                .Where(SteamerTurretSnapshot.Snapshot.IsTactirelle)
                .Select(SteamerTurretSnapshot.Snapshot.GetEvolutionLevel)
                .DefaultIfEmpty(0)
                .Max();
            ctx.Trace.Info(
                "Steamer",
                string.Format(
                    "mechanic=off turrets={0} tacticalLevel={1} options={2} reason={3}",
                    turrets.Length,
                    tacticalLevel,
                    runtime?.Options?.Count ?? 0,
                    runtime?.Evaluation?.Reason ?? "no evaluation"));
        }

        private static SteamerRuntimeDecision EvaluateRuntime(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var simple = actions.FindBestLegalDirectDamageOpportunity();
            var target = simple?.Target ?? actions.SelectBestEnemy();
            var targetLife = Math.Max(0, target?.LifePoints ?? 0);
            var simpleDamage = Math.Max(0, simple?.EstimatedDamage ?? 0);
            var simpleValue = targetLife > 0
                ? Math.Min(simpleDamage, targetLife)
                : simpleDamage;
            var boardSignature = BuildBoardSignature(ctx, target);
            var snapshot = SteamerTurretSnapshot.Snapshot.Create(ctx, target);
            var runtimeOptions = new List<SteamerRuntimeOption>();

            if (targetLife > 0 && simpleDamage >= targetLife)
            {
                return new SteamerRuntimeDecision
                {
                    BoardSignature = boardSignature,
                    Options = runtimeOptions,
                    Evaluation = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
                    {
                        AvailableAp = Math.Max(0, ctx.Fighter.AP),
                        TargetId = ToIntId(target),
                        TargetLife = targetLife,
                        BestSimpleDamage = simpleDamage,
                        BestSimpleValue = simpleValue,
                        BoardSignature = boardSignature,
                        Options = new SteamerTacticalOption[0]
                    })
                };
            }

            var woundedAlly = SelectWoundedAlly(ctx);
            var harpoonProfile = BuildHarpoonProfile(ctx);
            AddTurretPlacementOptions(
                ctx,
                actions,
                snapshot,
                target,
                woundedAlly,
                harpoonProfile,
                runtimeOptions);
            AddEvolutionOptions(
                ctx,
                actions,
                snapshot,
                target,
                woundedAlly,
                harpoonProfile,
                runtimeOptions);
            AddTacticalActivationOptions(
                ctx,
                actions,
                snapshot,
                target,
                runtimeOptions);
            AddEmbuscadeOption(
                ctx,
                actions,
                snapshot,
                target,
                runtimeOptions);

            var tactical = new SteamerTacticalSnapshot
            {
                AvailableAp = Math.Max(0, ctx.Fighter.AP),
                TargetId = ToIntId(target),
                TargetLife = targetLife,
                BestSimpleDamage = simpleDamage,
                BestSimpleValue = simpleValue,
                BoardSignature = boardSignature,
                Options = runtimeOptions.Select(entry => entry.Option).ToArray()
            };

            return new SteamerRuntimeDecision
            {
                BoardSignature = boardSignature,
                Options = runtimeOptions,
                Evaluation = SteamerTacticalEvaluator.Evaluate(tactical)
            };
        }

        private static void AddTurretPlacementOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            SteamerTurretSnapshot.Snapshot snapshot,
            FightActor target,
            FightActor woundedAlly,
            HarpoonProfile harpoonProfile,
            ICollection<SteamerRuntimeOption> options)
        {
            if (ctx?.Fighter == null
                || snapshot?.Turrets == null
                || !ctx.Fighter.CanSummon()
                || snapshot.Turrets.Length >= 2)
            {
                return;
            }

            if (!snapshot.Turrets.Any(SteamerTurretSnapshot.Snapshot.IsHarponneuse)
                && target != null)
            {
                AddPlacementOption(
                    ctx,
                    actions,
                    SteamerTacticalActionKind.SummonHarpooner,
                    SteamerTurretSnapshot.Harponneuse,
                    target,
                    false,
                    cell => EstimateHarpoonerPressure(ctx, cell, harpoonProfile).Value,
                    options);
            }

            if (!snapshot.Turrets.Any(SteamerTurretSnapshot.Snapshot.IsGardienne)
                && woundedAlly != null)
            {
                AddPlacementOption(
                    ctx,
                    actions,
                    SteamerTacticalActionKind.SummonGuardian,
                    SteamerTurretSnapshot.Gardienne,
                    woundedAlly,
                    true,
                    cell => EstimateGuardianPayoff(ctx, cell, woundedAlly),
                    options);
            }

            if (!snapshot.Turrets.Any(SteamerTurretSnapshot.Snapshot.IsTactirelle)
                && target != null)
            {
                var tacticalSpellId = ctx.Fighter.GetSpell(SteamerTurretSnapshot.Chalutier) != null
                    ? SteamerTurretSnapshot.Chalutier
                    : SteamerTurretSnapshot.Tactirelle;
                AddPlacementOption(
                    ctx,
                    actions,
                    SteamerTacticalActionKind.SummonTactirelle,
                    tacticalSpellId,
                    target,
                    false,
                    cell => EstimateTacticalTurretPayoff(ctx, cell, tacticalSpellId, target),
                    options);
            }
        }

        private static void AddPlacementOption(
            AdventurerContext ctx,
            AdventurerActions actions,
            SteamerTacticalActionKind kind,
            int spellId,
            FightActor payoffTarget,
            bool preferAllySafety,
            Func<Cell, double> estimatePayoff,
            ICollection<SteamerRuntimeOption> options)
        {
            var cell = FindPlacementCell(
                ctx,
                actions,
                spellId,
                payoffTarget,
                preferAllySafety,
                estimatePayoff);
            if (cell == null)
                return;

            var plan = actions.FindCastPlanOnCell(spellId, cell);
            if (plan == null)
                return;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                null,
                "advisor: reason=steamer concrete turret payoff");
            candidate.IsSummon = true;
            candidate.IsSetup = true;

            var value = Math.Max(0d, estimatePayoff(cell));
            var placement = new SteamerPlacementSnapshot
            {
                IsLegal = true,
                BlocksAllyPath = BlocksAllyPath(ctx, cell),
                BlocksAllySightline = AdventurerSightlineAdvisor.CountBlockedAllySightlines(ctx, cell) > 0,
                EffectiveDamage = kind == SteamerTacticalActionKind.SummonHarpooner ? value : 0d,
                EffectiveHealing = kind == SteamerTacticalActionKind.SummonGuardian ? value : 0d,
                SafeDisplacementGain = kind == SteamerTacticalActionKind.SummonTactirelle ? value : 0d,
                DecisivePayoff = kind == SteamerTacticalActionKind.SummonTactirelle
                    && IsDecisiveTacticalPlacement(ctx, spellId, cell, payoffTarget)
            };
            var option = SteamerTacticalEvaluator.BuildPlacementOption(
                kind,
                spellId,
                cell.Id,
                placement);
            option.ApCost = candidate.ApCost;
            option.TargetId = ToIntId(payoffTarget);
            option.StateSignature = "placement=" + cell.Id;
            options.Add(new SteamerRuntimeOption(option, candidate));
        }

        private static void AddEvolutionOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            SteamerTurretSnapshot.Snapshot snapshot,
            FightActor target,
            FightActor woundedAlly,
            HarpoonProfile harpoonProfile,
            ICollection<SteamerRuntimeOption> options)
        {
            if (snapshot?.Turrets == null)
                return;

            var evolutionSpell = ctx.Fighter.GetSpell(SteamerTurretSnapshot.Evolution);
            var damageEffect = evolutionSpell?.CurrentSpellLevel?.Effects?
                .FirstOrDefault(entry => entry != null
                    && entry.EffectId == EffectsEnum.Effect_IncreaseDamage_138);
            var damageBonus = GuaranteedEffectValue(damageEffect);
            var duration = Math.Max(1, damageEffect?.Duration ?? 1);

            foreach (var turret in snapshot.Turrets
                .Where(entry => entry != null
                    && entry.IsAlive()
                    && entry.Cell != null
                    && SteamerTurretSnapshot.Snapshot.CanEvolve(entry)))
            {
                var plan = actions.FindCastPlan(SteamerTurretSnapshot.Evolution, turret);
                if (plan == null)
                    continue;

                var followUpSpellId = 0;
                var followUpApCost = 0;
                var followUpValue = 0d;
                var decisivePayoff = false;
                var requiresImmediateReplan = false;
                var level = SteamerTurretSnapshot.Snapshot.GetEvolutionLevel(turret);

                if (SteamerTurretSnapshot.Snapshot.IsHarponneuse(turret))
                {
                    var pressure = EstimateHarpoonerPressure(ctx, turret.Cell, harpoonProfile);
                    if (level >= 2 && target != null)
                    {
                        var embuscadePlan = actions.FindCastPlan(Embuscade, target);
                        if (embuscadePlan != null)
                        {
                            var embuscade = AdventurerMechanicExecution.ToCandidate(
                                actions,
                                embuscadePlan,
                                target,
                                "advisor: projected embuscade after evolution",
                                true);
                            FillTargetFacts(embuscade, target);
                            followUpSpellId = Embuscade;
                            followUpApCost = embuscade.ApCost;
                            followUpValue = Math.Min(
                                Math.Max(0, target.LifePoints),
                                embuscade.EstimatedDamage + EstimateHarpoonerSpecialDamage(ctx, target));
                        }
                    }

                    if (followUpSpellId <= 0
                        && pressure.SpellId > 0
                        && pressure.Value > 0d
                        && damageBonus > 0)
                    {
                        followUpSpellId = pressure.SpellId;
                        followUpValue = pressure.Value * damageBonus / 100d * duration;
                    }
                }
                else if (level >= 2
                    && SteamerTurretSnapshot.Snapshot.IsGardienne(turret)
                    && woundedAlly != null)
                {
                    var supportPlan = actions.FindCastPlan(Secourisme, woundedAlly);
                    if (supportPlan != null)
                    {
                        followUpSpellId = Secourisme;
                        followUpApCost = GetPlanApCost(actions, supportPlan, woundedAlly);
                        followUpValue = Math.Max(0, woundedAlly.MaxLifePoints - woundedAlly.LifePoints);
                    }
                }
                else if (SteamerTurretSnapshot.Snapshot.IsTactirelle(turret))
                {
                    var activationSpellId = ResolveTacticalActivationSpell(ctx);
                    var activationPayoff = target == null
                        ? TacticalProjection.None
                        : ProjectTacticalActivationPayoff(ctx, turret, target);
                    if (activationSpellId > 0 && activationPayoff.Value > 0d)
                    {
                        followUpValue = activationPayoff.Value;
                        decisivePayoff = activationPayoff.IsDecisive;
                        requiresImmediateReplan = true;
                        if (level >= 2)
                        {
                            var activationPlan = actions.FindCastPlanOnCell(activationSpellId, turret.Cell);
                            followUpSpellId = activationPlan != null
                                ? activationSpellId
                                : SteamerTurretSnapshot.Evolution;
                            followUpApCost = 0;
                        }
                        else
                        {
                            followUpSpellId = SteamerTurretSnapshot.Evolution;
                            followUpApCost = 0;
                        }
                    }

                    if (followUpSpellId <= 0 && level >= 2 && target != null)
                    {
                        var controlPlan = actions.FindCastPlan(LongueVue, target);
                        if (controlPlan != null)
                        {
                            followUpSpellId = LongueVue;
                            followUpApCost = GetPlanApCost(actions, controlPlan, target);
                            followUpValue = EstimateTactirellePayoff(ctx, turret.Cell, target);
                        }
                    }
                }

                if (followUpSpellId <= 0 || followUpValue <= 0d)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    turret,
                    "advisor: reason=evolution has complete follow-up");
                candidate.IsBuff = true;
                candidate.IsSetup = true;
                candidate.RequiresImmediateReplan = requiresImmediateReplan;
                var option = new SteamerTacticalOption
                {
                    Kind = SteamerTacticalActionKind.Evolution,
                    SpellId = SteamerTurretSnapshot.Evolution,
                    CastCellId = plan.CastCell?.Id ?? (short)0,
                    TargetId = ToIntId(target),
                    TurretId = ToIntId(turret),
                    ApCost = candidate.ApCost,
                    FollowUpSpellId = followUpSpellId,
                    FollowUpApCost = followUpApCost,
                    IsLegal = true,
                    HasRealEffect = true,
                    IsNonBlocking = true,
                    DecisivePayoff = decisivePayoff,
                    ImmediateValue = Math.Max(0, turret.MaxLifePoints - turret.LifePoints),
                    FollowUpValue = followUpValue,
                    StateSignature = string.Format(
                        "turret={0}:e{1}:hp{2}",
                        turret.Id,
                        level,
                        turret.LifePoints)
                };
                options.Add(new SteamerRuntimeOption(option, candidate));
            }
        }

        private static void AddEmbuscadeOption(
            AdventurerContext ctx,
            AdventurerActions actions,
            SteamerTurretSnapshot.Snapshot snapshot,
            FightActor target,
            ICollection<SteamerRuntimeOption> options)
        {
            var harpooner = snapshot?.Turrets?
                .FirstOrDefault(entry => SteamerTurretSnapshot.Snapshot.IsHarponneuse(entry)
                    && entry.HasState((int)SpellStatesEnum.EVOLUTION_III_135));
            if (harpooner == null || target == null)
                return;

            var plan = actions.FindCastPlan(Embuscade, target);
            if (plan == null)
                return;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                target,
                "advisor: reason=embuscade with harpooner evolution iii",
                true);
            FillTargetFacts(candidate, target);
            var totalDamage = candidate.EstimatedDamage + EstimateHarpoonerSpecialDamage(ctx, target);
            if (totalDamage <= 0)
                return;

            var option = new SteamerTacticalOption
            {
                Kind = SteamerTacticalActionKind.Embuscade,
                SpellId = Embuscade,
                CastCellId = plan.CastCell?.Id ?? (short)0,
                TargetId = ToIntId(target),
                TurretId = ToIntId(harpooner),
                ApCost = candidate.ApCost,
                IsLegal = true,
                HasRealEffect = true,
                IsNonBlocking = true,
                RequiresState = true,
                RequiredStatePresent = true,
                ImmediateValue = Math.Min(Math.Max(0, target.LifePoints), totalDamage),
                StateSignature = "harpooner=" + harpooner.Id + ":e3"
            };
            options.Add(new SteamerRuntimeOption(option, candidate));
        }

        private static void AddTacticalActivationOptions(
            AdventurerContext ctx,
            AdventurerActions actions,
            SteamerTurretSnapshot.Snapshot snapshot,
            FightActor target,
            ICollection<SteamerRuntimeOption> options)
        {
            if (ctx?.Fighter == null || snapshot?.Turrets == null)
                return;

            var activationSpellId = ResolveTacticalActivationSpell(ctx);
            if (activationSpellId <= 0)
                return;

            foreach (var turret in snapshot.Turrets
                .Where(entry => entry != null
                    && entry.IsAlive()
                    && entry.Cell != null
                    && SteamerTurretSnapshot.Snapshot.IsTactirelle(entry)
                    && SteamerTurretSnapshot.Snapshot.GetEvolutionLevel(entry) >= 3))
            {
                var payoff = ProjectTacticalActivationPayoff(ctx, turret, target);
                if (payoff.Value <= 0d)
                {
                    TraceActivationProbe(ctx, activationSpellId, turret, payoff, null, "no-payoff");
                    continue;
                }

                var plan = actions.FindCastPlanOnCell(activationSpellId, turret.Cell);
                if (plan == null)
                {
                    TraceActivationProbe(ctx, activationSpellId, turret, payoff, null, "no-plan");
                    continue;
                }

                TraceActivationProbe(ctx, activationSpellId, turret, payoff, plan, "option");

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    turret,
                    "advisor: reason=tactical turret special activation");
                candidate.IsBuff = true;
                candidate.IsSetup = true;

                var option = new SteamerTacticalOption
                {
                    Kind = SteamerTacticalActionKind.ActivateSpecial,
                    SpellId = activationSpellId,
                    CastCellId = turret.Cell.Id,
                    TargetId = ToIntId(target),
                    TurretId = ToIntId(turret),
                    ApCost = candidate.ApCost,
                    IsLegal = true,
                    HasRealEffect = true,
                    IsNonBlocking = true,
                    DecisivePayoff = payoff.IsDecisive,
                    ImmediateValue = payoff.Value,
                    StateSignature = "activate=" + turret.Id + ":e" + SteamerTurretSnapshot.Snapshot.GetEvolutionLevel(turret)
                };
                options.Add(new SteamerRuntimeOption(option, candidate));
            }
        }

        private static void TraceActivationProbe(
            AdventurerContext ctx,
            int activationSpellId,
            SummonedTurret turret,
            TacticalProjection payoff,
            AdventurerCastPlan plan,
            string stage)
        {
            if (ctx?.Trace == null || turret?.Cell == null)
                return;

            var nearest = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => new MapPoint(turret.Cell).ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(uint.MaxValue)
                .Min();
            ctx.Trace.Info(
                "Steamer",
                string.Format(
                    "activation-probe stage={0} spell={1} turret={2} cell={3} enemies={4} value={5:0.0} decisive={6} nearest={7} plan={8}",
                    stage,
                    activationSpellId,
                    ToIntId(turret),
                    turret.Cell.Id,
                    payoff.Enemies,
                    payoff.Value,
                    payoff.IsDecisive,
                    nearest,
                    plan != null));
        }

        private static int ResolveTacticalActivationSpell(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return 0;

            if (ctx.Fighter.GetSpell(Plongee) != null)
                return Plongee;

            return ctx.Fighter.GetSpell(Submersion) != null ? Submersion : 0;
        }

        private static double EstimateTacticalTurretPayoff(
            AdventurerContext ctx,
            Cell cell,
            int spellId,
            FightActor target)
        {
            if (spellId == SteamerTurretSnapshot.Chalutier)
            {
                var mortarPayoff = EstimateMortierPayoff(ctx, cell);
                if (mortarPayoff > 0d)
                    return mortarPayoff;
            }

            return EstimateTactirellePayoff(ctx, cell, target);
        }

        private static double EstimateMortierPayoff(AdventurerContext ctx, Cell turretCell)
        {
            return ProjectMortierPayoff(ctx, turretCell).Value;
        }

        private static TacticalProjection ProjectMortierPayoff(
            AdventurerContext ctx,
            Cell turretCell)
        {
            if (ctx?.Fighter?.Fight?.Map == null || turretCell == null)
                return TacticalProjection.None;

            var spell = TryCreateSpell(Mortier, 3);
            var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
            if (semantic == null)
                return TacticalProjection.None;

            var projection = new TacticalProjection();
            var turretPoint = new MapPoint(turretCell);
            foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy == null
                    || !enemy.IsAlive()
                    || enemy.Cell == null)
                {
                    continue;
                }

                var distance = turretPoint.ManhattanDistanceTo(enemy.Position.Point);
                var damage = Math.Max(
                    0d,
                    AdventurerDamageEstimator.Estimate(semantic, ctx.Fighter, enemy));
                ctx.Trace?.Info(
                    "Steamer",
                    string.Format(
                        "mortar-probe turretCell={0} enemy={1} dist={2} dmg={3:0.0} damages={4}",
                        turretCell.Id,
                        ToIntId(enemy),
                        distance,
                        damage,
                        semantic.Damages.Count));
                if (distance > MortierZoneRange || damage <= 0d)
                    continue;

                projection.Enemies++;
                projection.Value += Math.Min(Math.Max(0, enemy.LifePoints), damage);
                projection.Kills |= damage >= Math.Max(1, enemy.LifePoints);
            }

            return projection;
        }

        private static TacticalProjection ProjectTacticalActivationPayoff(
            AdventurerContext ctx,
            SummonedTurret turret,
            FightActor target)
        {
            if (ctx?.Fighter?.Fight?.Map == null || turret?.Cell == null)
                return TacticalProjection.None;

            if (SummonedTurret.NormalizeMonsterId(turret.Monster.Template.Id) == (int)MonsterIdEnum.CHALUTIER)
                return ProjectMortierPayoff(ctx, turret.Cell);

            var value = EstimateTactirellePayoff(ctx, turret.Cell, target);
            return value > 0d
                ? new TacticalProjection { Value = value, Enemies = 1 }
                : TacticalProjection.None;
        }

        private static bool IsDecisiveTacticalPlacement(
            AdventurerContext ctx,
            int spellId,
            Cell cell,
            FightActor target)
        {
            if (spellId == SteamerTurretSnapshot.Chalutier)
                return ProjectMortierPayoff(ctx, cell).IsDecisive;

            if (spellId != SteamerTurretSnapshot.Tactirelle)
                return false;

            var payoffs = (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && EstimateTactirellePayoff(ctx, cell, enemy) > 0d);
            return payoffs >= 2;
        }

        private static Cell FindPlacementCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId,
            FightActor target,
            bool preferAllySafety,
            Func<Cell, double> estimatePayoff)
        {
            if (ctx?.Fighter?.Fight?.Map == null || target?.Cell == null || estimatePayoff == null)
                return null;

            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            var spell = ctx.Fighter.GetSpell(spellId);
            var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
            var castRange = Math.Max(1, semantic?.Range ?? 1);
            var reachableRange = castRange + Math.Max(0, ctx.Fighter.MP);
            var threatMap = new ThreatMapBuilder().Build(fight, ctx.Fighter, ctx.Enemies);
            var tacticalTurret = spellId == SteamerTurretSnapshot.Tactirelle
                || spellId == SteamerTurretSnapshot.Chalutier;
            var payoffCache = new Dictionary<short, double>();
            Func<Cell, double> payoff = cell =>
            {
                double value;
                if (!payoffCache.TryGetValue(cell.Id, out value))
                {
                    value = Math.Max(0d, estimatePayoff(cell));
                    payoffCache[cell.Id] = value;
                }
                return value;
            };
            var decisiveCache = new Dictionary<short, bool>();
            Func<Cell, bool> decisive = cell =>
            {
                bool value;
                if (!decisiveCache.TryGetValue(cell.Id, out value))
                {
                    value = IsDecisiveTacticalPlacement(ctx, spellId, cell, target);
                    decisiveCache[cell.Id] = value;
                }
                return value;
            };
            var orderedCells = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= reachableRange
                    && !BlocksAllyPath(ctx, cell)
                    && AdventurerSightlineAdvisor.CountBlockedAllySightlines(ctx, cell) == 0)
                .Select(cell => new
                {
                    Cell = cell,
                    Payoff = payoff(cell),
                    Safe = !threatMap.Contains(cell.Id),
                    Decisive = decisive(cell),
                    Safety = DistanceToNearestEnemy(ctx, cell),
                    EvolutionReach = actions.CanCastOnCellFromCurrentCell(
                        SteamerTurretSnapshot.Evolution,
                        cell),
                    SightlineScore = AdventurerSightlineAdvisor.ScorePlacement(
                        ctx,
                        cell,
                        AdventurerSightlinePlacementKind.PlacedActor),
                    Distance = origin.ManhattanDistanceTo(new MapPoint(cell)),
                    TargetDistance = target.Position.Point.ManhattanDistanceTo(new MapPoint(cell))
                })
                .Where(entry => entry.Payoff > 0d)
                .Where(entry => entry.Safe || tacticalTurret && entry.Decisive)
                .Where(entry => entry.EvolutionReach || spellId != SteamerTurretSnapshot.Harponneuse)
                .OrderByDescending(entry => entry.Safe)
                .ThenByDescending(entry => entry.Payoff)
                .ThenBy(entry => preferAllySafety ? entry.TargetDistance : 0)
                .ThenByDescending(entry => entry.SightlineScore)
                .ThenByDescending(entry => entry.Safety)
                .ThenBy(entry => entry.Distance)
                .ThenBy(entry => entry.Cell.Id)
                .Select(entry => entry.Cell)
                .ToList();

            var direct = orderedCells.FirstOrDefault(cell =>
                actions.CanCastOnCellFromCurrentCell(spellId, cell));
            if (direct != null)
                return direct;

            return FirstValidWithinBudget(
                orderedCells,
                cell => actions.FindCastPlanOnCell(spellId, cell) != null,
                PlacementCastPlanBudgetMs);
        }

        internal static T FirstValidWithinBudget<T>(
            IEnumerable<T> candidates,
            Func<T, bool> isValid,
            int budgetMilliseconds)
        {
            if (candidates == null || isValid == null || budgetMilliseconds <= 0)
                return default(T);

            var clock = Stopwatch.StartNew();
            foreach (var candidate in candidates)
            {
                if (clock.ElapsedMilliseconds >= budgetMilliseconds)
                    break;
                if (isValid(candidate))
                    return candidate;
            }

            return default(T);
        }

        private static HarpoonProfile BuildHarpoonProfile(AdventurerContext ctx)
        {
            var profile = new HarpoonProfile();
            foreach (var spellId in GetHarpoonerNaturalSpellIds(ctx?.DominantElement ?? AdventurerElement.Unknown))
            {
                var spell = TryCreateSpell(spellId);
                var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
                if (semantic == null || semantic.TotalAverageDamage <= 0)
                    continue;

                var projection = new HarpoonSpellProjection
                {
                    SpellId = spellId,
                    Range = Math.Max(1, semantic.Range)
                };
                foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
                {
                    if (enemy == null || !enemy.IsAlive() || enemy.Cell == null)
                        continue;
                    projection.DamageByEnemy[ToIntId(enemy)] = Math.Max(
                        0,
                        AdventurerDamageEstimator.Estimate(semantic, ctx.Fighter, enemy));
                }
                profile.Spells.Add(projection);
            }
            return profile;
        }

        private static HarpoonPressure EstimateHarpoonerPressure(
            AdventurerContext ctx,
            Cell cell,
            HarpoonProfile profile)
        {
            if (ctx?.Fighter?.Fight == null || cell == null || profile == null)
                return new HarpoonPressure();

            var origin = new MapPoint(cell);
            var value = 0d;
            var followUpSpell = 0;
            var bestSingle = 0d;
            foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy == null || !enemy.IsAlive() || enemy.Cell == null)
                    continue;

                var distance = origin.ManhattanDistanceTo(enemy.Position.Point);
                if (distance > HarpoonerNaturalAttackRange
                    || !ctx.Fighter.Fight.CanBeSeen(cell, enemy.Cell, false, ctx.Fighter))
                {
                    continue;
                }

                var best = profile.Spells
                    .Where(entry => distance <= entry.Range)
                    .Select(entry => new
                    {
                        entry.SpellId,
                        Damage = entry.DamageByEnemy.TryGetValue(ToIntId(enemy), out var damage)
                            ? damage
                            : 0d
                    })
                    .OrderByDescending(entry => entry.Damage)
                    .ThenBy(entry => entry.SpellId)
                    .FirstOrDefault();
                if (best == null || best.Damage <= 0d)
                    continue;

                value += Math.Min(best.Damage, Math.Max(0, enemy.LifePoints));
                if (best.Damage > bestSingle)
                {
                    bestSingle = best.Damage;
                    followUpSpell = best.SpellId;
                }
            }

            return new HarpoonPressure
            {
                SpellId = followUpSpell,
                Value = value
            };
        }

        private static double EstimateGuardianPayoff(
            AdventurerContext ctx,
            Cell cell,
            FightActor woundedAlly)
        {
            if (ctx == null
                || cell == null
                || woundedAlly == null
                || woundedAlly.Cell == null
                || woundedAlly.MaxLifePoints <= 0)
            {
                return 0d;
            }

            var missingHp = Math.Max(0, woundedAlly.MaxLifePoints - woundedAlly.LifePoints);
            var allyDistance = new MapPoint(cell).ManhattanDistanceTo(woundedAlly.Position.Point);
            if (missingHp <= 0 || allyDistance > GuardianPayoffRange)
                return 0d;

            var enemyDistance = DistanceToNearestEnemy(ctx, cell);
            if (enemyDistance <= 3 && enemyDistance < allyDistance)
                return 0d;

            return missingHp;
        }

        private static double EstimateTactirellePayoff(
            AdventurerContext ctx,
            Cell turretCell,
            FightActor target)
        {
            if (ctx?.Fighter?.Fight?.Map == null
                || turretCell == null
                || target?.Cell == null
                || target.HasState((int)SpellStatesEnum.ENRACINE_6)
                || target.HasState((int)SpellStatesEnum.INDEPLACABLE_97))
            {
                return 0d;
            }

            var turretPoint = new MapPoint(turretCell);
            if (turretPoint.ManhattanDistanceTo(target.Position.Point) > TactirellePayoffRange
                || !ctx.Fighter.Fight.CanBeSeen(turretCell, target.Cell, false, ctx.Fighter))
            {
                return 0d;
            }

            var direction = turretPoint.OrientationTo(target.Position.Point);
            var landingPoint = target.Position.Point.GetCellInDirection(direction, 1);
            var landingCell = landingPoint != null
                ? ctx.Fighter.Fight.Map.GetCell(landingPoint.CellId)
                : null;
            if (landingCell == null
                || !landingCell.Walkable
                || landingCell.NonWalkableDuringFight
                || !ctx.Fighter.Fight.IsCellFree(landingCell))
            {
                return 0d;
            }

            var before = DistanceToNearestAlly(ctx, target.Position.Point);
            var after = DistanceToNearestAlly(ctx, landingPoint);
            return Math.Max(0, after - before);
        }

        private static int EstimateHarpoonerSpecialDamage(
            AdventurerContext ctx,
            FightActor target)
        {
            var spellId = GetHarpoonerSpecialSpellId(ctx?.DominantElement ?? AdventurerElement.Unknown);
            var spell = TryCreateSpell(spellId);
            var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
            return semantic == null
                ? 0
                : Math.Max(0, AdventurerDamageEstimator.Estimate(semantic, ctx?.Fighter, target));
        }

        private static Spell TryCreateSpell(int spellId)
        {
            return TryCreateSpell(spellId, 1);
        }

        private static Spell TryCreateSpell(int spellId, byte level)
        {
            if (spellId <= 0 || SpellManager.Instance.GetSpellTemplate(spellId) == null)
                return null;

            try
            {
                return new Spell(spellId, level);
            }
            catch
            {
                return null;
            }
        }

        private static int[] GetHarpoonerNaturalSpellIds(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Earth:
                    return HarpoonerEarthSpells;
                case AdventurerElement.Water:
                    return HarpoonerWaterSpells;
                case AdventurerElement.Air:
                    return HarpoonerAirSpells;
                case AdventurerElement.Fire:
                    return HarpoonerFireSpells;
                default:
                    return new int[0];
            }
        }

        private static int GetHarpoonerSpecialSpellId(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Earth:
                    return 3239;
                case AdventurerElement.Water:
                    return 3232;
                case AdventurerElement.Air:
                    return 10083;
                case AdventurerElement.Fire:
                    return 3231;
                default:
                    return 0;
            }
        }

        private static FightActor SelectWoundedAlly(AdventurerContext ctx)
        {
            var allies = (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Concat(ctx?.Fighter != null ? new FightActor[] { ctx.Fighter } : new FightActor[0]);
            return allies
                .Where(entry => entry != null
                    && entry.IsAlive()
                    && !entry.IsSummoned()
                    && entry.MaxLifePoints > 0)
                .Where(entry => entry.MaxLifePoints - entry.LifePoints
                    >= Math.Max(120, entry.MaxLifePoints / 10))
                .OrderByDescending(entry => entry.MaxLifePoints - entry.LifePoints)
                .ThenBy(entry => entry.LifePoints / (double)entry.MaxLifePoints)
                .ThenBy(entry => entry.Id)
                .FirstOrDefault();
        }

        private static bool BlocksAllyPath(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Allies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return ctx.Allies.Any(ally => ally != null
                && ally != ctx.Fighter
                && ally.IsAlive()
                && ally.Cell != null
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static int DistanceToNearestAlly(AdventurerContext ctx, MapPoint point)
        {
            if (ctx == null || point == null)
                return 999;

            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Concat(ctx.Fighter != null ? new FightActor[] { ctx.Fighter } : new FightActor[0])
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Select(ally => (int)point.ManhattanDistanceTo(ally.Position.Point))
                .DefaultIfEmpty(999)
                .Min();
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return 999;

            var point = new MapPoint(cell);
            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(999)
                .Min();
        }

        private static string BuildBoardSignature(AdventurerContext ctx, FightActor target)
        {
            var turrets = ctx?.Fighter?.Summons?
                .OfType<SummonedTurret>()
                .Where(entry => entry != null && entry.IsAlive() && entry.Cell != null)
                .OrderBy(entry => entry.Id)
                .Select(entry => string.Format(
                    "{0}@{1}:e{2}:hp{3}",
                    entry.Id,
                    entry.Cell.Id,
                    SteamerTurretSnapshot.Snapshot.GetEvolutionLevel(entry),
                    entry.LifePoints))
                .ToArray() ?? new string[0];
            return string.Format(
                "self={0}@{1}:ap{2};target={3}@{4}:hp{5};turrets={6}",
                ctx?.Fighter?.Id ?? 0,
                ctx?.Fighter?.Cell?.Id ?? (short)-1,
                ctx?.Fighter?.AP ?? 0,
                target?.Id ?? 0,
                target?.Cell?.Id ?? (short)-1,
                target?.LifePoints ?? 0,
                string.Join(",", turrets));
        }

        private static bool Matches(
            SteamerTacticalOption option,
            SteamerTacticalEvaluation evaluation)
        {
            return option != null
                && evaluation != null
                && option.Kind == evaluation.Kind
                && option.SpellId == evaluation.SpellId
                && option.CastCellId == evaluation.CastCellId
                && option.TurretId == evaluation.TurretId;
        }

        private static int GetPlanApCost(
            AdventurerActions actions,
            AdventurerCastPlan plan,
            FightActor target)
        {
            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                target,
                "advisor: steamer projected follow-up");
            return Math.Max(0, candidate.ApCost);
        }

        private static int GuaranteedEffectValue(EffectBase effect)
        {
            var dice = effect as EffectDice;
            if (dice != null)
                return Math.Max(0, dice.Min);

            var integer = effect as EffectInteger;
            return Math.Max(0, integer?.Value ?? 0);
        }

        private static void FillTargetFacts(AdventurerCandidate candidate, FightActor target)
        {
            if (candidate == null || target == null)
                return;

            candidate.TargetId = target.Id;
            candidate.TargetLifePoints = target.LifePoints;
            candidate.TargetMaxLifePoints = target.MaxLifePoints;
        }

        private static int ToIntId(FightActor actor)
        {
            return actor == null ? 0 : Convert.ToInt32(actor.Id);
        }

        private sealed class SteamerRuntimeDecision
        {
            public string BoardSignature { get; set; }

            public SteamerTacticalEvaluation Evaluation { get; set; }

            public List<SteamerRuntimeOption> Options { get; set; }
        }

        private sealed class SteamerRuntimeOption
        {
            public SteamerRuntimeOption(
                SteamerTacticalOption option,
                AdventurerCandidate candidate)
            {
                Option = option;
                Candidate = candidate;
            }

            public SteamerTacticalOption Option { get; }

            public AdventurerCandidate Candidate { get; }
        }

        private sealed class HarpoonProfile
        {
            public List<HarpoonSpellProjection> Spells { get; } = new List<HarpoonSpellProjection>();
        }

        private sealed class HarpoonSpellProjection
        {
            public int SpellId { get; set; }

            public int Range { get; set; }

            public Dictionary<int, double> DamageByEnemy { get; }
                = new Dictionary<int, double>();
        }

        private sealed class HarpoonPressure
        {
            public int SpellId { get; set; }

            public double Value { get; set; }
        }

        private sealed class TacticalProjection
        {
            public static readonly TacticalProjection None = new TacticalProjection();

            public int Enemies { get; set; }

            public bool Kills { get; set; }

            public double Value { get; set; }

            public bool IsDecisive
            {
                get { return Kills || Enemies >= 2 || Value >= DecisiveZoneDamage; }
            }
        }
    }
}
