using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class RoublardAdventurerPolicy : AdventurerBreedPolicy, IAdventurerRankedCandidatePolicy
    {
        public RoublardAdventurerPolicy()
            : base(PlayableBreedEnum.Roublard, "Roublard bomb lane policy", 4, 6, false, 8d, 16d, 8d)
        {
        }

        public override bool AllowsGenericDirectApproach
        {
            get { return false; }
        }

        public override bool UsesCellTargeting(int spellId, SpellSemantic semantic)
        {
            return IsBombSpell(spellId) || spellId == 13434 || spellId == 13437 || spellId == 13429 || spellId == 13487;
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (spellId == 13484)
                return SelectMagnetTrapCells(ctx, semantic);

            if (spellId == 13487)
                return SelectAmbulantCells(ctx, semantic);

            if (IsBombSpell(spellId))
                return SelectBombCells(ctx, spellId, semantic);

            if (spellId == 13434 || spellId == 13437)
                return SelectWallControlCells(ctx, spellId);

            if (spellId == 13429)
                return SelectRoublabotCells(ctx);

            return null;
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            return spellId == 13439
                ? SelectEntourloupeTargets(ctx)
                : IsOwnedBombTargetSpell(spellId) ? SelectBombTargets(ctx) : null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (candidate == null)
                return false;

            if (MoveCandidateUsesOwnedBombHazard(ctx, candidate))
            {
                reason = "movement path crosses owned bomb hazard";
                return true;
            }

            if (candidate.SpellId == 13445)
            {
                reason = "roublard remission has no enemy payoff";
                return true;
            }

            if (candidate.IsDamage
                && !IsBombSpell(candidate.SpellId)
                && HasRoublabotWallPayoff(ctx))
            {
                var actions = new AdventurerActions(ctx);
                var hitsWallBomb = ctx.Fighter.Bombs
                    .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null && bomb.Walls.Count > 0)
                    .Any(bomb => actions.WouldDamageHitTarget(
                        candidate.SpellId,
                        bomb,
                        candidate.CastCell,
                        candidate.MoveCell ?? ctx.Fighter.Cell));
                var lethal = candidate.Target != null
                    && candidate.Target.LifePoints > 0
                    && candidate.EstimatedDamage >= candidate.Target.LifePoints;
                var leavesSummonCell = candidate.MoveCell != null
                    && ctx.Fighter.Cell != null
                    && candidate.MoveCell.Id != ctx.Fighter.Cell.Id;
                if (RoublardMechanicDecision.ShouldPreserveWallForRoublabot(
                    true,
                    lethal,
                    hitsWallBomb || leavesSummonCell))
                {
                    reason = "direct damage would destroy Roublabot wall setup";
                    return true;
                }
            }

            if (candidate.SpellId == 13439
                && candidate.Target is SummonedBomb
                && EntourloupeWouldHitSelfOrAlly(ctx, candidate))
            {
                reason = "bomb switch risks activating owned bomb network";
                return true;
            }

            if (candidate.SpellId == 13439
                && candidate.Target is SummonedBomb)
            {
                var payoff = RoublardBombAdvisor.EvaluateEntourloupeSwap(ctx, candidate);
                if (!payoff.Accepted)
                {
                    reason = payoff.Reason;
                    return true;
                }
            }

            if (IsBombMovementSpell(candidate.SpellId)
                && candidate.Target is SummonedBomb
                && ctx?.Fighter?.Cell != null
                && candidate.Target.Cell != null
                && ctx.Fighter.Cell.Id == candidate.Target.Cell.Id)
            {
                reason = "bomb movement has no effect";
                return true;
            }

            if (candidate.IsSummon && candidate.SpellId == 13429 && HasRoublabotWallPayoff(ctx))
                return false;

            if (candidate.IsSummon && candidate.SpellId == 13487)
            {
                if (CountActionableBombs(ctx) > 0)
                    return false;

                reason = "ambulant bomb has no owned bomb to copy";
                return true;
            }

            if (candidate.IsSummon && candidate.SpellId == 13490)
                return false;

            if (candidate.IsSummon && !IsBombSpell(candidate.SpellId))
            {
                reason = "roublard summon has no bomb wall payoff";
                return true;
            }

            if (!IsBombSpell(candidate.SpellId))
                return false;

            if (!CanAddBomb(ctx))
            {
                reason = "bomb limit reached";
                return true;
            }

            var desiredMonsterId = GetBombMonsterId(candidate.SpellId);
            var activeBombs = CountActiveBombs(ctx);
            var sameFamilyBombs = CountMatchingBombs(ctx, desiredMonsterId);
            if (activeBombs >= 2 && IsExistingWallCell(ctx, candidate.CastCell))
            {
                reason = "bomb placement breaks existing wall";
                return true;
            }

            var createsWall = WouldCreateBombWall(ctx, desiredMonsterId, candidate.CastCell);
            if (createsWall
                && !HasImmediateWallPayoff(
                    ctx,
                    desiredMonsterId,
                    candidate.CastCell,
                    candidate.MoveCell ?? ctx.Fighter.Cell))
            {
                reason = "wall has no immediate payoff";
                return true;
            }

            var preferredBombSpell = GetPreferredBombSpell(ctx, ctx != null ? ctx.DominantElement : AdventurerElement.Unknown);
            if (!createsWall
                && candidate.SpellId != preferredBombSpell
                && (activeBombs == 0 || sameFamilyBombs == 0))
            {
                reason = "off-element bomb does not advance current bomb network";
                return true;
            }

            if (activeBombs >= 2
                && !createsWall
                && !BombThreatensEnemy(ctx, candidate.CastCell))
            {
                reason = "bomb placement has no enemy threat path";
                return true;
            }

            if (activeBombs >= 2 && RoublardDirectDamageEvaluator.HasReachableDominantDamage(ctx) && !createsWall)
            {
                reason = "reachable direct damage beats additional bomb";
                return true;
            }

            return false;
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            if (TryRejectCandidate(ctx, candidate, out reason))
                return true;

            if (actions == null || candidate == null)
                return false;

            var plan = candidate.Target != null
                ? actions.FindCastPlan(candidate.SpellId, candidate.Target)
                : actions.FindCastPlanOnCell(candidate.SpellId, candidate.CastCell);
            if (plan?.MoveCell == null)
                return false;

            if (!MoveCellUsesOwnedBombHazard(ctx, candidate, plan.MoveCell))
                return false;

            reason = "planned cast movement crosses owned bomb hazard";
            return true;
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return candidate != null && IsBombMovementSpell(candidate.SpellId);
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate != null && candidate.SpellId == 13487)
            {
                var copyTargets = CountActionableBombs(ctx);
                return copyTargets == 0 ? -400d : 320d + (copyTargets * 80d);
            }

            if (candidate != null && candidate.SpellId == 13490)
            {
                var activeBombs = CountActionableBombs(ctx);
                return activeBombs == 0 ? 40d : 220d + (activeBombs * 90d);
            }

            if (candidate != null
                && candidate.IsDamage
                && !IsBombSpell(candidate.SpellId)
                && !IsBombMovementSpell(candidate.SpellId)
                && !IsOwnedBombTargetSpell(candidate.SpellId)
                && candidate.SpellId != 13477
                && candidate.SpellId != 13483
                && !(candidate.Target is SummonedBomb))
            {
                return HasActiveBomb(ctx) ? 60d : 90d;
            }

            return ScoreBombNetwork(ctx, candidate) + ScoreBombControl(ctx, candidate);
        }

        public IReadOnlyList<AdventurerCandidate> ApplyRankedCandidatePolicy(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> candidates)
        {
            return ApplyBombFirstPreference(candidates);
        }

        public IReadOnlyList<AdventurerCandidate> ApplyBombFirstPreference(
            IEnumerable<AdventurerCandidate> candidates)
        {
            var ranked = (candidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToList();
            var hasGlyphDetonation = ranked.Any(IsGlyphDetonationPayoff);
            if (hasGlyphDetonation)
            {
                foreach (var entry in ranked.Where(IsVerifiedWallEntry))
                    entry.RejectionReason = "glyph detonation has priority";

                ranked = ranked.Where(candidate => !candidate.IsRejected).ToList();
            }
            else
            {
                var hasVerifiedWallEntry = ranked.Any(IsVerifiedWallEntry);
                if (hasVerifiedWallEntry)
                {
                    foreach (var detonation in ranked.Where(IsNonlethalDetonation))
                        detonation.RejectionReason = "verified wall entry has priority";
                    foreach (var escape in ranked.Where(IsDefensiveEntourloupeEscape))
                        escape.RejectionReason = "verified wall entry has priority";

                    ranked = ranked.Where(candidate => !candidate.IsRejected).ToList();
                }
            }

            // Casting a bomb costs 3 AP out of 12: the rest of the turn still
            // belongs to the Roublard. Only a bomb or wall action that is still
            // playable in this ranking outranks a direct hit; a bomb already
            // cast this round never forbids the remaining attacks.
            var hasSafeBombAction = ranked.Any(IsProvenBombAction);
            if (!hasSafeBombAction)
                return ranked;

            foreach (var direct in ranked.Where(candidate => candidate.IsDamage
                && !IsProvenBombAction(candidate)))
            {
                var decision = RoublardMechanicDecision.Evaluate(
                    new RoublardTacticalState
                    {
                        AvailableAp = int.MaxValue,
                        AvailableMp = int.MaxValue,
                        HasSafeUsefulBombAction = true
                    },
                    new RoublardMechanicIntent
                    {
                        Kind = RoublardMechanicIntentKind.DirectDamage,
                        ApCost = direct.ApCost,
                        ObservableEffect = direct.EstimatedDamage > 0,
                        EstimatedDamage = direct.EstimatedDamage,
                        LowestEnemyLife = direct.Target?.LifePoints ?? direct.TargetLifePoints
                    });
                if (!decision.Accepted)
                    direct.RejectionReason = decision.Reason;
            }

            // Side tools such as Piege Magnetique or Ruse are cheap, so a plan
            // search happily buys two of them with the AP a bomb or a wall
            // entry needed. They stay available for the leftover AP of a turn
            // where the network has nothing left to play.
            foreach (var sideUtility in ranked.Where(IsSideUtility))
                sideUtility.RejectionReason = "bomb wall action has priority over side utility";

            return ranked.Where(candidate => !candidate.IsRejected).ToArray();
        }

        private static bool IsSideUtility(AdventurerCandidate candidate)
        {
            return candidate != null
                && !candidate.IsDamage
                && !candidate.IsHeal
                && candidate.Priority < AdventurerCandidatePriority.BombWall
                && !IsBombToolkitSpell(candidate.SpellId);
        }

        private static bool IsBombToolkitSpell(int spellId)
        {
            return IsBombSpell(spellId)
                || IsBombMovementSpell(spellId)
                || IsOwnedBombTargetSpell(spellId)
                || spellId == 13429    // Roublabot
                || spellId == 13446   // Dernier Souffle
                || spellId == 13450   // Kaboom
                || spellId == 13477  // Recel
                || spellId == 13480  // Croisement
                || spellId == 13483  // Mitraille
                || spellId == 13484  // Piege Magnetique
                || spellId == 13487  // Bombe Ambulante
                || spellId == 13488; // Plombage
        }

        private static bool IsProvenBombAction(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.Priority == AdventurerCandidatePriority.BombWall
                && !string.Equals(
                    candidate.MechanicPayoffReason,
                    "direct damage fallback",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsVerifiedWallEntry(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.Priority == AdventurerCandidatePriority.BombWall
                && (string.Equals(candidate.MechanicPayoffReason, "enemy_into_wall", StringComparison.Ordinal)
                    || string.Equals(candidate.MechanicPayoffReason, "wall_into_enemy", StringComparison.Ordinal));
        }

        private static bool IsDefensiveEntourloupeEscape(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.SpellId == 13439
                && string.Equals(
                    candidate.MechanicPayoffReason,
                    "entourloupe escapes into a safe bomb",
                    StringComparison.Ordinal);
        }

        private static bool IsGlyphDetonationPayoff(AdventurerCandidate candidate)
        {
            return candidate != null
                && IsDetonationSpell(candidate.SpellId)
                && string.Equals(
                    candidate.MechanicPayoffReason,
                    "wall glyph detonation payoff",
                    StringComparison.Ordinal);
        }

        private static bool IsNonlethalDetonation(AdventurerCandidate candidate)
        {
            return candidate != null
                && IsDetonationSpell(candidate.SpellId)
                && candidate.Priority != AdventurerCandidatePriority.Kill
                && !string.Equals(candidate.MechanicPayoffReason, "detonation lethal", StringComparison.Ordinal)
                && !IsGlyphDetonationPayoff(candidate);
        }

        internal static bool HasBombActionCastThisRound(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return false;

            var round = fighter.Fight.TimeLine.RoundNumber;
            return fighter.SpellHistory.GetEntries(entry => entry?.Spell != null
                    && entry.CastRound == round
                    && IsBombCommitmentSpell((int)entry.Spell.SpellId))
                .Any();
        }

        public static bool ShouldEndTurnAfterWallPreparation(
            bool moved,
            int executedSpells,
            string payoffReason)
        {
            return moved
                && executedSpells == 0
                && string.Equals(
                    payoffReason,
                    "movement opens verified bomb wall control",
                    StringComparison.Ordinal);
        }

        internal static bool ShouldDeferWallControlToNextTurn(
            int availableAp,
            int botteApCost,
            int aimantationApCost)
        {
            return !((botteApCost > 0 && botteApCost <= availableAp)
                || (aimantationApCost > 0 && aimantationApCost <= availableAp));
        }

        internal static bool ShouldCollectMovementOnlyWallPreparation(int reachableDirectTurnDamage)
        {
            return reachableDirectTurnDamage <= 0;
        }

        private static bool MoveCandidateUsesOwnedBombHazard(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return MoveCellUsesOwnedBombHazard(ctx, candidate, candidate?.MoveCell);
        }

        private static bool MoveCellUsesOwnedBombHazard(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            Cell destination)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.Fight?.Map?.Cells == null
                || fighter.Cell == null
                || destination == null
                || destination.Id == fighter.Cell.Id)
            {
                return false;
            }

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, candidate.Target);
            if (snapshot.ActiveBombs <= 0)
                return false;

            if (snapshot.ScoreCellDanger(destination) >= 400)
                return true;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var path = pathfinder.FindPath(fighter.Cell.Id, destination.Id, false, fighter.MP);
            if (path == null || path.IsEmpty() || path.EndCell?.Id != destination.Id)
                return false;

            return MovementPathContainsBombHazard(path.GetPath().Skip(1), snapshot.ScoreCellDanger);
        }

        internal static bool MovementPathContainsBombHazard(
            IEnumerable<Cell> pathCells,
            Func<Cell, int> scoreCellDanger)
        {
            if (pathCells == null || scoreCellDanger == null)
                return false;

            return pathCells
                .Where(cell => cell != null)
                .Any(cell => scoreCellDanger(cell) >= 400);
        }

        private static bool IsBombCommitmentSpell(int spellId)
        {
            return IsBombSpell(spellId)
                || IsDetonationSpell(spellId)
                || spellId == 13434
                || spellId == 13437
                || spellId == 13439
                || spellId == 13429
                || spellId == 13441
                || spellId == 13445
                || spellId == 13446
                || spellId == 13450
                || spellId == 13487;
        }

        private static bool CanAddBomb(AdventurerContext ctx)
        {
            return ctx == null || ctx.Fighter == null || ctx.Fighter.CanSummonBomb();
        }

        private static bool HasActiveBomb(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;

            if (ctx.Fighter.Bombs != null && ctx.Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive()))
                return true;

            if (ctx.Fighter.Summons != null && ctx.Fighter.Summons.OfType<SummonedBomb>().Any(bomb => bomb != null && bomb.IsAlive()))
                return true;

            return ctx.Fighter.Fight != null
                && ctx.Fighter.Fight.GetAllFighters<SummonedBomb>()
                    .Any(bomb => bomb != null && bomb.IsAlive() && bomb.Summoner == ctx.Fighter);
        }

        private static int CountActiveBombs(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return 0;

            if (ctx.Fighter.Bombs != null)
                return ctx.Fighter.Bombs.Count(bomb => bomb != null && bomb.IsAlive());

            if (ctx.Fighter.Fight == null)
                return 0;

            return ctx.Fighter.Fight.GetAllFighters<SummonedBomb>()
                .Count(bomb => bomb != null && bomb.IsAlive() && bomb.Summoner == ctx.Fighter);
        }

        private static int CountMatchingBombs(AdventurerContext ctx, int? monsterId)
        {
            if (ctx?.Fighter?.Bombs == null)
                return 0;

            return ctx.Fighter.Bombs.Count(bomb => IsMatchingBomb(bomb, monsterId));
        }

        private static int CountActionableBombs(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Bombs?.Count(RoublardBombAdvisor.IsActionableBomb) ?? 0;
        }

        private static IEnumerable<Cell> SelectAmbulantCells(AdventurerContext ctx, SpellSemantic semantic)
        {
            if (ctx?.Fighter?.Fight?.Map?.Cells == null)
                return null;

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            var bombs = snapshot.Bombs
                .Where(RoublardBombAdvisor.IsActionableBomb)
                .Where(bomb => bomb.Cell != null)
                .ToArray();
            if (bombs.Length == 0)
                return null;

            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic?.Range > 0 ? semantic.Range : 1, 2));
            var reachableRange = Math.Max(maxRange, maxRange + Math.Max(0, ctx.Fighter.MP));
            var cells = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= reachableRange
                    && snapshot.ScoreCellDanger(cell) < 400
                    && IsSafeAmbulantTransformationCell(ctx, cell))
                .Where(cell => bombs.Any(bomb => new MapPoint(cell)
                    .ManhattanDistanceTo(bomb.Position.Point) <= 7))
                .OrderBy(cell => DistanceToNearestEnemy(ctx, cell) < 0 ? int.MaxValue : DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToArray();

            // An empty ambulant list must not hide the spell from the
            // generic cell list; the class veto decides on the live network.
            return cells.Length == 0 ? null : cells;
        }

        private static bool IsSafeAmbulantTransformationCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            var fighterDistance = ctx.Fighter.Cell == null
                ? int.MaxValue
                : (int)point.ManhattanDistanceTo(ctx.Fighter.Position.Point);
            var allyDistances = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Select(ally => (int)point.ManhattanDistanceTo(ally.Position.Point));

            return IsAmbulantTransformationBlastSafe(fighterDistance, allyDistances);
        }

        internal static bool IsAmbulantTransformationBlastSafe(
            int fighterDistance,
            IEnumerable<int> allyDistances)
        {
            return fighterDistance > SummonedBomb.ExplosionZone
                && (allyDistances ?? Enumerable.Empty<int>())
                    .All(distance => distance > SummonedBomb.ExplosionZone);
        }

        private static IEnumerable<Cell> SelectBombCells(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || semantic == null)
                yield break;

            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic.Range > 0 ? semantic.Range : 3, 8));
            var reachableRange = Math.Max(maxRange, maxRange + Math.Max(0, ctx.Fighter.MP));
            var desiredMonsterId = GetBombMonsterId(spellId);
            var sameFamilyBombs = ctx.Fighter.Bombs
                .Where(bomb => IsMatchingBomb(bomb, desiredMonsterId))
                .OrderByDescending(bomb => bomb.Walls.Count)
                .ThenBy(bomb => DistanceToNearestEnemy(ctx, bomb.Cell))
                .ToList();

            var used = new HashSet<short>();
            foreach (var bomb in sameFamilyBombs)
            {
                foreach (var cell in fight.Map.Cells
                    .Where(cell => IsFreeReachableCell(ctx, cell, origin, reachableRange))
                    .Where(cell => IsSafeBombCell(ctx, cell, desiredMonsterId))
                    .Where(cell => WouldCreateBombWall(ctx, desiredMonsterId, cell))
                    .Where(cell => HasImmediateWallPayoff(ctx, desiredMonsterId, cell, ctx.Fighter.Cell))
                    .OrderByDescending(cell => ScoreGlyphDetonationPlacement(ctx, desiredMonsterId, cell))
                    .ThenByDescending(cell => ScoreEnemyApproachLane(ctx, cell))
                    .ThenBy(cell => DistanceToNearestEnemy(ctx, cell) < 0 ? int.MaxValue : DistanceToNearestEnemy(ctx, cell))
                    .ThenBy(cell => new MapPoint(cell).ManhattanDistanceTo(bomb.Position.Point))
                    .ThenBy(cell => cell.Id))
                {
                    if (used.Add(cell.Id))
                        yield return cell;
                }
            }

            foreach (var cell in fight.Map.Cells
                .Where(cell => IsFreeReachableCell(ctx, cell, origin, reachableRange))
                .Where(cell => IsSafeBombCell(ctx, cell, desiredMonsterId))
                .Where(cell => !WouldCreateBombWall(ctx, desiredMonsterId, cell)
                    || HasImmediateWallPayoff(ctx, desiredMonsterId, cell, ctx.Fighter.Cell))
                .OrderByDescending(cell => ScoreGlyphDetonationPlacement(ctx, desiredMonsterId, cell))
                .ThenByDescending(cell => ScoreEnemyApproachLane(ctx, cell))
                .ThenBy(cell => DistanceToNearestEnemy(ctx, cell) < 0 ? int.MaxValue : DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(16))
            {
                if (used.Add(cell.Id))
                    yield return cell;
            }
        }

        private static IEnumerable<FightActor> SelectBombTargets(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Bombs
                .Where(RoublardBombAdvisor.IsActionableBomb)
                .OrderByDescending(bomb => bomb.Walls.Count)
                .ThenBy(bomb => DistanceToNearestEnemy(ctx, bomb.Cell) < 0 ? int.MaxValue : DistanceToNearestEnemy(ctx, bomb.Cell))
                .ThenBy(bomb => bomb.Id)
                .Cast<FightActor>() ?? Enumerable.Empty<FightActor>();
        }

        private static IEnumerable<FightActor> SelectEntourloupeTargets(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Bombs == null)
                return Enumerable.Empty<FightActor>();

            return ctx.Fighter.Bombs
                .Where(RoublardBombAdvisor.IsActionableBomb)
                .Select(bomb => new
                {
                    Bomb = bomb,
                    Payoff = RoublardBombAdvisor.EvaluateEntourloupeSwap(
                        ctx,
                        new AdventurerCandidate
                        {
                            SpellId = 13439,
                            Target = bomb,
                            ApCost = 3
                        })
                })
                .OrderByDescending(entry => entry.Payoff.Accepted)
                .ThenByDescending(entry => entry.Payoff.Score)
                .ThenBy(entry => entry.Bomb.Id)
                .Select(entry => (FightActor)entry.Bomb);
        }

        private static IEnumerable<Cell> SelectWallControlCells(AdventurerContext ctx, int spellId)
        {
            if (ctx?.Fighter == null)
                return Enumerable.Empty<Cell>();

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            var wallIds = new HashSet<short>(
                (snapshot?.WallCells ?? new Cell[0])
                    .Where(cell => cell != null)
                    .Select(cell => cell.Id));
            var bombs = (snapshot?.Bombs ?? Enumerable.Empty<SummonedBomb>())
                .Where(bomb => bomb != null && bomb.Cell != null)
                .Select(bomb => new RoublardTacticalBombState
                {
                    Id = bomb.Id,
                    CellId = bomb.Cell.Id,
                    IsCarried = bomb.IsCarried()
                })
                .ToArray();
            var bombIds = new HashSet<short>(bombs.Select(bomb => bomb.CellId));

            return RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, spellId)
                .OrderByDescending(cell =>
                    RoublardTacticalEvaluator.IsGlyphAndDetonationCell(cell.Id, wallIds, bombs) ? 1 : 0)
                .ThenBy(cell => bombIds.Contains(cell.Id) ? 0 : 1)
                .ThenBy(cell => ctx?.Fighter?.Cell == null
                    ? int.MaxValue
                    : new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ThenBy(cell => cell.Id)
                .Take(16);
        }

        private static IEnumerable<Cell> SelectMagnetTrapCells(AdventurerContext ctx, SpellSemantic semantic)
        {
            const int detonationRadius = 3;

            if (ctx?.Fighter?.Fight?.Map?.Cells == null)
                return null;

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            var bombs = snapshot.Bombs
                .Where(RoublardBombAdvisor.IsActionableBomb)
                .ToArray();
            if (bombs.Length == 0)
                return null;

            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic != null && semantic.Range > 0 ? semantic.Range : 8, 8));
            var reachableRange = Math.Max(maxRange, maxRange + Math.Max(0, ctx.Fighter.MP));

            var cells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => IsFreeReachableCell(ctx, cell, origin, reachableRange))
                .Where(cell => snapshot.ScoreCellDanger(cell) < 400)
                .Where(cell => bombs.Any(bomb => new MapPoint(cell).ManhattanDistanceTo(bomb.Position.Point) <= detonationRadius))
                .Where(cell => HasEnemyApproachLane(ctx, cell))
                .OrderBy(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(16)
                .ToArray();

            // An empty magnet-trap lane must not hide the spell from the
            // generic cell list; the shared utility rules stay the fallback.
            return cells.Length == 0 ? null : cells;
        }

        private static bool HasEnemyApproachLane(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return false;

            var nearest = DistanceToNearestEnemy(ctx, cell);
            if (nearest >= 0 && nearest <= SummonedBomb.ExplosionZone)
                return true;

            return AdventurerZoneForecast.CountEnemiesAbleToEnterZone(
                ctx,
                new MapPoint(cell),
                SummonedBomb.ExplosionZone) > 0;
        }

        private static IEnumerable<Cell> SelectRoublabotCells(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight?.Map?.Cells == null)
                return Enumerable.Empty<Cell>();

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            var choices = new List<Cell>();
            foreach (var wall in snapshot.WallCells)
            {
                var wallPoint = new MapPoint(wall);
                foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null))
                {
                    var enemyPoint = enemy.Position.Point;
                    if (!enemyPoint.IsAdjacentTo(wallPoint))
                        continue;

                    var direction = wallPoint.OrientationTo(enemyPoint, false);
                    var pushPoint = enemyPoint.GetNearestCellInDirection(direction);
                    var pullPoint = pushPoint?.GetNearestCellInDirection(direction);
                    foreach (var botPoint in new[] { pushPoint, pullPoint }
                        .Where(point => point != null
                            && point.CellId >= 0
                            && point.CellId < ctx.Fighter.Fight.Map.Cells.Length))
                    {
                        var botCell = ctx.Fighter.Fight.Map.Cells[botPoint.CellId];
                        if (botCell == null || !botCell.Walkable || botCell.NonWalkableDuringFight
                            || !ctx.Fighter.Fight.IsCellFree(botCell))
                        {
                            continue;
                        }

                        choices.Add(botCell);
                    }
                }
            }

            return choices
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ThenBy(cell => cell.Id)
                .Take(16)
                .ToArray();
        }

        private static bool IsFreeReachableCell(AdventurerContext ctx, Cell cell, MapPoint origin, int reachableRange)
        {
            return cell != null
                && cell.Walkable
                && !cell.NonWalkableDuringFight
                && ctx.Fighter.Fight.IsCellFree(cell)
                && origin.ManhattanDistanceTo(new MapPoint(cell)) <= reachableRange;
        }

        private static bool IsSafeBombCell(AdventurerContext ctx, Cell cell, int? desiredMonsterId)
        {
            if (ctx?.Fighter == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            if (ctx.Fighter.Cell != null
                && point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= SummonedBomb.ExplosionZone)
            {
                return false;
            }

            if (WouldCreateBombWallThroughActor(ctx, desiredMonsterId, cell))
                return false;

            var enemyOnMelee = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Any(enemy => point.ManhattanDistanceTo(enemy.Position.Point) <= 1);
            if (enemyOnMelee
                && !HasImmediateWallPayoff(ctx, desiredMonsterId, cell, ctx.Fighter.Cell))
                return false;

            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .All(ally => point.ManhattanDistanceTo(ally.Position.Point) > SummonedBomb.ExplosionZone);
        }

        private static bool WouldCreateBombWallThroughActor(AdventurerContext ctx, int? desiredMonsterId, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null || !desiredMonsterId.HasValue)
                return false;

            var point = new MapPoint(cell);
            var actors = new[] { ctx.Fighter }
                .Concat(ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null && !actor.IsSummoned())
                .Distinct()
                .ToList();

            return ctx.Fighter.Bombs
                .Where(bomb => IsMatchingBomb(bomb, desiredMonsterId))
                .Any(bomb =>
                {
                    var bombPoint = bomb.Position.Point;
                    var dist = point.ManhattanDistanceTo(bombPoint);
                    if (dist <= SummonedBomb.WallMinSize
                        || dist > SummonedBomb.WallMaxSize + 1
                        || !point.IsOnSameLine(bombPoint))
                    {
                        return false;
                    }

                    return actors.Any(actor =>
                    {
                        var actorPoint = actor.Position.Point;
                        return actorPoint.IsBetween(point, bombPoint);
                    });
                });
        }

        private static double ScoreBombNetwork(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null || !IsBombSpell(candidate.SpellId))
                return 0d;

            var activeBombs = ctx.Fighter?.Bombs.Count(bomb => bomb != null && bomb.IsAlive()) ?? 0;
            var existingWalls = CountWallBindings(ctx);
            var desiredMonsterId = GetBombMonsterId(candidate.SpellId);
            var sameFamilyBombs = ctx.Fighter?.Bombs.Count(bomb => IsMatchingBomb(bomb, desiredMonsterId)) ?? 0;
            var score = 140d;

            if (activeBombs == 0 && candidate.SpellId == GetPreferredBombSpell(ctx, ctx.DominantElement))
                score += 340d;
            if (activeBombs > 0 && sameFamilyBombs == 0)
                score -= 700d;
            if (sameFamilyBombs > 0)
                score += 180d;
            if (activeBombs < 2)
                score += 260d;
            if (existingWalls == 0)
                score += 220d;
            if (WouldCreateBombWall(ctx, desiredMonsterId, candidate.CastCell))
            {
                if (HasImmediateWallPayoff(
                    ctx,
                    desiredMonsterId,
                    candidate.CastCell,
                    candidate.MoveCell ?? ctx.Fighter.Cell))
                    score += 520d;
                else
                    score -= 800d;
            }

            score += ScoreGlyphDetonationPlacement(ctx, desiredMonsterId, candidate.CastCell);
            score += ScoreEnemyApproachLane(ctx, candidate.CastCell);

            return score;
        }

        private static double ScoreEnemyApproachLane(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null || ctx.Enemies == null)
                return 0d;

            var protectedActors = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null)
                .Concat(new[] { ctx.Fighter })
                .GroupBy(actor => actor.Id)
                .Select(group => group.First())
                .ToArray();

            if (protectedActors.Length == 0)
                return 0d;

            var cellPoint = new MapPoint(cell);
            var best = 0d;
            foreach (var enemy in ctx.Enemies.Where(actor => actor != null && actor.IsAlive() && actor.Cell != null))
            {
                var enemyPoint = enemy.Position.Point;
                foreach (var protectedActor in protectedActors)
                {
                    var protectedPoint = protectedActor.Position.Point;
                    var directDistance = (int)enemyPoint.ManhattanDistanceTo(protectedPoint);
                    var routeGap = (int)(enemyPoint.ManhattanDistanceTo(cellPoint)
                        + cellPoint.ManhattanDistanceTo(protectedPoint)
                        - directDistance);

                    if (routeGap < 0 || routeGap > 6)
                        continue;

                    var score = 420d - (routeGap * 55d);
                    if (cellPoint.IsBetween(enemyPoint, protectedPoint))
                        score += 180d;

                    best = Math.Max(best, score);
                }
            }

            return best;
        }

        private static int ScoreGlyphDetonationPlacement(AdventurerContext ctx, int? monsterId, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return 0;

            var existing = (ctx.Fighter.Bombs ?? Enumerable.Empty<SummonedBomb>())
                .Where(bomb => IsMatchingBomb(bomb, monsterId) && bomb.Cell != null)
                .Select(bomb => new RoublardTacticalBombState
                {
                    Id = bomb.Id,
                    FamilyId = monsterId ?? 0,
                    BindingTemplateId = bomb.MonsterBombTemplate != null ? bomb.MonsterBombTemplate.Id : 0,
                    CellId = bomb.Cell.Id
                })
                .ToArray();
            if (existing.Length == 0)
                return RoublardTacticalEvaluator.ScoreFirstBombGlyphAnchor(DistanceToNearestEnemy(ctx, cell));

            var projected = existing.Concat(new[]
            {
                new RoublardTacticalBombState
                {
                    Id = double.MinValue,
                    FamilyId = monsterId ?? 0,
                    BindingTemplateId = existing[0].BindingTemplateId,
                    CellId = cell.Id
                }
            }).ToArray();
            var enemyCells = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => enemy.Cell.Id);
            return RoublardTacticalEvaluator.ScoreGlyphDetonationOpportunity(projected, enemyCells);
        }

        private static double ScoreBombControl(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null || !IsBombMovementSpell(candidate.SpellId))
                return 0d;

            var bomb = candidate.Target as SummonedBomb ?? FindBombAtCell(ctx, candidate.CastCell);
            if (bomb == null || !bomb.IsAlive())
                return 0d;

            var activeBombs = ctx.Fighter?.Bombs.Count(entry => entry != null && entry.IsAlive()) ?? 0;
            if (activeBombs < 2)
                return 0d;

            var walls = CountWallBindings(ctx);
            var distanceToEnemy = DistanceToNearestEnemy(ctx, bomb.Cell);
            var score = 70d;

            if (walls > 0)
                score += 180d;
            if (bomb.Walls.Count > 0)
                score += 100d;
            if (distanceToEnemy >= 0)
                score += Math.Max(0, 80 - (distanceToEnemy * 12));
            if (candidate.SpellId == 13437 || candidate.SpellId == 13480)
                score += 120d;
            if (activeBombs == 2 && walls == 0)
                score += 900d;

            return score;
        }

        private static SummonedBomb FindBombAtCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return null;

            return ctx.Fighter.Bombs.FirstOrDefault(bomb => bomb != null
                && bomb.IsAlive()
                && bomb.Cell != null
                && bomb.Cell.Id == cell.Id);
        }

        private static int CountWallBindings(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive())
                .SelectMany(bomb => bomb.Walls)
                .Distinct()
                .Count() ?? 0;
        }

        private static bool HasImmediateWallPayoff(
            AdventurerContext ctx,
            int? monsterId,
            Cell cell,
            Cell projectedCasterCell)
        {
            if (ctx?.Fighter?.Bombs == null || cell == null || !monsterId.HasValue)
                return false;

            var existing = ctx.Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .Select(bomb => new RoublardTacticalBombState
                {
                    Id = bomb.Id,
                    FamilyId = bomb.MonsterBombTemplate?.Template?.Id ?? 0,
                    BindingTemplateId = bomb.MonsterBombTemplate?.Id ?? 0,
                    CellId = bomb.Cell.Id,
                    IsCarried = bomb.IsCarried()
                })
                .ToArray();
            var matchingBinding = existing
                .Where(bomb => bomb.FamilyId == monsterId.Value)
                .Select(bomb => bomb.BindingTemplateId)
                .FirstOrDefault();
            var projected = existing.Concat(new[]
            {
                new RoublardTacticalBombState
                {
                    Id = double.MinValue,
                    FamilyId = monsterId.Value,
                    BindingTemplateId = matchingBinding,
                    CellId = cell.Id
                }
            }).ToArray();
            var wallIds = RoublardTacticalEvaluator.GetWallCellIds(projected);
            if (wallIds.Length == 0)
                return false;

            var enemyIds = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => enemy.Cell.Id);
            var protectedIds = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Select(ally => ally.Cell.Id)
                .Concat(projectedCasterCell != null
                    ? new[] { projectedCasterCell.Id }
                    : new short[0]);
            // A spell being known and affordable is not an immediate Botte or
            // Aimantation payoff.  The control center must already resolve to
            // an enemy entry through the current wall network; otherwise a
            // first wall can be placed and the planned turn can move away
            // without ever using the displacement that justified it.
            var enemyAdjacentToWall = enemyIds.Any(enemyId => wallIds.Any(wallId =>
                new MapPoint(enemyId).ManhattanDistanceTo(new MapPoint(wallId)) == 1));
            var canExecuteDisplacement = enemyAdjacentToWall
                && RoublardBombAdvisor.CanPayDisplacementAfterCost(ctx, 3)
                && new[] { 13434, 13437 }
                    .Where(spellId => ctx.Fighter.GetSpell(spellId) != null)
                    .Any(spellId => RoublardWallControlGeometry
                        .SelectEnemyEntryCells(ctx, spellId)
                        .Any());
            return RoublardTacticalEvaluator.EvaluateWallCreation(
                wallIds,
                projected.Select(bomb => bomb.CellId),
                enemyIds,
                protectedIds,
                canExecuteDisplacement).Accepted;
        }

        private static bool WouldCreateBombWall(AdventurerContext ctx, int? desiredMonsterId, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null || !desiredMonsterId.HasValue)
                return false;

            var point = new MapPoint(cell);
            return ctx.Fighter.Bombs
                .Where(bomb => IsMatchingBomb(bomb, desiredMonsterId))
                .Any(bomb =>
                {
                    var dist = point.ManhattanDistanceTo(bomb.Position.Point);
                    return dist > SummonedBomb.WallMinSize
                        && dist <= SummonedBomb.WallMaxSize + 1
                        && point.IsOnSameLine(bomb.Position.Point)
                        && ctx.Fighter.Bombs.All(other => other == bomb
                            || other == null
                            || !IsMatchingBomb(other, desiredMonsterId)
                            || !other.Position.Point.IsBetween(point, bomb.Position.Point));
                });
        }

        private static bool BombThreatensEnemy(AdventurerContext ctx, Cell cell)
        {
            return DistanceToNearestEnemy(ctx, cell) >= 0
                && DistanceToNearestEnemy(ctx, cell) <= SummonedBomb.ExplosionZone;
        }

        private static bool IsMatchingBomb(SummonedBomb bomb, int? monsterId)
        {
            return bomb != null
                && bomb.IsAlive()
                && monsterId.HasValue
                && bomb.MonsterBombTemplate != null
                && bomb.MonsterBombTemplate.Template != null
                && bomb.MonsterBombTemplate.Template.Id == monsterId.Value;
        }

        private static bool IsExistingWallCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Bombs == null || cell == null)
                return false;

            var bombs = ctx.Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive())
                .ToArray();
            for (var i = 0; i < bombs.Length; i++)
            {
                for (var j = i + 1; j < bombs.Length; j++)
                {
                    if (!bombs[i].IsBoundWith(bombs[j]))
                        continue;

                    if (bombs[i].Position.Point
                        .GetCellsOnLineBetween(bombs[j].Position.Point)
                        .Any(point => point.CellId == cell.Id))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static bool ShouldReserveRoublabotSetup(AdventurerContext ctx)
        {
            return ctx?.Fighter?.GetSpell(13429) != null && HasRoublabotWallPayoff(ctx);
        }

        internal static bool IsRoublabotTemporarilyUnavailable(AdventurerContext ctx)
        {
            var spell = ctx?.Fighter?.GetSpell(13429);
            return spell?.CurrentSpellLevel != null
                && !ctx.Fighter.SpellHistory.CanCastSpell(spell.CurrentSpellLevel);
        }

        private static bool HasRoublabotWallPayoff(AdventurerContext ctx)
        {
            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            // The generic movable-enemy snapshot starts from free cells beside
            // the wall. In the Roublabot push/pull cases the useful destination
            // is the wall itself, so that snapshot can be empty even though an
            // enemy is already beside the wall. Keep that exact setup alive
            // during Roublabot's initial cooldown; the candidate generator and
            // advisor still validate the precise summon alignment next turn.
            var enemyBesideWall = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Any(enemy => snapshot.WallCells.Any(wall =>
                    enemy.Position.Point.IsAdjacentTo(new MapPoint(wall))));
            if (snapshot.ActiveBombs < 2
                || snapshot.WallCells.Length == 0
                || !enemyBesideWall)
                return false;

            var hasBotteEntry = ctx.Fighter.GetSpell(13434) != null
                && RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, 13434).Any();
            var hasAimantationEntry = ctx.Fighter.GetSpell(13437) != null
                && RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, 13437).Any();
            return !hasBotteEntry && !hasAimantationEntry;
        }

        private static bool IsBombSpell(int spellId)
        {
            return spellId == 13444 || spellId == 13471
                || spellId == 13435 || spellId == 13474
                || spellId == 13436 || spellId == 13478
                || spellId == 13491 || spellId == 13486;
        }

        internal static bool Is273BombSpell(int spellId)
        {
            return IsBombSpell(spellId);
        }

        internal static bool Is273DetonationSpell(int spellId)
        {
            return IsDetonationSpell(spellId);
        }

        private static bool IsBombMovementSpell(int spellId)
        {
            return spellId == 13434 || spellId == 13437 || spellId == 13439 || spellId == 13480;
        }

        private static bool IsOwnedBombTargetSpell(int spellId)
        {
            return IsDetonationSpell(spellId) || spellId == 13439 || spellId == 13441 || spellId == 13445;
        }

        private static bool IsDetonationSpell(int spellId)
        {
            return spellId == 13432 || spellId == 13470;
        }

        private static bool EntourloupeWouldHitSelfOrAlly(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var movedBomb = candidate?.Target as SummonedBomb;
            if (ctx?.Fighter?.Bombs == null || movedBomb?.Cell == null || ctx.Fighter.Cell == null)
                return true;

            var bombDestination = candidate.MoveCell ?? ctx.Fighter.Cell;
            var casterDestination = movedBomb.Cell;
            var projectedWallIds = new HashSet<short>();
            var bombs = ctx.Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .ToArray();
            for (var firstIndex = 0; firstIndex < bombs.Length; firstIndex++)
            for (var secondIndex = firstIndex + 1; secondIndex < bombs.Length; secondIndex++)
            {
                if (bombs[firstIndex].MonsterBombTemplate != bombs[secondIndex].MonsterBombTemplate)
                    continue;

                var firstCell = bombs[firstIndex] == movedBomb ? bombDestination : bombs[firstIndex].Cell;
                var secondCell = bombs[secondIndex] == movedBomb ? bombDestination : bombs[secondIndex].Cell;
                var firstPoint = new MapPoint(firstCell);
                var secondPoint = new MapPoint(secondCell);
                var distance = firstPoint.ManhattanDistanceTo(secondPoint);
                if (!firstPoint.IsOnSameLine(secondPoint)
                    || distance <= SummonedBomb.WallMinSize
                    || distance > SummonedBomb.WallMaxSize + 1)
                {
                    continue;
                }

                foreach (var point in firstPoint.GetCellsOnLineBetween(secondPoint))
                    if (point != null && point.CellId != firstCell.Id && point.CellId != secondCell.Id)
                        projectedWallIds.Add(point.CellId);
            }

            var allyCells = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally != ctx.Fighter && ally.IsAlive() && ally.Cell != null)
                .Select(ally => ally.Cell.Id);
            return RoublardMechanicDecision.IsUnsafeEntourloupe(
                projectedWallIds,
                casterDestination.Id,
                allyCells);
        }

        private static int? GetBombMonsterId(int spellId)
        {
            switch (spellId)
            {
                case 13444:
                case 13471:
                    return (int)MonsterIdEnum.EXPLOBOMBE;
                case 13435:
                case 13474:
                    return (int)MonsterIdEnum.TORNABOMBE;
                case 13436:
                case 13478:
                    return (int)MonsterIdEnum.BOMBE_A_EAU;
                case 13491:
                case 13486:
                    return (int)MonsterIdEnum.SISMOBOMBE;
                default:
                    return null;
            }
        }

        private static int GetPreferredBombSpell(AdventurerContext ctx, AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Air:
                    if (ShouldUseResilientBombVariant(ctx, 13435, 13474))
                        return 13474;
                    return 13435;
                case AdventurerElement.Water:
                    if (ShouldUseResilientBombVariant(ctx, 13436, 13478))
                        return 13478;
                    return 13436;
                case AdventurerElement.Earth:
                    if (ShouldUseResilientBombVariant(ctx, 13491, 13486))
                        return 13486;
                    return 13491;
                case AdventurerElement.Fire:
                default:
                    if (ShouldUseResilientBombVariant(ctx, 13444, 13471))
                        return 13471;
                    return 13444;
            }
        }

        private static bool ShouldUseResilientBombVariant(AdventurerContext ctx, int baseSpellId, int resilientSpellId)
        {
            return ctx?.Fighter?.GetSpell(baseSpellId) == null
                && ctx?.Fighter?.GetSpell(resilientSpellId) != null;
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx == null || cell == null || ctx.Enemies == null)
                return -1;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? -1 : distances.Min();
        }
    }
}
