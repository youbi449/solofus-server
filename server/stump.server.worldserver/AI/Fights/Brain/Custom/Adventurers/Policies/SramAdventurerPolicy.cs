using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class SramAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int Invisibility = 12913;
        private const int Peur = 12908;
        private const int Double = 12915;
        // Truanderie (12902) is the base profile of the Chausse-trappe pair;
        // 12932 is the alternate variant, never learned by a companion, which
        // made the trap payoff branch below unreachable.
        private const int ChausseTrappe = 12902;
        private const int ChausseTrappeStackStateFirst = 3767;
        private const int ChausseTrappeStackStateLast = 3771;
        private const int ChausseTrappeBoostPerStack = 8;
        private const int MaxChausseTrappeStacks = 5;

        // Base-profile Air poison line only: Arsenic (12907) is the single
        // learnable 2.73 Sram spell carrying Effect_CastSpell_1160, the
        // delayed-damage payload. Toxines (12933) and Injection Toxique
        // (12940) are alternate-only and never learned.
        //
        // Fourberie (12905) used to sit in this list, but inspect-spell shows
        // it deals immediate Effect_DamageFire plus an intelligence steal and
        // has no delayed payload. Listing it here vetoed the only usable Fire
        // route entry ("sram poison is only for Air preparation"), which left
        // a Fire Sram spamming Sournoiserie alone for an entire fight.
        private static readonly int[] AirPoisons = { 12907 };

        public SramAdventurerPolicy()
            : base(PlayableBreedEnum.Sram, "Sram element trap policy", 3, 6, true, 8d, 24d, 3d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter?.Fight?.Map == null || semantic == null)
                return null;

            if (spellId == Peur)
                return SelectPeurTrapDestinations(ctx);

            if (semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                var evaluation = SramTacticalEvaluator.Evaluate(
                    new SramTacticalSnapshot
                    {
                        DominantElement = ctx.DominantElement
                    },
                    SramTacticalEvaluator.CreateProposal(semantic));
                var normalTargets = IsTrapAllowed(ctx, spellId)
                    ? SelectTrapCells(ctx, spellId, semantic)
                    : Enumerable.Empty<Cell>();
                var probeCandidates = evaluation.CandidateExposure
                    == SramCandidateExposure.OneRejectedProbe
                    ? OrderTrapProbeCandidates(ctx)
                    : Enumerable.Empty<Cell>();

                return SelectTrapCandidateCells(
                    evaluation,
                    normalTargets,
                    probeCandidates,
                    cell => IsFreeLegalTrapProbe(ctx, spellId, cell));
            }

            if (semantic.HasCapability(SpellCapability.CreatesDouble)
                || semantic.HasCapability(SpellCapability.SummonsCreature))
            {
                return IsDefensiveDouble(ctx) ? SelectDoubleCells(ctx) : Enumerable.Empty<Cell>();
            }

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (ctx == null || candidate == null)
                return false;

            var isTrap = candidate.Semantic != null
                && candidate.Semantic.HasCapability(SpellCapability.PlacesTrap);
            if (isTrap)
            {
                var trapEvaluation = SramTacticalEvaluator.Evaluate(
                    new SramTacticalSnapshot
                    {
                        DominantElement = ctx.DominantElement
                    },
                    SramTacticalEvaluator.CreateProposal(candidate.Semantic));
                if (!trapEvaluation.Accepted)
                {
                    reason = trapEvaluation.Reason;
                    return true;
                }
            }

            var phase = SramPhaseController.GetPhase(ctx);
            var isPreparationTool = IsPoisonSpell(candidate.SpellId)
                || isTrap;
            if (isPreparationTool
                && !CanUsePreparationTool(phase, IsInvisible(ctx)))
            {
                reason = phase == SramCombatPhase.Preparation
                    ? "sram starts invisibility before traps or poison"
                    : "sram direct phase does not use preparation tools";
                return true;
            }

            if (IsPoisonSpell(candidate.SpellId)
                && !IsPoisonAllowed(ctx.DominantElement, phase))
            {
                reason = "sram poison is only for Air preparation";
                return true;
            }

            if (isTrap
                && phase != SramCombatPhase.Preparation)
            {
                reason = "sram direct phase does not place traps";
                return true;
            }

            if (isTrap
                && !IsTrapAllowed(ctx, candidate.SpellId))
            {
                reason = "sram trap does not match dominant element";
                return true;
            }

            if (candidate.SpellId == Invisibility && phase != SramCombatPhase.Preparation)
            {
                reason = "sram phase does not request invisibility";
                return true;
            }

            if (IsDirectAttack(candidate)
                && !IsPoisonSpell(candidate.SpellId))
            {
                var elementDecision = SramTacticalEvaluator.Evaluate(
                    new SramTacticalSnapshot
                    {
                        DominantElement = ctx.DominantElement,
                        HasDominantDirectRoute = HasDominantDirectRoute(ctx)
                    },
                    SramTacticalEvaluator.CreateProposal(
                        candidate.Semantic,
                        IsLethal(candidate)));
                if (!elementDecision.Accepted)
                {
                    reason = elementDecision.Reason;
                    return true;
                }
            }

            if (candidate.SpellId == Peur && !IsUsefulPeur(ctx, candidate))
            {
                reason = "sram peur has no trap or escape payoff";
                return true;
            }

            if (candidate.SpellId == Double && !IsDefensiveDouble(ctx))
            {
                reason = "sram double reserved for saving the Sram";
                return true;
            }

            if (candidate.Semantic != null
                && candidate.Semantic.HasCapability(SpellCapability.PlacesTrap)
                && IsInsideProspectiveTrapBlast(ctx, candidate))
            {
                reason = "sram avoids its prospective trap blast";
                return true;
            }

            if (IsInvisible(ctx) && IsDirectAttack(candidate) && !IsPoisonSpell(candidate.SpellId))
            {
                var targetLife = candidate.Target != null
                    ? candidate.Target.LifePoints
                    : candidate.TargetLifePoints;
                if (SramPhaseController.AllowsDirectDamage(
                    ctx,
                    targetLife,
                    candidate.EstimatedDamage))
                    return false;

                reason = "sram preparation keeps invisibility until reveal turn";
                return true;
            }

            if (phase == SramCombatPhase.Preparation
                && IsDirectAttack(candidate)
                && !IsPoisonSpell(candidate.SpellId)
                && !IsLethal(candidate))
            {
                reason = "sram preparation keeps direct damage for reveal turn";
                return true;
            }

            if (IsLethal(candidate))
                return false;

            if (candidate.SpellId == Invisibility)
                return false;

            var endCell = candidate.MoveCell ?? ctx.Fighter?.Cell;
            var endDistance = DistanceToNearestEnemy(ctx, endCell);
            if (endDistance > 1)
                return false;

            if ((candidate.IsDamage || candidate.IsControl || candidate.IsDebuff)
                && (candidate.Semantic == null || !candidate.Semantic.HasCapability(SpellCapability.PlacesTrap)))
                return false;

            reason = "sram avoids exposed melee end cell";
            return true;
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            if (TryRejectCandidate(ctx, candidate, out reason))
                return true;

            // A direct hit already legal from the current cell is safer than
            // a higher-scoring multi-cast plan whose approach move can be
            // interrupted and leave the Sram with no legal follow-up.
            if (candidate != null
                && candidate.MoveCell != null
                && candidate.MovementCost > 0
                && IsDirectAttack(candidate))
            {
                var directChoice = actions?.FindBestLegalDirectDamageOpportunity();
                if (directChoice?.Plan != null && directChoice.Plan.MovementCost == 0)
                {
                    reason = "Sram direct damage opportunity has priority over a movement plan";
                    return true;
                }
            }

            reason = null;
            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return 0d;

            var endCell = candidate.MoveCell ?? ctx.Fighter?.Cell;
            var distance = DistanceToNearestEnemy(ctx, endCell);
            if (distance < 0)
                return 0d;

            var phase = SramPhaseController.GetPhase(ctx);
            if (candidate.SpellId == Invisibility)
                return IsInvisible(ctx)
                    ? -120d
                    : phase == SramCombatPhase.Preparation ? 240d : -180d;

            if (candidate.SpellId == Peur)
                return IsUsefulPeur(ctx, candidate) ? 120d : -250d;

            if (candidate.SpellId == Double)
                return IsDefensiveDouble(ctx) ? 74d : -250d;

            if (IsPoisonSpell(candidate.SpellId))
            {
                if (!IsPoisonAllowed(ctx.DominantElement, phase))
                    return -500d;

                var poisonScore = ScorePoisonForElement(
                    ctx.DominantElement,
                    candidate.EstimatedDamage,
                    distance);
                return poisonScore + 80d;
            }

            if (phase == SramCombatPhase.Preparation && IsDirectAttack(candidate))
            {
                var targetLife = candidate.Target != null
                    ? candidate.Target.LifePoints
                    : candidate.TargetLifePoints;
                return SramPhaseController.AllowsDirectDamage(
                    ctx,
                    targetLife,
                    candidate.EstimatedDamage)
                    ? 300d
                    : -500d;
            }

            if (candidate.Semantic != null && candidate.Semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                if (phase != SramCombatPhase.Preparation)
                    return -500d;

                var trapValue = ScoreTrapCell(ctx, candidate.SpellId, candidate.Semantic, candidate.CastCell);
                if (IsInvisible(ctx))
                    trapValue += 40d;
                trapValue += 100d;
                return trapValue;
            }

            if (IsLethal(candidate))
                return 300d;

            var directScore = 0d;
            if (distance <= 1)
                directScore = -250d;
            else if (distance >= 4 && distance <= 7)
                directScore = 24d;
            else
                directScore = distance < 4 ? -35d * (4 - distance) : -8d * (distance - 7);

            if (phase == SramCombatPhase.Preparation)
                directScore -= 160d;

            if (candidate.SpellId == ChausseTrappe)
            {
                var trapBoost = GetChausseTrappeBoost(ctx);
                var armedTraps = CountTriggerableOwnedTraps(ctx);
                var stacks = GetEffectiveChausseTrappeStacks(trapBoost, armedTraps);
                if (stacks > 0)
                {
                    var payoffDamage = (int)Math.Round(
                        AdventurerDamageEstimator.ScaleWithCasterStats(
                            stacks * ChausseTrappeBoostPerStack,
                            ElementType.Earth,
                            ctx.Fighter.Stats));
                    ctx.Trace.Info(
                        "Sram",
                        $"chausse_trappe_payoff boost={trapBoost} trap_stacks={GetChausseTrappeTrapStacks(ctx)} armed_traps={armedTraps} stacks={stacks} bonus={payoffDamage}");
                    directScore += payoffDamage;
                }
            }

            return directScore;
        }

        private static IEnumerable<Cell> SelectTrapCells(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && !HasTriggerOn(ctx, cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell))
                        > GetTrapSafetyRadius(GetTrapBlastRadius(ctx, spellId)))
                .Select(cell => new
                {
                    Cell = cell,
                    Score = ScoreTrapCell(ctx, spellId, semantic, cell),
                    Distance = origin.ManhattanDistanceTo(new MapPoint(cell))
                })
                .Where(entry => entry.Score > 0d)
                .OrderByDescending(entry => entry.Score)
                .ThenBy(entry => entry.Distance)
                .ThenBy(entry => entry.Cell.Id)
                .Take(18)
                .Select(entry => entry.Cell)
                .ToList();
        }

        private static IEnumerable<Cell> SelectDoubleCells(AdventurerContext ctx)
        {
            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && !HasTriggerOn(ctx, cell))
                .Select(cell => new
                {
                    Cell = cell,
                    Distance = DistanceToNearestEnemy(ctx, cell)
                })
                .Where(entry => entry.Distance >= 1 && entry.Distance <= 4)
                .OrderBy(entry => entry.Distance)
                .ThenBy(entry => origin.ManhattanDistanceTo(new MapPoint(entry.Cell)))
                .ThenBy(entry => entry.Cell.Id)
                .Take(10)
                .Select(entry => entry.Cell)
                .ToList();
        }

        internal static bool HasReachableTrapSetup(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId,
            SpellSemantic semantic)
        {
            return SelectTrapCells(ctx, spellId, semantic)
                .Any(cell => actions.FindCastPlanOnCell(spellId, cell) != null);
        }

        internal static IEnumerable<Cell> SelectTrapCandidateCells(
            SramTacticalEvaluation evaluation,
            IEnumerable<Cell> normalTargets,
            IEnumerable<Cell> probeCandidates,
            Func<Cell, bool> isFreeLegalProbe)
        {
            if (evaluation == null)
                return Enumerable.Empty<Cell>();

            if (evaluation.CandidateExposure == SramCandidateExposure.NormalTargets)
            {
                return (normalTargets ?? Enumerable.Empty<Cell>())
                    .Where(cell => cell != null)
                    .ToArray();
            }

            return (probeCandidates ?? Enumerable.Empty<Cell>())
                .Where(cell => cell != null
                    && (isFreeLegalProbe == null || isFreeLegalProbe(cell)))
                .Take(1)
                .ToArray();
        }

        private static IEnumerable<Cell> OrderTrapProbeCandidates(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight?.Map == null || ctx.Fighter.Cell == null)
                return Enumerable.Empty<Cell>();

            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null)
                .OrderBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id);
        }

        private static bool IsFreeLegalTrapProbe(
            AdventurerContext ctx,
            int spellId,
            Cell cell)
        {
            var fighter = ctx?.Fighter;
            var fight = fighter?.Fight;
            var spell = fighter?.GetSpell(spellId);
            if (fight == null
                || spell?.CurrentSpellLevel == null
                || cell == null
                || !cell.Walkable
                || cell.NonWalkableDuringFight
                || !fight.IsCellFree(cell)
                || HasTriggerOn(ctx, cell))
            {
                return false;
            }

            return fighter.CanCastSpell(
                new SpellCastInformations(fighter, spell, cell)
                {
                    Silent = true
                }) == SpellCastResult.OK;
        }

        private static double ScoreTrapCell(AdventurerContext ctx, int spellId, SpellSemantic semantic, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null || !IsTrapAllowed(ctx, spellId))
                return 0d;

            var trapPoint = new MapPoint(cell);
            var total = 0d;
            foreach (var enemy in ctx.Enemies.Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
            {
                var distanceToEnemy = enemy.Position.Point.ManhattanDistanceTo(trapPoint);
                if (distanceToEnemy > enemy.MP + 2)
                    continue;

                var value = distanceToEnemy <= 1 ? 80d : 45d;
                if (semantic != null && semantic.TotalAverageDamage > 0 && distanceToEnemy <= 1)
                    value += Math.Min(enemy.LifePoints, semantic.TotalAverageDamage);

                var distanceToSram = ctx.Fighter.Position.Point.ManhattanDistanceTo(trapPoint);
                if (distanceToSram >= 2 && distanceToSram <= 6)
                    value += 18d;

                total += value;
            }

            return total;
        }

        internal static double ScorePoisonForElement(
            AdventurerElement dominantElement,
            int estimatedDamage,
            long distance)
        {
            if (dominantElement == AdventurerElement.Air)
                return 125d + Math.Max(0, 7 - distance) * 4d;

            return Math.Min(15d, Math.Max(0, estimatedDamage) * 0.25d);
        }

        internal static bool IsPoisonAllowed(
            AdventurerElement dominantElement,
            SramCombatPhase phase)
        {
            return dominantElement == AdventurerElement.Air
                && phase == SramCombatPhase.Preparation;
        }

        internal static bool CanUsePreparationTool(
            SramCombatPhase phase,
            bool isInvisible)
        {
            return phase == SramCombatPhase.Preparation && isInvisible;
        }

        internal static bool IsTrapAllowed(AdventurerContext ctx, int spellId)
        {
            var spell = ctx?.Fighter?.GetSpell(spellId);
            if (spell?.CurrentSpellLevel == null)
                return false;

            return IsTrapAllowed(
                ctx.DominantElement,
                SpellSemanticCache.Get(spell));
        }

        internal static bool IsTrapAllowed(
            AdventurerElement dominantElement,
            SpellSemantic semantic,
            Func<int, int, SpellSemantic> triggeredSpellResolver = null)
        {
            if (semantic == null
                || !semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                return false;
            }

            var proposal = triggeredSpellResolver == null
                ? SramTacticalEvaluator.CreateProposal(semantic)
                : SramTacticalEvaluator.CreateProposal(semantic, triggeredSpellResolver);
            return SramTacticalEvaluator.Evaluate(
                new SramTacticalSnapshot
                {
                    DominantElement = dominantElement
                },
                proposal).Accepted;
        }

        internal static bool IsPoisonSpell(int spellId)
        {
            return AirPoisons.Contains(spellId);
        }

        internal static int GetChausseTrappeBoost(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null)
                return 0;

            return fighter
                .GetBuffs(entry => entry is SpellBuff spellBuff
                    && spellBuff.BoostedSpell != null
                    && spellBuff.BoostedSpell.Id == ChausseTrappe)
                .Sum(entry => (int)((SpellBuff)entry).Boost);
        }

        internal static int GetChausseTrappeTrapStacks(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null)
                return 0;

            return Math.Min(
                MaxChausseTrappeStacks,
                fighter
                    .GetStates()
                    .Count(state => state.State != null
                        && state.State.Id >= ChausseTrappeStackStateFirst
                        && state.State.Id <= ChausseTrappeStackStateLast));
        }

        internal static int CountTriggerableOwnedTraps(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            var fight = fighter?.Fight;
            if (fight == null)
                return 0;

            var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToArray();
            if (enemies.Length == 0)
                return 0;

            return fight.GetTriggers().OfType<Trap>()
                .Where(trap => trap.Caster == fighter && trap.CenterCell != null)
                .Count(trap =>
                {
                    var center = new MapPoint(trap.CenterCell);
                    return enemies.Any(enemy =>
                        center.ManhattanDistanceTo(enemy.Position.Point) <= enemy.MP + 2);
                });
        }

        internal static int GetEffectiveChausseTrappeStacks(int spellBoost, int triggerableTraps)
        {
            var boost = Math.Max(0, spellBoost)
                + Math.Max(0, triggerableTraps) * ChausseTrappeBoostPerStack;
            return Math.Min(MaxChausseTrappeStacks, boost / ChausseTrappeBoostPerStack);
        }

        private static bool HasDominantDirectRoute(AdventurerContext ctx)
        {
            return ctx?.Fighter?.CompanionSpell != null
                && ctx.Fighter.CompanionSpell.Any(spell =>
                {
                    if (spell?.CurrentSpellLevel == null || IsPoisonSpell(spell.Id))
                        return false;

                    var semantic = SpellSemanticCache.Get(spell);
                    return semantic != null
                        && !semantic.HasCapability(SpellCapability.PlacesTrap)
                        && !semantic.HasCapability(SpellCapability.CreatesDouble)
                        && !semantic.HasCapability(SpellCapability.SummonsCreature)
                        && semantic.TotalAverageDamage > 0
                        && SramTacticalEvaluator.MatchesDominantElement(
                            ctx.DominantElement,
                            semantic);
                });
        }

        private static bool IsUsefulPeur(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || !HasOwnedTrap(ctx))
                return false;

            var target = candidate.Target ?? ctx.Enemies?.FirstOrDefault(enemy => enemy != null && enemy.IsAlive());
            if (target == null || target.Cell == null)
                return false;

            var source = ctx.Fighter.Position.Point;
            var destination = candidate.CastCell;
            if (destination == null)
                return false;

            return ctx.Fighter.Fight.GetTriggers().OfType<Trap>()
                .Where(trap => trap.Caster == ctx.Fighter && trap.CenterCell != null)
                .Any(trap =>
                {
                    if (trap.CenterCell.Id != destination.Id)
                        return false;

                    var trapPoint = new MapPoint(trap.CenterCell);
                    var adjacent = source.GetCellInDirection(source.OrientationTo(trapPoint), 1);
                    return adjacent != null && adjacent.CellId == target.Cell.Id;
                });
        }

        private static IEnumerable<Cell> SelectPeurTrapDestinations(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight == null)
                return Enumerable.Empty<Cell>();

            var source = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.GetTriggers().OfType<Trap>()
                .Where(trap => trap.Caster == ctx.Fighter && trap.CenterCell != null)
                .Where(trap =>
                {
                    var adjacent = source.GetCellInDirection(
                        source.OrientationTo(new MapPoint(trap.CenterCell)),
                        1);
                    return adjacent != null
                        && (ctx.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy =>
                            enemy != null && enemy.IsAlive() && enemy.Cell != null
                            && adjacent.CellId == enemy.Cell.Id);
                })
                .Select(trap => trap.CenterCell)
                .Distinct()
                .ToList();
        }

        private static bool IsDefensiveDouble(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && (DistanceToNearestEnemy(ctx, ctx.Fighter.Cell) <= 2
                    || (ctx.Fighter.MaxLifePoints > 0
                        && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.35d));
        }

        private static bool IsInsideProspectiveTrapBlast(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var protectedCell = candidate?.MoveCell ?? ctx?.Fighter?.Cell;
            if (ctx?.Fighter == null || candidate?.CastCell == null || protectedCell == null)
                return false;

            var radius = GetTrapBlastRadius(ctx, candidate.SpellId);
            return radius > 0
                && new MapPoint(candidate.CastCell).ManhattanDistanceTo(new MapPoint(protectedCell))
                    <= GetTrapSafetyRadius(radius);
        }

        internal static int GetTrapSafetyRadius(int triggerRadius)
        {
            // Some trap payloads pull or slide actors before applying damage.
            // Keep one extra cell beyond the trigger zone so the Sram cannot
            // finish beside a trap and get dragged into its own blast.
            return Math.Max(1, triggerRadius) + 1;
        }

        private static int GetTrapBlastRadius(AdventurerContext ctx, int spellId)
        {
            var level = ctx?.Fighter?.GetSpell(spellId)?.CurrentSpellLevel;
            if (level?.Effects == null)
                return 0;

            return level.Effects
                .Where(effect => effect != null && effect.EffectId == EffectsEnum.Effect_Trap)
                .Select(effect => (int)effect.ZoneSize)
                .DefaultIfEmpty(0)
                .Max();
        }

        private static bool IsInvisible(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.VisibleState == GameActionFightInvisibilityStateEnum.INVISIBLE;
        }

        private static bool IsDirectAttack(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.Semantic != null
                && !candidate.Semantic.HasCapability(SpellCapability.PlacesTrap)
                && !candidate.Semantic.HasCapability(SpellCapability.CreatesDouble)
                && !candidate.Semantic.HasCapability(SpellCapability.SummonsCreature);
        }

        private static bool HasOwnedTrap(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers().OfType<Trap>().Any(entry => entry.Caster == ctx.Fighter);
        }

        private static bool HasTriggerOn(AdventurerContext ctx, Cell cell)
        {
            return ctx?.Fighter?.Fight != null
                && cell != null
                && ctx.Fighter.Fight.GetTriggers().Any(trigger => trigger.CenterCell != null && trigger.CenterCell.Id == cell.Id);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }
    }
}
