using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class SadidaAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int InfectedState = 259;
        private const int PoisonedState = 263;
        private const int MonteeDeSeve = 13563;
        private const int BasicTree = 13519;
        private const int LeafyTree = 13560;
        private static readonly HashSet<int> InfectedSetupSpells = new HashSet<int> { 13516, 13533, 13562 };
        private static readonly HashSet<int> FolleSpells = new HashSet<int> { 13564, 13515 };
        private static readonly HashSet<int> TreeSummonSpells = new HashSet<int> { BasicTree, LeafyTree };
        private static readonly HashSet<int> TreeTargetSpells = new HashSet<int> { 13530, 13534, 13565 };
        private static readonly HashSet<int> TreeSpells = new HashSet<int> { 13519, 13530, 13534, 13560, 13565 };
        private static readonly HashSet<int> TreeReplacementDollSpells = new HashSet<int> { 13564, 13561, 13567, 13573, 13578 };
        private static readonly HashSet<int> DirectDollSummonSpells = new HashSet<int> { 13515, 13526, 13522, 13523, 13520 };
        private static readonly HashSet<int> BlockingSummons = new HashSet<int> { 13526, 13561 };
        private static readonly HashSet<int> DirectPressureSummons = new HashSet<int> { 13522, 13567 };
        private static readonly HashSet<int> HealSummons = new HashSet<int> { 13523, 13573 };
        private static readonly HashSet<int> MpControlSummons = new HashSet<int> { 13520, 13578 };
        private static readonly HashSet<int> InfectedPayoffSpells = new HashSet<int> { 13568, 13521, 13527, 13528, 13575, 13576 };
        private static readonly HashSet<int> MpControlSpells = new HashSet<int> { 13518, 13575, 13571 };
        private static readonly HashSet<int> DebuffSpells = new HashSet<int> { 13521 };
        private static readonly HashSet<int> HealSpells = new HashSet<int> { 13525, 13532, 13572 };
        private static readonly HashSet<int> FallbackDamageSpells = new HashSet<int>
        {
            13516, 13521, 13528, 13563, 13574, 13568, 13577, 13529,
            13533, 13562, 13575, 13571, 13527, 14393, 14396, 13524,
            13518, 13576, 13531, 13517, 13559, 13569, 13570
        };

        public SadidaAdventurerPolicy()
            : base(PlayableBreedEnum.Sadida, "Sadida space control policy", 4, 6, false, 8d, 16d, 5d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter?.Fight?.Map == null)
                return null;

            if (FolleSpells.Contains(spellId) && DirectDollSummonSpells.Contains(spellId))
            {
                var normalTargets = CountLivingEnemies(ctx) >= 2
                    ? SelectSummonCells(ctx, 4)
                    : Enumerable.Empty<Cell>();
                var decision = EvaluateCandidateExposure(
                    ctx,
                    spellId,
                    normalTargets.Any());
                return SelectCandidateTargets(
                    decision,
                    normalTargets,
                    OrderCellProbeTargets(ctx),
                    cell => IsFreeLegalCellProbe(ctx, spellId, cell));
            }

            if (TreeSummonSpells.Contains(spellId))
            {
                var knowsBasicTree = ctx.Fighter.Spells != null && ctx.Fighter.Spells.ContainsKey(BasicTree);
                var canSummon = ctx.Fighter.CanSummon();
                var normalTargets = IsTreeProfile(ctx)
                    ? SadidaTremblementRuntimeAdapter.OrderTremblementTreeCells(ctx)
                        .Where(cell => SadidaTacticalEvaluator.ShouldOfferFireTree(
                            spellId,
                            knowsBasicTree,
                            canSummon,
                            SadidaTremblementRuntimeAdapter.CountNewlyCoveredEnemies(ctx, cell)))
                    : SadidaTremblementRuntimeAdapter.OrderTremblementTreeCells(ctx)
                        .Where(cell => ctx.DominantElement != AdventurerElement.Air
                            && ShouldOfferTreeAnchor(
                                spellId,
                                HasOwnedTree(ctx),
                                knowsBasicTree));
                var decision = EvaluateCandidateExposure(
                    ctx,
                    spellId,
                    normalTargets.Any());
                return SelectCandidateTargets(
                    decision,
                    normalTargets,
                    OrderCellProbeTargets(ctx),
                    cell => IsFreeLegalCellProbe(ctx, spellId, cell));
            }

            if (DirectDollSummonSpells.Contains(spellId))
                return SelectSummonCells(ctx, 3);

            return null;
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || semantic == null)
                return null;

            if (spellId == SadidaAirMechanicRuntimeAdapter.InoculationSpellId)
            {
                var normalTargets = SadidaAirMechanicRuntimeAdapter
                    .OrderInoculationTargets(ctx);
                return SelectCandidateTargets(
                    EvaluateCandidateExposure(
                        ctx,
                        spellId,
                        normalTargets.Length > 0),
                    normalTargets,
                    OrderActorProbeTargets(ctx, spellId),
                    actor => actor != null && actor.IsAlive());
            }

            if (spellId == 13525)
            {
                var normalTargets = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && ally.Id != ctx.Fighter.Id
                        && MissingHp(ally) >= 120)
                    .OrderByDescending(MissingHp)
                    .ThenBy(ally => ally.Id)
                    .ToList();
                return SelectCandidateTargets(
                    EvaluateCandidateExposure(ctx, spellId, normalTargets.Any()),
                    normalTargets,
                    OrderActorProbeTargets(ctx, spellId),
                    actor => actor != null && actor.IsAlive());
            }

            if (spellId == 13532)
            {
                var normalTargets = HasMeaningfulHealNeed(ctx)
                    ? (ctx.Allies ?? Enumerable.Empty<FightActor>())
                        .Where(ally => IsOwnedSadidaTree(ctx, ally))
                        .OrderBy(ally => ally.Id)
                        .ToList()
                    : new List<FightActor>();
                return SelectCandidateTargets(
                    EvaluateCandidateExposure(ctx, spellId, normalTargets.Any()),
                    normalTargets,
                    OrderActorProbeTargets(ctx, spellId),
                    actor => actor != null && actor.IsAlive());
            }

            if (IsTreeTransformationSpell(spellId) || TreeTargetSpells.Contains(spellId))
            {
                var normalTargets = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => IsOwnedSadidaTree(ctx, ally))
                    .OrderBy(ally => ally.Id)
                    .ToList();
                return SelectCandidateTargets(
                    EvaluateCandidateExposure(ctx, spellId, normalTargets.Any()),
                    normalTargets,
                    OrderActorProbeTargets(ctx, spellId),
                    actor => actor != null && actor.IsAlive());
            }

            if (semantic.IsOffensive
                || semantic.IsControl
                || semantic.IsDebuff
                || InfectedSetupSpells.Contains(spellId)
                || InfectedPayoffSpells.Contains(spellId)
                || MpControlSpells.Contains(spellId)
                || FallbackDamageSpells.Contains(spellId))
            {
                return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => ScoreEnemyTarget(ctx, enemy, spellId, semantic))
                    .ThenBy(enemy => enemy.Id)
                    .ToList();
            }

            if (HealSpells.Contains(spellId) || semantic.IsHeal)
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive())
                    .OrderByDescending(ally => MissingHp(ally))
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            var elementDecision = SadidaTacticalEvaluator.EvaluateDamageCandidate(
                EvaluateLearnedElementRoute(ctx),
                ctx.DominantElement,
                candidate.Semantic,
                IsLethal(candidate),
                HasCastableDominantDamageThisTurn(ctx));
            if (!elementDecision.Accepted)
            {
                reason = elementDecision.Reason;
                return true;
            }

            if (candidate.SpellId == SadidaAirMechanicRuntimeAdapter.SecousseSpellId
                || candidate.SpellId == SadidaAirMechanicRuntimeAdapter.InoculationSpellId)
            {
                var airDecision = SadidaAirMechanicRuntimeAdapter.EvaluateCandidate(
                    ctx,
                    candidate);
                if (!airDecision.Accepted)
                {
                    reason = airDecision.Reason;
                    return true;
                }

                SadidaAirMechanicCandidateAdapter.TryApply(
                    candidate,
                    airDecision);
            }

            if (candidate.SpellId == SadidaTremblementCandidateAdapter.TremblementSpellId)
            {
                var tremblementDecision = SadidaTremblementRuntimeAdapter.EvaluateCandidate(
                    ctx,
                    candidate);
                if (!tremblementDecision.Accepted)
                {
                    reason = tremblementDecision.Reason;
                    return true;
                }

                SadidaTremblementCandidateAdapter.TryApply(
                    candidate,
                    tremblementDecision);
            }

            if (TreeSummonSpells.Contains(candidate.SpellId))
            {
                var hasAirSetupProof = SadidaAirMechanicCandidateAdapter
                    .HasLeafyTreeSetupProof(ctx, candidate);
                if (ctx.DominantElement == AdventurerElement.Air
                    && !hasAirSetupProof)
                {
                    reason = "sadida Air tree setup needs a concrete leafy-tree follow-up";
                    return true;
                }

                if (!hasAirSetupProof && !IsTreeProfile(ctx)
                    && !ShouldOfferTreeAnchor(
                        candidate.SpellId,
                        HasOwnedTree(ctx),
                        ctx.Fighter.Spells != null
                            && ctx.Fighter.Spells.ContainsKey(BasicTree)))
                {
                    reason = "sadida tree anchor is not the canonical available tree";
                    return true;
                }

                if (!hasAirSetupProof && IsTreeProfile(ctx))
                {
                    var knowsBasicTree = ctx.Fighter.Spells != null && ctx.Fighter.Spells.ContainsKey(BasicTree);
                    var newlyCovered = SadidaTremblementRuntimeAdapter
                        .CountNewlyCoveredEnemies(ctx, candidate.CastCell);
                    if (!SadidaTacticalEvaluator.ShouldOfferFireTree(
                        candidate.SpellId,
                        knowsBasicTree,
                        ctx.Fighter.CanSummon(),
                        newlyCovered))
                    {
                        reason = newlyCovered <= 0
                            ? "additional tree needs a new C3 enemy"
                            : "sadida uses one canonical tree anchor spell";
                        return true;
                    }
                }
            }
            if (FolleSpells.Contains(candidate.SpellId)
                && (CountLivingEnemies(ctx) < 2 || HasOwnedFolle(ctx)))
            {
                reason = CountLivingEnemies(ctx) < 2
                    ? "folle requires at least two living enemies"
                    : "folle already exists";
                return true;
            }

            if (candidate.SpellId == 13521 && !HasMeaningfulBuff(candidate.Target) && !IsInfected(candidate.Target))
            {
                reason = "insolente has no debuff or infected value";
                return true;
            }

            if (candidate.SpellId == 13525
                && candidate.Target != null
                && IsFriendly(ctx, candidate.Target)
                && (candidate.Target.Id == ctx.Fighter.Id || MissingHp(candidate.Target) < 120))
            {
                reason = candidate.Target.Id == ctx.Fighter.Id
                    ? "soothing bramble cannot self target"
                    : "soothing heal is too small";
                return true;
            }

            if (candidate.SpellId == 13525
                && candidate.Target != null
                && !IsFriendly(ctx, candidate.Target))
            {
                reason = "soothing bramble is only useful as heal";
                return true;
            }

            if (candidate.SpellId == 13530
                && !IsOwnedSadidaTree(ctx, candidate.Target))
            {
                reason = "puissance sylvestre needs an owned tree";
                return true;
            }

            if (candidate.SpellId == 13530
                && HasSpellBuff(ctx, candidate.Target, 13530))
            {
                reason = "puissance sylvestre is already active on this tree";
                return true;
            }

            if (candidate.SpellId == 13532
                && (!IsOwnedSadidaTree(ctx, candidate.Target) || !HasMeaningfulHealNeed(ctx)))
            {
                reason = "natural gift needs owned tree and missing ally hp";
                return true;
            }

            if (candidate.SpellId == 13533 && candidate.Target != null && candidate.TargetLifePoints <= Math.Max(120, candidate.EstimatedDamage))
            {
                reason = "poison target will not live long enough";
                return true;
            }

            if ((BlockingSummons.Contains(candidate.SpellId) || HealSummons.Contains(candidate.SpellId) || MpControlSummons.Contains(candidate.SpellId))
                && HasNoUrgentSummonNeed(ctx, candidate.SpellId)
                && !HasOwnedFolle(ctx))
            {
                reason = "folle before alternate doll";
                return true;
            }

            if (candidate.SpellId == 13529 && !IsTreeProfile(ctx))
            {
                reason = "vent empoisonne is not generic setup";
                return true;
            }

            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var score = 0d;
            var target = candidate.Target;
            var infectedEnemies = CountInfectedEnemies(ctx);

            if (candidate.SpellId == MonteeDeSeve
                && ctx.DominantElement == AdventurerElement.Water
                && ctx.Fighter != null
                && MissingHp(ctx.Fighter) >= Math.Max(200, ctx.Fighter.MaxLifePoints / 10))
            {
                // Montee de Seve damages the enemy and heals its caster. The
                // generic heal score looks at the targeted actor, so it cannot
                // value this self sustain correctly.
                candidate.Priority = AdventurerCandidatePriority.StrongImmediate;
                score += Math.Min(MissingHp(ctx.Fighter), Math.Max(candidate.EstimatedHeal, candidate.EstimatedDamage / 2d));
            }

            if (InfectedSetupSpells.Contains(candidate.SpellId) && !IsInfected(target))
                score += infectedEnemies == 0 ? 90d : 34d;

            if (FolleSpells.Contains(candidate.SpellId))
            {
                if (CountLivingEnemies(ctx) >= 2 && !HasOwnedFolle(ctx))
                {
                    if (SadidaTacticalEvaluator.ShouldDeferFolleForFireTremblement(
                        ctx.DominantElement,
                        HasOwnedTree(ctx),
                        SadidaTremblementRuntimeAdapter.CountExistingTremblementHits(ctx)))
                    {
                        score -= 80d;
                    }
                    else
                    {
                        candidate.Priority = AdventurerCandidatePriority.Emergency;
                        candidate.AllowLowPayoffMove = true;
                        score += 1000d;
                    }
                }
                else
                {
                    score -= 80d;
                }
            }

            if (InfectedPayoffSpells.Contains(candidate.SpellId) && IsInfected(target))
                score += 50d + infectedEnemies * 18d;

            if (MpControlSpells.Contains(candidate.SpellId))
            {
                score += 24d + Math.Max(0, candidate.TargetMP) * 6d;
                if (IsNearFighterOrAlly(ctx, target, 4))
                    score += 24d;
                if (IsInfected(target))
                    score += 22d;
            }

            if (DebuffSpells.Contains(candidate.SpellId))
                score += HasMeaningfulBuff(target) ? 58d : -18d;

            if (HealSpells.Contains(candidate.SpellId) || candidate.IsHeal)
                score += Math.Min(candidate.EstimatedHeal, MissingHp(target)) * 1.2d;

            if (TreeSpells.Contains(candidate.SpellId))
            {
                score += 36d;
                if (IsTreeProfile(ctx) && candidate.CastCell != null)
                {
                    score += SadidaTremblementRuntimeAdapter
                        .CountEnemiesInTremblementPulse(ctx, candidate.CastCell) * 40d;
                }
            }

            if (BlockingSummons.Contains(candidate.SpellId))
                score += HasMeleeThreat(ctx) ? 35d : -24d;

            if (HealSummons.Contains(candidate.SpellId))
                score += HasLowHpAlly(ctx) ? 42d : -18d;

            if (MpControlSummons.Contains(candidate.SpellId))
                score += HasMobileEnemy(ctx) ? 38d : -16d;

            if (FallbackDamageSpells.Contains(candidate.SpellId) && infectedEnemies == 0)
                score += 8d;

            if (candidate.IsDamage && IsLethal(candidate))
                score += 80d;

            return score;
        }

        internal static IEnumerable<T> SelectCandidateTargets<T>(
            SadidaCandidateExposureDecision decision,
            IEnumerable<T> normalTargets,
            IEnumerable<T> probeTargets,
            Func<T, bool> isValidProbe)
        {
            if (decision == null
                || decision.CandidateExposure == SadidaCandidateExposure.NormalTargets)
            {
                return normalTargets ?? Enumerable.Empty<T>();
            }

            return (probeTargets ?? Enumerable.Empty<T>())
                .Where(target => isValidProbe == null || isValidProbe(target))
                .Take(1)
                .ToArray();
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (InfectedSetupSpells.Contains(candidate.SpellId) && !IsInfected(candidate.Target))
                return "infect_setup";
            if (InfectedPayoffSpells.Contains(candidate.SpellId) && IsInfected(candidate.Target))
                return "infect_spread";
            if (FolleSpells.Contains(candidate.SpellId))
                return "folle_priority";
            if (MpControlSpells.Contains(candidate.SpellId) || candidate.IsControl)
                return "pm_control";
            if (DebuffSpells.Contains(candidate.SpellId) || candidate.IsDebuff)
                return "debuff";
            if (HealSpells.Contains(candidate.SpellId) || candidate.IsHeal)
                return "heal";
            if (TreeSpells.Contains(candidate.SpellId))
                return IsTreeProfile(ctx) ? "tree_c3_cover" : "tree_anchor";
            if (candidate.IsSummon)
                return "summon_fallback";
            return "fallback_damage";
        }

        private static IEnumerable<Cell> SelectSummonCells(AdventurerContext ctx, int enemyInfluenceDistance)
        {
            var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList();
            var origin = ctx.Fighter.Position.Point;

            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !BlocksAlly(ctx, cell)
                    && DistanceToNearestEnemy(enemies, cell) <= enemyInfluenceDistance)
                .OrderBy(cell => DistanceToNearestEnemy(enemies, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToList();
        }

        private static double ScoreEnemyTarget(AdventurerContext ctx, FightActor enemy, int spellId, SpellSemantic semantic)
        {
            if (enemy == null)
                return 0d;

            var score = semantic != null ? (double)semantic.TotalAverageDamage : 0d;
            if (IsInfected(enemy))
                score += InfectedPayoffSpells.Contains(spellId) ? 70d : 20d;
            if (InfectedSetupSpells.Contains(spellId) && !IsInfected(enemy))
                score += 65d;
            if (MpControlSpells.Contains(spellId))
                score += enemy.MP * 8d;
            if (IsNearFighterOrAlly(ctx, enemy, 4))
                score += 18d;
            if (enemy.LifePoints > 0 && score >= enemy.LifePoints)
                score += 80d;

            return score;
        }

        private static bool IsTreeProfile(AdventurerContext ctx)
        {
            return ctx != null && ctx.DominantElement == AdventurerElement.Fire;
        }

        internal static bool IsTreeTransformationSpell(int spellId)
        {
            return TreeReplacementDollSpells.Contains(spellId);
        }

        internal static bool ShouldOfferTreeAnchor(int spellId, bool hasOwnedTree, bool knowsBasicTree)
        {
            if (hasOwnedTree)
                return false;

            return spellId == BasicTree || (spellId == LeafyTree && !knowsBasicTree);
        }

        private static bool HasOwnedTree(AdventurerContext ctx)
        {
            return HasOwnedSummon(ctx, SadidaSummonIdentity.IsTreeMonsterId);
        }

        private static SadidaCandidateExposureDecision EvaluateCandidateExposure(
            AdventurerContext ctx,
            int spellId,
            bool hasNormalTarget)
        {
            return SadidaTacticalEvaluator.EvaluateCandidateExposure(
                new SadidaCandidateExposureSnapshot
                {
                    SpellId = spellId,
                    DominantElement = ctx?.DominantElement
                        ?? AdventurerElement.Unknown,
                    LivingEnemyCount = CountLivingEnemies(ctx),
                    HasNormalTarget = hasNormalTarget,
                    HasOwnedTree = HasOwnedTree(ctx),
                    HasMeaningfulHealNeed = HasMeaningfulHealNeed(ctx)
                });
        }

        private static IEnumerable<Cell> OrderCellProbeTargets(
            AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            var map = fighter?.Fight?.Map;
            if (fighter?.Cell == null || map?.Cells == null)
                return Enumerable.Empty<Cell>();

            var origin = fighter.Position.Point;
            return map.Cells
                .Where(cell => cell != null)
                .OrderBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id);
        }

        private static bool IsFreeLegalCellProbe(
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
                || !fight.IsCellFree(cell))
            {
                return false;
            }

            return fighter.CanCastSpell(
                new SpellCastInformations(fighter, spell, cell)
                {
                    Silent = true
                }) == SpellCastResult.OK;
        }

        private static IEnumerable<FightActor> OrderActorProbeTargets(
            AdventurerContext ctx,
            int spellId)
        {
            if (spellId == 13525
                || spellId == SadidaAirMechanicRuntimeAdapter.InoculationSpellId)
            {
                return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(actor => actor != null && actor.IsAlive())
                    .OrderBy(actor => actor.Id)
                    .Take(1);
            }

            return new FightActor[] { ctx?.Fighter }
                .Concat(ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive())
                .GroupBy(actor => actor.Id)
                .Select(group => group.First())
                .OrderBy(actor => actor.Id)
                .Take(1);
        }

        private static bool HasImmediateTreeNeed(AdventurerContext ctx)
        {
            return HasLowHpAlly(ctx) && IsTreeProfile(ctx);
        }

        private static bool HasNoUrgentSummonNeed(AdventurerContext ctx, int spellId)
        {
            if (BlockingSummons.Contains(spellId))
                return !HasMeleeThreat(ctx);
            if (HealSummons.Contains(spellId))
                return !HasLowHpAlly(ctx);
            if (MpControlSummons.Contains(spellId))
                return !HasMobileEnemy(ctx);
            return true;
        }

        private static bool HasOwnedFolle(AdventurerContext ctx)
        {
            return HasOwnedSummon(ctx, SadidaSummonIdentity.IsFolleMonsterId);
        }

        private static int CountLivingEnemies(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null && enemy.IsAlive());
        }

        private static bool HasOwnedSummon(AdventurerContext ctx, System.Func<int, bool> matchesMonsterId)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Summoner == ctx.Fighter
                        && summon.Monster != null
                        && matchesMonsterId(summon.Monster.MonsterId));
        }

        private static int CountInfectedEnemies(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null && enemy.IsAlive() && IsInfected(enemy));
        }

        private static bool IsInfected(FightActor actor)
        {
            return actor != null && (actor.HasState(InfectedState) || actor.HasState(PoisonedState));
        }

        private static bool IsFriendly(AdventurerContext ctx, FightActor actor)
        {
            return actor != null && ctx?.Enemies != null && !ctx.Enemies.Contains(actor);
        }

        private static bool HasMeaningfulBuff(FightActor actor)
        {
            return actor != null && actor.GetBuffs(entry => !(entry is StateBuff) && entry.Duration > 0).Any();
        }

        private static bool HasSpellBuff(AdventurerContext ctx, FightActor target, int spellId)
        {
            return ctx != null
                && target != null
                && target.GetBuffs(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.Id == spellId).Any();
        }

        private static bool HasMeleeThreat(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.MP >= 3
                    && IsNearFighterOrAlly(ctx, enemy, 4));
        }

        private static bool HasMobileEnemy(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive() && enemy.MP >= 3);
        }

        private static bool HasLowHpAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0
                    && ally.LifePoints / (double)ally.MaxLifePoints <= 0.45d);
        }

        private static bool HasMeaningfulHealNeed(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && MissingHp(ally) >= 120);
        }

        private static bool IsOwnedSadidaTree(AdventurerContext ctx, FightActor actor)
        {
            var summon = actor as SummonedMonster;
            return summon != null
                && ctx?.Fighter != null
                && summon.Summoner == ctx.Fighter
                && SadidaSummonIdentity.IsTree(summon);
        }

        private static bool IsNearFighterOrAlly(AdventurerContext ctx, FightActor enemy, int distance)
        {
            if (enemy?.Cell == null)
                return false;

            if (ctx?.Fighter?.Cell != null && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= distance)
                return true;

            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && enemy.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= distance);
        }

        private static bool BlocksAlly(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Allies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return ctx.Allies.Any(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static int DistanceToNearestEnemy(IEnumerable<FightActor> enemies, Cell cell)
        {
            if (cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = (enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }

        private static int MissingHp(FightActor actor)
        {
            return actor == null ? 0 : Math.Max(0, actor.MaxLifePoints - actor.LifePoints);
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }

        private static bool HasCastableDominantDamageThisTurn(AdventurerContext ctx)
        {
            if (ctx == null)
                return false;

            if (ctx.DominantElement != AdventurerElement.Fire)
            {
                var route = EvaluateLearnedElementRoute(ctx);
                return (route?.DominantDamageSpellIds ?? new int[0])
                    .Any(spellId => CanCastSpellThisTurn(ctx, spellId)
                        && HasEnemyInSpellReach(ctx, spellId, null));
            }

            if (SadidaTremblementRuntimeAdapter.CountExistingTremblementHits(ctx) > 0
                && CanCastSpellThisTurn(ctx, SadidaTremblementCandidateAdapter.TremblementSpellId))
            {
                return true;
            }

            if (CanCastSpellThisTurn(ctx, 13518) && HasEnemyInSpellReach(ctx, 13518, null))
                return true;

            return CanCastSpellThisTurn(ctx, 13533)
                && HasEnemyInSpellReach(
                    ctx,
                    13533,
                    enemy => !enemy.HasState(PoisonedState)
                        && enemy.LifePoints > 120);
        }

        private static bool CanCastSpellThisTurn(AdventurerContext ctx, int spellId)
        {
            var spell = ctx?.Fighter?.GetSpell(spellId);
            var level = spell?.CurrentSpellLevel;
            if (level == null || ctx.Fighter.AP < level.ApCost)
                return false;

            return ctx.Fighter.SpellHistory == null
                || ctx.Fighter.SpellHistory.CanCastSpell(level);
        }

        private static bool HasEnemyInSpellReach(
            AdventurerContext ctx,
            int spellId,
            Func<FightActor, bool> extra)
        {
            var level = ctx?.Fighter?.GetSpell(spellId)?.CurrentSpellLevel;
            if (level == null || ctx.Fighter.Cell == null)
                return false;

            var reach = (int)level.Range + Math.Max(0, ctx.Fighter.MP);
            var origin = new MapPoint(ctx.Fighter.Cell);
            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && origin.ManhattanDistanceTo(new MapPoint(enemy.Cell)) <= (uint)reach
                    && origin.ManhattanDistanceTo(new MapPoint(enemy.Cell)) >= level.MinRange
                    && (extra == null || extra(enemy)));
        }

        private static SadidaElementRoute EvaluateLearnedElementRoute(
            AdventurerContext ctx)
        {
            return SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = ctx?.Fighter?.Level ?? 0,
                    RequestedElement = ctx?.DominantElement
                        ?? AdventurerElement.Unknown,
                    LearnedSpells = (ctx?.Fighter?.CompanionSpell
                            ?? new List<Stump.Server.WorldServer.Game.Spells.Spell>())
                        .Where(spell => spell?.CurrentSpellLevel != null)
                        .Select(SpellSemanticCache.Get)
                        .Where(semantic => semantic != null)
                        .ToArray()
                });
        }
    }
}
