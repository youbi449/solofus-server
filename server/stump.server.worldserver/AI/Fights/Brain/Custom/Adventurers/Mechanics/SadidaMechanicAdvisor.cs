using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SadidaMechanicAdvisor : IBreedMechanicAdvisor
    {
        private const int MonteeDeSeve = 13563;
        private const int NaturalGift = 13532;
        private const int Folle = 13564;
        private const int LeafyTree = 13560;
        private static readonly int[] TreeSummonSpells = { 13519, 13560 };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Sadida;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            if (TryUseAirMechanic(ctx, actions))
                return true;

            if (TryPrepareAirLeafyTree(ctx, actions))
                return true;

            if (TryPrepareFireTree(ctx, actions))
                return true;

            if (TryUseFirePuissanceSylvestre(ctx, actions))
                return true;

            if (TryUseFireTremblement(ctx, actions))
                return true;

            if (TryPrepareTreeAnchorForInfectionDoll(ctx, actions))
                return true;

            // Non-tree routes need a Folle before direct damage, otherwise the
            // direct-damage branch makes the infection/summon branch unreachable.
            if (!SadidaTacticalEvaluator.ShouldDeferFolleForFireTremblement(
                    ctx.DominantElement,
                    HasOwnedTree(ctx),
                    SadidaTremblementRuntimeAdapter.CountExistingTremblementHits(ctx))
                && TryPrepareInfectionDoll(ctx, actions))
            {
                return true;
            }

            // Direct hits fill leftover AP after the Fire tree engine.
            // Poison must not skip Arbre + Tremblement on a pack.
            if (actions.HasCurrentCellDirectDamage()
                && actions.TryCastFirstLegalDamage(
                    "advisor: sadida reason=direct_damage_before_summon"))
            {
                ctx.Refresh();
                return true;
            }

            if (TryWaterSustain(ctx, actions))
                return true;

            if (TryPrepareInfectionDoll(ctx, actions))
                return true;

            if (TryUseFireTreeForHealing(ctx, actions))
                return true;

            return false;
        }

        private static bool TryUseAirMechanic(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Air)
                return false;

            var options = new List<SadidaAirRuntimeOption>();
            if (actions.IsSpellKnown(
                    SadidaAirMechanicRuntimeAdapter.SecousseSpellId))
            {
                var target = SadidaAirMechanicRuntimeAdapter
                    .SelectSecousseContractTarget(ctx);
                var plan = target != null
                    ? actions.FindCastPlanOnCell(
                        SadidaAirMechanicRuntimeAdapter.SecousseSpellId,
                        ctx.Fighter.Cell)
                    : null;
                if (plan != null && plan.MovementCost == 0)
                {
                    AddAirRuntimeOption(
                        ctx,
                        actions,
                        options,
                        plan,
                        target,
                        "advisor: sadida Air reason=secousse_from_ready_leafy_tree");
                }
            }

            if (actions.IsSpellKnown(
                    SadidaAirMechanicRuntimeAdapter.InoculationSpellId))
            {
                foreach (var target in SadidaAirMechanicRuntimeAdapter
                    .OrderInoculationTargets(ctx))
                {
                    var plan = actions.FindCastPlan(
                        SadidaAirMechanicRuntimeAdapter.InoculationSpellId,
                        target);
                    if (plan == null)
                        continue;

                    AddAirRuntimeOption(
                        ctx,
                        actions,
                        options,
                        plan,
                        target,
                        target is SummonedMonster
                            ? "advisor: sadida Air reason=inoculation_from_ready_leafy_tree"
                            : "advisor: sadida Air reason=inoculation_from_state263_enemy");
                }
            }

            var bestSimpleTurnValue = EstimateBestSimpleTurnValue(ctx, actions);
            foreach (var option in options
                .Where(option => option.Decision.ProjectedDamage
                    >= bestSimpleTurnValue)
                .OrderByDescending(option => option.Decision.ProjectedDamage
                    - option.Candidate.MovementCost * 2d)
                .ThenBy(option => option.Decision.Kind
                    == SadidaAirMechanicKind.InoculationOnLeafyTree ? 1 : 0)
                .ThenBy(option => option.Candidate.SpellId)
                .ThenBy(option => option.Candidate.Target?.Id ?? 0))
            {
                if (!actions.Execute(option.Candidate))
                    continue;

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static void AddAirRuntimeOption(
            AdventurerContext ctx,
            AdventurerActions actions,
            ICollection<SadidaAirRuntimeOption> options,
            AdventurerCastPlan plan,
            FightActor target,
            string reason)
        {
            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                target,
                reason,
                isDamage: true);
            var decision = SadidaAirMechanicRuntimeAdapter.EvaluateCandidate(
                ctx,
                candidate);
            if (!SadidaAirMechanicCandidateAdapter.TryApply(
                    candidate,
                    decision))
            {
                return;
            }

            candidate.AreaDamageEnemyCount = Math.Max(
                1,
                candidate.SpellId
                    == SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                    ? SadidaAirMechanicRuntimeAdapter.CountSecousseDistinctEnemies(ctx)
                    : SadidaAirMechanicRuntimeAdapter.CountEnemiesInTriggeredZone(
                        ctx,
                        target?.Cell));
            options.Add(new SadidaAirRuntimeOption(candidate, decision));
        }

        private static bool TryPrepareAirLeafyTree(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Air
                || !actions.IsSpellKnown(LeafyTree)
                || !ctx.Fighter.CanSummon())
            {
                return false;
            }

            var knownFacts = actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null)
                .ToArray();
            var treeFacts = knownFacts.FirstOrDefault(facts =>
                facts.SpellId == LeafyTree);
            if (treeFacts == null)
                return false;

            var followUps = knownFacts
                .Where(facts => facts.SpellId
                        == SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                    || facts.SpellId
                        == SadidaAirMechanicRuntimeAdapter.InoculationSpellId)
                .ToArray();
            if (followUps.Length == 0)
                return false;

            var bestSimpleTurnValue = EstimateBestSimpleTurnValue(ctx, actions);
            var origin = ctx.Fighter.Position.Point;
            var choices = new List<SadidaAirTreeChoice>();
            var candidateCells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !BlocksAlly(ctx, cell))
                .Select(cell => new
                {
                    Cell = cell,
                    HitCount = SadidaAirMechanicRuntimeAdapter
                        .CountEnemiesInTriggeredZone(ctx, cell),
                    Distance = (int)origin.ManhattanDistanceTo(
                        new MapPoint(cell))
                })
                .Where(entry => entry.HitCount > 0)
                .OrderByDescending(entry => entry.HitCount)
                .ThenBy(entry => entry.Distance)
                .ThenBy(entry => entry.Cell.Id)
                .Take(24)
                .ToArray();
            foreach (var entry in candidateCells)
            {
                var cell = entry.Cell;
                var plan = actions.FindCastPlanOnCell(LeafyTree, cell);
                if (plan == null)
                    continue;

                var hitCount = entry.HitCount;
                var followUp = followUps
                    .Where(facts => CanCastAirFollowUpAfterTreeSetup(
                        ctx,
                        actions,
                        plan,
                        cell,
                        facts))
                    .Select(facts => new
                    {
                        Facts = facts,
                        TriggeredSpellId = facts.SpellId
                            == SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                                ? SadidaAirMechanicRuntimeAdapter.SecousseTriggeredSpellId
                                : SadidaAirMechanicRuntimeAdapter.InoculationTriggeredSpellId
                    })
                    .Select(followUpEntry => new
                    {
                        followUpEntry.Facts,
                        Damage = SadidaAirMechanicRuntimeAdapter
                            .EstimateTriggeredDamageAtCell(
                                ctx,
                                followUpEntry.TriggeredSpellId,
                                cell)
                    })
                    .OrderByDescending(followUpEntry => followUpEntry.Damage)
                    .ThenBy(followUpEntry => followUpEntry.Facts.SpellId)
                    .FirstOrDefault();
                if (followUp == null)
                    continue;

                var setupAp = (int)treeFacts.Spell.CurrentSpellLevel.ApCost;
                var followUpAp = (int)followUp.Facts.Spell.CurrentSpellLevel.ApCost;
                var decision = SadidaTacticalEvaluator.EvaluateAirMechanic(
                    new SadidaAirMechanicSnapshot
                    {
                        SpellId = LeafyTree,
                        IsAirRoute = true,
                        SpellKnown = true,
                        SpellCastable = true,
                        HasFreeLeafyTreeCell = true,
                        AvailableAp = ctx.Fighter.AP,
                        SetupApCost = setupAp,
                        FollowUpApCost = followUpAp,
                        TriggeredEnemyHitCount = hitCount,
                        ProjectedFollowUpValue = followUp.Damage,
                        BestSimpleTurnValue = bestSimpleTurnValue
                    });
                if (!decision.Accepted)
                    continue;

                choices.Add(new SadidaAirTreeChoice(
                    plan,
                    decision,
                    followUp.Facts.SpellId,
                    setupAp,
                    followUpAp,
                    followUp.Damage,
                    entry.Distance));
            }

            foreach (var choice in choices
                .OrderByDescending(entry => entry.ProjectedFollowUpValue)
                .ThenBy(entry => entry.Plan.MovementCost)
                .ThenBy(entry => entry.DistanceFromCaster)
                .ThenBy(entry => entry.Plan.CastCell.Id))
            {
                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    choice.Plan,
                    null,
                    "advisor: sadida Air reason=leafy_tree_for_concrete_trigger");
                candidate.ExpectedPayoff = choice.ProjectedFollowUpValue;
                candidate.FollowUpScore = choice.ProjectedFollowUpValue;
                candidate.PlannedSetupSpellId = LeafyTree;
                candidate.PlannedFollowUpSpellId = choice.FollowUpSpellId;
                candidate.PlannedSetupApCost = choice.SetupApCost;
                candidate.PlannedFollowUpApCost = choice.FollowUpApCost;
                candidate.AllowLowPayoffMove = true;
                candidate.MechanicPayoffScore = Math.Max(
                    1d,
                    choice.ProjectedFollowUpValue - bestSimpleTurnValue);
                candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                SadidaAirMechanicCandidateAdapter.TryApply(
                    candidate,
                    choice.Decision);

                if (!actions.Execute(candidate))
                    continue;

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool CanCastAirFollowUpAfterTreeSetup(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCastPlan setupPlan,
            Cell treeCell,
            AdventurerSpellFacts followUp)
        {
            var level = followUp?.Spell?.CurrentSpellLevel;
            var history = ctx?.Fighter?.SpellHistory;
            var sourceCell = setupPlan?.MoveCell ?? ctx?.Fighter?.Cell;
            if (level == null
                || history == null
                || !history.CanCastSpell(level)
                || sourceCell == null
                || treeCell == null)
            {
                return false;
            }

            var targetCell = followUp.SpellId
                    == SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                ? sourceCell
                : treeCell;
            return actions.CanCastOnCellFromCell(
                followUp.SpellId,
                sourceCell,
                targetCell);
        }

        private static double EstimateBestSimpleTurnValue(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return 0d;

            var best = 0d;
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null
                    && facts.Semantic != null
                    && facts.SpellId != LeafyTree
                    && facts.SpellId
                        != SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                    && facts.SpellId
                        != SadidaAirMechanicRuntimeAdapter.InoculationSpellId))
            {
                var isAirDamage = facts.Semantic.Damages.Any(damage =>
                    damage != null
                    && damage.AverageValue > 0
                    && damage.Element == ElementType.Air);
                foreach (var enemy in LivingEnemies(ctx))
                {
                    var damage = AdventurerDamageEstimator.Estimate(
                        facts.Semantic,
                        ctx.Fighter,
                        enemy);
                    if (!isAirDamage && damage < enemy.LifePoints)
                        continue;

                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan == null)
                        continue;

                    var apCost = (int)facts.Spell.CurrentSpellLevel.ApCost;
                    if (apCost <= 0 || apCost > ctx.Fighter.AP)
                        continue;

                    var castCount = ctx.Fighter.AP / apCost;
                    var maxPerTurn = (int)facts.Spell.CurrentSpellLevel.MaxCastPerTurn;
                    if (maxPerTurn > 0)
                        castCount = Math.Min(castCount, maxPerTurn);
                    var maxPerTarget = (int)facts.Spell.CurrentSpellLevel.MaxCastPerTarget;
                    if (maxPerTarget > 0)
                        castCount = Math.Min(castCount, maxPerTarget);

                    best = Math.Max(
                        best,
                        Math.Min(enemy.LifePoints, damage * Math.Max(1, castCount))
                            - plan.MovementCost * 2d);
                }
            }

            return Math.Max(0d, best);
        }

        private static bool TryPrepareInfectionDoll(AdventurerContext ctx, AdventurerActions actions)
        {
            var enemies = LivingEnemies(ctx);
            if (enemies.Length < 2
                || HasOwnedFolle(ctx)
                || !actions.IsSpellKnown(Folle))
                return false;

            var tree = OwnedTrees(ctx).OrderBy(summon => summon.Id).FirstOrDefault();
            if (tree == null
                || !AdventurerMechanicExecution.TryExecuteSpell(
                    actions,
                    Folle,
                    tree,
                    "advisor: sadida reason=folle_before_infection_combo"))
                return false;

            ctx.Refresh();
            return true;
        }

        private static bool TryPrepareTreeAnchorForInfectionDoll(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (LivingEnemies(ctx).Length < 2
                || HasOwnedFolle(ctx)
                || HasOwnedTree(ctx)
                || !actions.IsSpellKnown(Folle)
                || !ctx.Fighter.CanSummon())
                return false;

            var enemies = LivingEnemies(ctx);
            var origin = ctx.Fighter.Position.Point;
            var cells = SadidaTremblementRuntimeAdapter.OrderTremblementTreeCells(ctx)
                .Concat(ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && ctx.Fighter.Fight.IsCellFree(cell)
                        && !BlocksAlly(ctx, cell)))
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .OrderBy(cell => DistanceToNearestEnemy(enemies, cell))
                .ThenByDescending(cell => AdventurerSightlineAdvisor.ScorePlacement(
                    ctx,
                    cell,
                    AdventurerSightlinePlacementKind.PlacedActor))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .ToArray();

            foreach (var spellId in TreeSummonSpells.Where(actions.IsSpellKnown))
            foreach (var cell in cells)
            {
                var plan = actions.FindCastPlanOnCell(spellId, cell);
                if (plan == null)
                    continue;

                var treeSpell = ctx.Fighter.GetSpell(spellId);
                var folleSpell = ctx.Fighter.GetSpell(Folle);
                var treeAp = treeSpell?.CurrentSpellLevel != null
                    ? (int)treeSpell.CurrentSpellLevel.ApCost
                    : 0;
                var folleAp = folleSpell?.CurrentSpellLevel != null
                    ? (int)folleSpell.CurrentSpellLevel.ApCost
                    : 0;
                if (treeAp <= 0 || folleAp <= 0 || ctx.Fighter.AP < treeAp + folleAp)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    null,
                    "advisor: sadida reason=tree_anchor_before_folle");
                candidate.IsSummon = true;
                candidate.IsSetup = true;
                candidate.AllowLowPayoffMove = true;
                candidate.RequiresImmediateReplan = true;
                candidate.PlannedSetupSpellId = spellId;
                candidate.PlannedSetupApCost = treeAp;
                candidate.PlannedFollowUpSpellId = Folle;
                candidate.PlannedFollowUpApCost = folleAp;
                candidate.FollowUpScore = 90d;
                candidate.ExpectedPayoff = 90d;
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = 90d;
                candidate.MechanicPayoffReason =
                    "tree enables the live visible-tree Folle transformation";
                candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
                if (!actions.Execute(candidate))
                    continue;

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryUseFireTreeForHealing(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Fire
                || !actions.IsSpellKnown(NaturalGift)
                || ctx.Fighter.MaxLifePoints <= 0
                || ctx.Fighter.MaxLifePoints - ctx.Fighter.LifePoints < ctx.Fighter.MaxLifePoints / 5)
                return false;

            var tree = OwnedTrees(ctx).OrderBy(summon => summon.Id).FirstOrDefault();
            if (tree == null || !AdventurerMechanicExecution.TryExecuteSpell(
                actions,
                NaturalGift,
                tree,
                "advisor: sadida fire reason=consume_tree_for_heal"))
                return false;

            ctx.Refresh();
            return true;
        }

        private static bool TryWaterSustain(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Water
                || !actions.IsSpellKnown(MonteeDeSeve)
                || ctx.Fighter.MaxLifePoints <= 0
                || ctx.Fighter.MaxLifePoints - ctx.Fighter.LifePoints < Math.Max(200, ctx.Fighter.MaxLifePoints / 10))
                return false;

            foreach (var enemy in LivingEnemies(ctx)
                .OrderBy(target => ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point))
                .ThenBy(target => target.Id))
            {
                if (!AdventurerMechanicExecution.TryExecuteSpell(actions, MonteeDeSeve, enemy,
                    "advisor: sadida water reason=self_sustain montee_de_seve", isDamage: true))
                    continue;

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryUseFireTremblement(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Fire
                || !actions.IsSpellKnown(
                    SadidaTremblementCandidateAdapter.TremblementSpellId))
            {
                return false;
            }

            var plan = actions.FindCastPlan(
                    SadidaTremblementCandidateAdapter.TremblementSpellId,
                    ctx.Fighter)
                ?? actions.FindCastPlanOnCell(
                    SadidaTremblementCandidateAdapter.TremblementSpellId,
                    ctx.Fighter.Cell);
            if (plan == null)
                return false;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                ctx.Fighter,
                "advisor: sadida fire reason=tremblement_all_tree_c3",
                isDamage: true);
            var decision = SadidaTremblementRuntimeAdapter.EvaluateCandidate(
                ctx,
                candidate);
            if (!SadidaTremblementCandidateAdapter.TryApply(candidate, decision))
                return false;

            candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
            candidate.AllowLowPayoffMove = true;

            if (!actions.Execute(candidate))
                return false;

            ctx.Refresh();
            return true;
        }

        private static bool TryPrepareFireTree(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx.DominantElement != AdventurerElement.Fire
                || ctx.Fighter == null
                || !ctx.Fighter.CanSummon())
            {
                return false;
            }

            var knowsBasicTree = actions.IsSpellKnown(13519);
            foreach (var spellId in TreeSummonSpells.Where(actions.IsSpellKnown))
            foreach (var cell in SadidaTremblementRuntimeAdapter.OrderTremblementTreeCells(ctx))
            {
                var newlyCovered = SadidaTremblementRuntimeAdapter
                    .CountNewlyCoveredEnemies(ctx, cell);
                if (!SadidaTacticalEvaluator.ShouldOfferFireTree(
                    spellId,
                    knowsBasicTree,
                    true,
                    newlyCovered))
                {
                    continue;
                }

                var plan = actions.FindCastPlanOnCell(spellId, cell);
                if (plan == null)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    null,
                    "advisor: sadida fire reason=tree_c3_cover");
                candidate.IsSetup = true;
                candidate.AllowLowPayoffMove = true;
                candidate.ExpectedPayoff = newlyCovered * 35d;
                candidate.FollowUpScore = newlyCovered * 35d;
                candidate.PlannedSetupSpellId = spellId;
                candidate.PlannedFollowUpSpellId =
                    SadidaTremblementCandidateAdapter.TremblementSpellId;
                candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                if (!actions.Execute(candidate))
                    continue;

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryUseFirePuissanceSylvestre(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            const int puissanceSylvestre = 13530;
            if (ctx.DominantElement != AdventurerElement.Fire
                || !actions.IsSpellKnown(puissanceSylvestre))
            {
                return false;
            }

            var tree = OwnedTrees(ctx).OrderBy(summon => summon.Id).FirstOrDefault();
            if (tree == null)
                return false;

            if (SadidaTremblementRuntimeAdapter.CountExistingTremblementHits(ctx) > 0
                && actions.IsSpellKnown(
                    SadidaTremblementCandidateAdapter.TremblementSpellId))
            {
                var puissance = ctx.Fighter.GetSpell(puissanceSylvestre);
                var tremblement = ctx.Fighter.GetSpell(
                    SadidaTremblementCandidateAdapter.TremblementSpellId);
                var puissanceAp = puissance?.CurrentSpellLevel != null
                    ? (int)puissance.CurrentSpellLevel.ApCost
                    : 2;
                var tremblementAp = tremblement?.CurrentSpellLevel != null
                    ? (int)tremblement.CurrentSpellLevel.ApCost
                    : 3;
                var canCastTremblement = tremblement?.CurrentSpellLevel != null
                    && ctx.Fighter.SpellHistory != null
                    && ctx.Fighter.SpellHistory.CanCastSpell(
                        tremblement.CurrentSpellLevel);
                if (canCastTremblement
                    && ctx.Fighter.AP < puissanceAp + tremblementAp)
                {
                    return false;
                }
            }

            if (!AdventurerMechanicExecution.TryExecuteSpell(
                actions,
                puissanceSylvestre,
                tree,
                "advisor: sadida fire reason=puissance_on_tree"))
            {
                return false;
            }

            ctx.Refresh();
            return true;
        }

        private static FightActor[] LivingEnemies(AdventurerContext ctx) =>
            (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToArray();

        private static bool HasOwnedTree(AdventurerContext ctx) => OwnedTrees(ctx).Any();

        private static bool HasOwnedFolle(AdventurerContext ctx) =>
            ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons.OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Summoner == ctx.Fighter
                        && summon.Monster != null
                        && SadidaSummonIdentity.IsFolleMonsterId(summon.Monster.MonsterId));

        private static System.Collections.Generic.IEnumerable<SummonedMonster> OwnedTrees(AdventurerContext ctx) =>
            (ctx.Fighter.Summons ?? Enumerable.Empty<FightActor>()).OfType<SummonedMonster>()
                .Where(summon => summon != null && summon.IsAlive() && summon.Monster != null
                    && summon.Summoner == ctx.Fighter
                    && SadidaSummonIdentity.IsTree(summon));

        private static bool BlocksAlly(AdventurerContext ctx, Cell cell)
        {
            var point = new MapPoint(cell);
            return (ctx.Allies ?? Enumerable.Empty<FightActor>()).Any(ally => ally != null
                && ally.IsAlive() && ally.Id != ctx.Fighter.Id && ally.Cell != null
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static int DistanceToNearestEnemy(FightActor[] enemies, Cell cell)
        {
            if (enemies.Length == 0)
                return 8;
            var point = new MapPoint(cell);
            return enemies.Min(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point));
        }

        private sealed class SadidaAirRuntimeOption
        {
            public SadidaAirRuntimeOption(
                AdventurerCandidate candidate,
                SadidaAirMechanicDecision decision)
            {
                Candidate = candidate;
                Decision = decision;
            }

            public AdventurerCandidate Candidate { get; }

            public SadidaAirMechanicDecision Decision { get; }
        }

        private sealed class SadidaAirTreeChoice
        {
            public SadidaAirTreeChoice(
                AdventurerCastPlan plan,
                SadidaAirMechanicDecision decision,
                int followUpSpellId,
                int setupApCost,
                int followUpApCost,
                double projectedFollowUpValue,
                int distanceFromCaster)
            {
                Plan = plan;
                Decision = decision;
                FollowUpSpellId = followUpSpellId;
                SetupApCost = setupApCost;
                FollowUpApCost = followUpApCost;
                ProjectedFollowUpValue = projectedFollowUpValue;
                DistanceFromCaster = distanceFromCaster;
            }

            public AdventurerCastPlan Plan { get; }

            public SadidaAirMechanicDecision Decision { get; }

            public int FollowUpSpellId { get; }

            public int SetupApCost { get; }

            public int FollowUpApCost { get; }

            public double ProjectedFollowUpValue { get; }

            public int DistanceFromCaster { get; }
        }
    }

    public static class SadidaAirMechanicRuntimeAdapter
    {
        public const int ReadyLeafyTreeState = 256;
        public const int InoculationState = 263;
        public const int SecousseSpellId = 13559;
        public const int InoculationSpellId = 13569;
        public const int SecousseTriggeredSpellId = 29641;
        public const int InoculationTriggeredSpellId = 13569;
        public const int TriggerRadius = 2;

        public static SadidaAirMechanicDecision EvaluateCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var readyTrees = GetReadyLeafyTrees(ctx);
            var snapshot = new SadidaAirMechanicSnapshot
            {
                SpellId = candidate?.SpellId ?? 0,
                IsAirRoute = ctx?.DominantElement == AdventurerElement.Air,
                CastFromCurrentCell = candidate?.CastCell != null
                    && ctx?.Fighter?.Cell != null
                    && candidate.CastCell.Id == ctx.Fighter.Cell.Id,
                ReadyLeafyTreeCount = readyTrees.Length
            };

            if (candidate?.SpellId == SecousseSpellId)
            {
                snapshot.TriggeredEnemyHitCount = CountSecousseEnemyHits(
                    ctx,
                    readyTrees);
                snapshot.ProjectedTriggeredDamage = EstimateSecousseDamage(
                    ctx,
                    readyTrees);
            }
            else if (candidate?.SpellId == InoculationSpellId)
            {
                snapshot.TargetIsReadyLeafyTree = IsOwnedReadyLeafyTree(
                    ctx,
                    candidate.Target);
                snapshot.TargetIsInfectedEnemy = IsInoculatedEnemy(
                    ctx,
                    candidate.Target);
                snapshot.TargetIsEnemy = LivingEnemies(ctx).Any(enemy =>
                    candidate.Target != null && enemy.Id == candidate.Target.Id);

                if (snapshot.TargetIsReadyLeafyTree || snapshot.TargetIsInfectedEnemy)
                {
                    snapshot.TriggeredEnemyHitCount = CountEnemiesInTriggeredZone(
                        ctx,
                        candidate.Target?.Cell);
                    snapshot.ProjectedTriggeredDamage = EstimateTriggeredDamageAtCell(
                        ctx,
                        InoculationTriggeredSpellId,
                        candidate.Target?.Cell);
                }
                else if (snapshot.TargetIsEnemy)
                {
                    var semantic = candidate.Semantic ?? GetTriggeredSemantic(InoculationSpellId);
                    snapshot.TriggeredEnemyHitCount = 1;
                    snapshot.ProjectedTriggeredDamage = semantic == null
                        ? 0
                        : Math.Max(0, AdventurerDamageEstimator.Estimate(
                            semantic,
                            ctx?.Fighter,
                            candidate.Target));
                }
            }

            return SadidaTacticalEvaluator.EvaluateAirMechanic(snapshot);
        }

        public static SummonedMonster[] GetReadyLeafyTrees(
            AdventurerContext ctx)
        {
            return (ctx?.Fighter?.Summons ?? Enumerable.Empty<FightActor>())
                .OfType<SummonedMonster>()
                .Where(tree => IsOwnedReadyLeafyTree(ctx, tree))
                .OrderBy(tree => tree.Id)
                .ToArray();
        }

        public static bool IsOwnedReadyLeafyTree(
            AdventurerContext ctx,
            FightActor actor)
        {
            var tree = actor as SummonedMonster;
            return tree != null
                && tree.IsAlive()
                && tree.Cell != null
                && ctx?.Fighter != null
                && tree.Summoner == ctx.Fighter
                && SadidaSummonIdentity.IsTree(tree)
                && tree.HasState(ReadyLeafyTreeState);
        }

        public static bool IsInoculatedEnemy(
            AdventurerContext ctx,
            FightActor actor)
        {
            return actor != null
                && actor.IsAlive()
                && actor.Cell != null
                && actor.HasState(InoculationState)
                && LivingEnemies(ctx).Any(enemy => enemy.Id == actor.Id);
        }

        public static FightActor[] OrderInoculationTargets(
            AdventurerContext ctx)
        {
            var enemies = LivingEnemies(ctx)
                .OrderByDescending(enemy => enemy.HasState(InoculationState))
                .ThenBy(enemy => enemy.Id);
            var readyTrees = GetReadyLeafyTrees(ctx)
                .Where(tree => CountEnemiesInTriggeredZone(ctx, tree.Cell) > 0);

            return enemies
                .Cast<FightActor>()
                .Concat(readyTrees)
                .ToArray();
        }

        public static FightActor SelectSecousseContractTarget(
            AdventurerContext ctx)
        {
            var readyTrees = GetReadyLeafyTrees(ctx);
            return LivingEnemies(ctx)
                .Where(enemy => readyTrees.Any(tree => IsInTriggeredZone(
                    tree.Cell,
                    enemy.Cell)))
                .OrderByDescending(enemy => readyTrees.Count(tree =>
                    IsInTriggeredZone(tree.Cell, enemy.Cell))
                    * EstimateTriggeredDamage(ctx, SecousseTriggeredSpellId, enemy))
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();
        }

        public static int CountEnemiesInTriggeredZone(
            AdventurerContext ctx,
            Cell center)
        {
            return center == null
                ? 0
                : LivingEnemies(ctx).Count(enemy => IsInTriggeredZone(
                    center,
                    enemy.Cell));
        }

        public static int CountSecousseDistinctEnemies(
            AdventurerContext ctx)
        {
            var readyTrees = GetReadyLeafyTrees(ctx);
            return LivingEnemies(ctx).Count(enemy => readyTrees.Any(tree =>
                IsInTriggeredZone(tree.Cell, enemy.Cell)));
        }

        public static int EstimateTriggeredDamageAtCell(
            AdventurerContext ctx,
            int triggeredSpellId,
            Cell center)
        {
            if (center == null)
                return 0;

            return LivingEnemies(ctx)
                .Where(enemy => IsInTriggeredZone(center, enemy.Cell))
                .Sum(enemy => EstimateTriggeredDamage(
                    ctx,
                    triggeredSpellId,
                    enemy));
        }

        public static SpellSemantic GetTriggeredSemantic(int spellId)
        {
            try
            {
                return SpellSemanticCache.Get(new Spell(spellId, 1));
            }
            catch
            {
                return null;
            }
        }

        private static int CountSecousseEnemyHits(
            AdventurerContext ctx,
            SummonedMonster[] readyTrees)
        {
            return readyTrees.Sum(tree => LivingEnemies(ctx)
                .Count(enemy => IsInTriggeredZone(tree.Cell, enemy.Cell)));
        }

        private static int EstimateSecousseDamage(
            AdventurerContext ctx,
            SummonedMonster[] readyTrees)
        {
            return readyTrees.Sum(tree => EstimateTriggeredDamageAtCell(
                ctx,
                SecousseTriggeredSpellId,
                tree.Cell));
        }

        private static int EstimateTriggeredDamage(
            AdventurerContext ctx,
            int triggeredSpellId,
            FightActor enemy)
        {
            var semantic = GetTriggeredSemantic(triggeredSpellId);
            return semantic == null
                ? 0
                : Math.Max(0, AdventurerDamageEstimator.Estimate(
                    semantic,
                    ctx?.Fighter,
                    enemy));
        }

        private static bool IsInTriggeredZone(Cell center, Cell target)
        {
            return center != null
                && target != null
                && new MapPoint(center).ManhattanDistanceTo(
                    new MapPoint(target)) <= TriggerRadius;
        }

        private static FightActor[] LivingEnemies(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null)
                .ToArray();
        }
    }

    public static class SadidaTremblementRuntimeAdapter
    {
        public const int TremblementTriggeredSpellId = 13514;
        public static SadidaTremblementDecision EvaluateCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var trees = GetOwnedTrees(ctx);
            var hitCount = trees.Sum(tree => CountEnemiesInTremblementPulse(
                ctx,
                tree.Cell));
            var projectedDamage = trees.Sum(tree => EstimateTriggeredDamageAtCell(
                ctx,
                tree.Cell));
            if (projectedDamage <= 0 && hitCount > 0)
                projectedDamage = hitCount * 21;

            return SadidaTacticalEvaluator.EvaluateTremblement(
                new SadidaTremblementSnapshot
                {
                    IsFireRoute = ctx?.DominantElement == AdventurerElement.Fire,
                    TreeCount = trees.Length,
                    TriggeredEnemyHitCount = hitCount,
                    ProjectedTriggeredDamage = projectedDamage
                });
        }

        public static int CountExistingTremblementHits(AdventurerContext ctx)
        {
            return GetOwnedTrees(ctx).Sum(tree => CountEnemiesInTremblementPulse(
                ctx,
                tree.Cell));
        }

        public static int CountEnemiesInTremblementPulse(
            AdventurerContext ctx,
            Cell center)
        {
            if (center == null)
                return 0;

            var tree = new MapPoint(center);
            return LivingEnemies(ctx).Count(enemy =>
                SadidaTacticalEvaluator.IsInTremblementPulse(
                    (int)tree.ManhattanDistanceTo(new MapPoint(enemy.Cell))));
        }

        public static int CountNewlyCoveredEnemies(
            AdventurerContext ctx,
            Cell center)
        {
            if (center == null)
                return 0;

            var alreadyCovered = GetEnemiesCoveredByOwnedTrees(ctx);
            var tree = new MapPoint(center);
            return LivingEnemies(ctx).Count(enemy =>
                !alreadyCovered.Contains(enemy.Id)
                && SadidaTacticalEvaluator.IsInTremblementPulse(
                    (int)tree.ManhattanDistanceTo(new MapPoint(enemy.Cell))));
        }

        public static Cell[] OrderTremblementTreeCells(
            AdventurerContext ctx,
            int take = 24)
        {
            if (ctx?.Fighter?.Fight?.Map == null)
                return new Cell[0];

            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !BlocksAlly(ctx, cell))
                .Select(cell => new
                {
                    Cell = cell,
                    NewHits = CountNewlyCoveredEnemies(ctx, cell),
                    HitCount = CountEnemiesInTremblementPulse(ctx, cell),
                    Distance = (int)origin.ManhattanDistanceTo(new MapPoint(cell))
                })
                .Where(entry => entry.NewHits > 0)
                .OrderByDescending(entry => entry.NewHits)
                .ThenByDescending(entry => entry.HitCount)
                .ThenBy(entry => entry.Distance)
                .ThenBy(entry => entry.Cell.Id)
                .Take(take)
                .Select(entry => entry.Cell)
                .ToArray();
        }

        private static HashSet<int> GetEnemiesCoveredByOwnedTrees(AdventurerContext ctx)
        {
            var covered = new HashSet<int>();
            foreach (var tree in GetOwnedTrees(ctx))
            foreach (var enemy in LivingEnemies(ctx))
            {
                if (SadidaTacticalEvaluator.IsInTremblementPulse(
                    (int)new MapPoint(tree.Cell).ManhattanDistanceTo(
                        new MapPoint(enemy.Cell))))
                {
                    covered.Add(enemy.Id);
                }
            }

            return covered;
        }

        private static SummonedMonster[] GetOwnedTrees(AdventurerContext ctx)
        {
            return (ctx?.Fighter?.Summons ?? Enumerable.Empty<FightActor>())
                .OfType<SummonedMonster>()
                .Where(tree => tree != null
                    && tree.IsAlive()
                    && tree.Cell != null
                    && ctx.Fighter != null
                    && tree.Summoner == ctx.Fighter
                    && SadidaSummonIdentity.IsTree(tree))
                .OrderBy(tree => tree.Id)
                .ToArray();
        }

        private static int EstimateTriggeredDamageAtCell(
            AdventurerContext ctx,
            Cell center)
        {
            if (center == null)
                return 0;

            var semantic = SadidaAirMechanicRuntimeAdapter.GetTriggeredSemantic(
                TremblementTriggeredSpellId);
            if (semantic == null)
                return 0;

            var tree = new MapPoint(center);
            return LivingEnemies(ctx)
                .Where(enemy => SadidaTacticalEvaluator.IsInTremblementPulse(
                    (int)tree.ManhattanDistanceTo(new MapPoint(enemy.Cell))))
                .Sum(enemy => Math.Max(
                    0,
                    AdventurerDamageEstimator.Estimate(
                        semantic,
                        ctx?.Fighter,
                        enemy)));
        }

        private static bool BlocksAlly(AdventurerContext ctx, Cell cell)
        {
            var point = new MapPoint(cell);
            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ctx.Fighter != null
                    && ally.Id != ctx.Fighter.Id
                    && ally.Cell != null
                    && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static FightActor[] LivingEnemies(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null)
                .ToArray();
        }
    }
}
