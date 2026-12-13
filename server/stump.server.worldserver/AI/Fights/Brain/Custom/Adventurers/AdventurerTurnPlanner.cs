using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Chooses one movement origin and the complete spell sequence that will
    /// be executed from it. It never mixes actions prepared from two cells.
    /// </summary>
    public sealed class AdventurerTurnPlanner
    {
        private const int MaximumActionsPerPlan = 8;
        private const int MaximumCandidatesPerCell = 24;
        public const int MaximumSearchNodes = 6000;

        public int LastExploredNodeCount { get; private set; }

        public bool LastSearchTruncated { get; private set; }

        public AdventurerTurnPlan BuildPlan(
            IEnumerable<AdventurerCandidate> candidates,
            int availableAp,
            int availableMp,
            IDictionary<int, int> initialCastsBySpell = null,
            IDictionary<string, int> initialCastsByTarget = null,
            Func<bool> shouldStop = null,
            bool preferSummonBeforeDamage = false)
        {
            if (availableAp < 0 || availableMp < 0)
                return null;

            if (shouldStop != null && shouldStop())
                return null;

            LastExploredNodeCount = 0;
            LastSearchTruncated = false;
            var supplied = (candidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null
                    && !candidate.IsRejected
                    && (candidate.ContractOutcome == null || candidate.ContractOutcome.HasMeaningfulOutcome)
                    && candidate.ApCost >= 0
                    && candidate.MovementCost >= 0
                    && candidate.MovementCost <= availableMp)
                .ToList();
            var potentialApGain = supplied
                .Where(candidate => SearchApCost(candidate) <= availableAp)
                .GroupBy(candidate => candidate.SpellId)
                .Sum(group => group.Max(SelfActionPointGain));
            var maximumAvailableAp = availableAp + potentialApGain;
            var usable = supplied
                .Where(candidate => SearchApCost(candidate) <= maximumAvailableAp)
                .ToList();

            if (shouldStop != null && shouldStop())
                return null;

            if (usable.Count == 0)
                return null;

            var preMoveActions = usable
                .Where(candidate => candidate.MoveCell == null && CanRunBeforeMovement(candidate))
                .ToArray();
            var maximumActionsPerPlan = Math.Max(MaximumActionsPerPlan, availableAp);
            AdventurerTurnPlan best = null;
            var exploredNodeCount = 0;
            var searchTruncated = false;
            foreach (var group in usable.GroupBy(MovementKey))
            {
                if (shouldStop != null && shouldStop())
                    return null;

                var groupCandidates = group.ToList();
                var moveCell = group.Key >= 0
                    ? groupCandidates.First(candidate => candidate.MoveCell != null).MoveCell
                    : null;
                if (group.Key >= 0)
                    groupCandidates.AddRange(preMoveActions);

                var orderedPool = OrderForExecution(groupCandidates.Distinct(), moveCell, preferSummonBeforeDamage)
                    .ThenBy(candidate => candidate.CastCellId)
                    .ToArray();
                if (orderedPool.Length > MaximumCandidatesPerCell)
                    searchTruncated = true;
                var pool = orderedPool
                    .Take(MaximumCandidatesPerCell)
                    .ToArray();
                if (pool.Length == 0)
                    continue;

                var movementCost = pool.Max(candidate => candidate.MovementCost);
                var actions = new List<AdventurerCandidate>();
                Search(
                    pool,
                    0,
                    availableAp,
                    movementCost,
                    moveCell,
                    actions,
                    initialCastsBySpell != null
                        ? new Dictionary<int, int>(initialCastsBySpell)
                        : new Dictionary<int, int>(),
                    initialCastsByTarget != null
                        ? new Dictionary<string, int>(initialCastsByTarget)
                        : new Dictionary<string, int>(),
                    maximumActionsPerPlan,
                    preferSummonBeforeDamage,
                    ref exploredNodeCount,
                    ref searchTruncated,
                    ref best,
                    shouldStop);
            }

            LastExploredNodeCount = exploredNodeCount;
            LastSearchTruncated = searchTruncated;
            if (searchTruncated && best != null)
                best = best.WithSearchTruncated();
            return best;
        }

        private static void Search(
            IReadOnlyList<AdventurerCandidate> pool,
            int index,
            int remainingAp,
            int movementCost,
            Cell moveCell,
            List<AdventurerCandidate> actions,
            IDictionary<int, int> castsBySpell,
            IDictionary<string, int> castsByTarget,
            int maximumActionsPerPlan,
            bool preferSummonBeforeDamage,
            ref int exploredNodeCount,
            ref bool searchTruncated,
            ref AdventurerTurnPlan best,
            Func<bool> shouldStop)
        {
            if (shouldStop != null && shouldStop())
                return;

            if (exploredNodeCount >= MaximumSearchNodes)
            {
                searchTruncated = true;
                return;
            }

            exploredNodeCount++;
            if (actions.Count > 0)
                Consider(actions, movementCost, moveCell, preferSummonBeforeDamage, ref best);

            if (index >= pool.Count || actions.Count >= maximumActionsPerPlan)
                return;

            for (var i = index; i < pool.Count; i++)
            {
                if (shouldStop != null && shouldStop())
                    return;

                var candidate = pool[i];
                var searchApCost = SearchApCost(candidate);
                if (searchApCost > remainingAp || !CanAdd(candidate, actions, castsBySpell, castsByTarget))
                    continue;

                actions.Add(candidate);
                Increment(castsBySpell, candidate.SpellId);
                var targetKey = TargetKey(candidate);
                Increment(castsByTarget, targetKey);
                Search(
                    pool,
                    CanRepeat(candidate) ? i : i + 1,
                    remainingAp - searchApCost + SelfActionPointGain(candidate),
                    movementCost,
                    moveCell,
                    actions,
                    castsBySpell,
                    castsByTarget,
                    maximumActionsPerPlan,
                    preferSummonBeforeDamage,
                    ref exploredNodeCount,
                    ref searchTruncated,
                    ref best,
                    shouldStop);
                Decrement(castsByTarget, targetKey);
                Decrement(castsBySpell, candidate.SpellId);
                actions.RemoveAt(actions.Count - 1);
            }
        }

        private static bool CanAdd(
            AdventurerCandidate candidate,
            ICollection<AdventurerCandidate> actions,
            IDictionary<int, int> castsBySpell,
            IDictionary<string, int> castsByTarget)
        {
            if (candidate == null)
                return false;

            if (actions.Any(action => action != null && action.RequiresImmediateReplan)
                || candidate.RequiresImmediateReplan && actions.Count > 0)
            {
                return false;
            }

            // A push, pull, advance or teleport changes the board used to build
            // every following candidate. Keep it as the last action of this
            // atomic plan, then let BreedRotationBook rebuild from the real state.
            if (actions.Any(ChangesActorPosition))
                return false;

            if (candidate.ApCost == 0 && actions.Contains(candidate))
                return false;

            if (IsZobalMask(candidate.SpellId)
                && actions.Any(action => action != null && IsZobalMask(action.SpellId)))
            {
                return false;
            }

            var semantic = candidate.Semantic;
            var maxPerTurn = semantic != null ? semantic.MaxCastPerTurn : 0;
            int spellCount;
            castsBySpell.TryGetValue(candidate.SpellId, out spellCount);
            if (candidate.IsSummon && spellCount >= 1)
                return false;
            if (spellCount >= 1 && HasSequenceCooldown(candidate))
                return false;
            if (maxPerTurn > 0 && spellCount >= maxPerTurn)
                return false;

            var maxPerTarget = semantic != null ? semantic.MaxCastPerTarget : 0;
            int targetCount;
            castsByTarget.TryGetValue(TargetKey(candidate), out targetCount);
            if (maxPerTarget > 0 && targetCount >= maxPerTarget)
                return false;

            return CanRepeat(candidate) || !actions.Contains(candidate);
        }

        private static bool CanRepeat(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.ApCost > 0
                && !candidate.RequiresImmediateReplan
                // Detonateur consumes its bomb target. A second cast planned
                // from the same snapshot always targets a dead actor.
                && candidate.SpellId != 13432
                && (candidate.IsDamage || candidate.IsHeal)
                && !candidate.IsSetup
                && !candidate.IsSummon
                && !ChangesActorPosition(candidate)
                && !HasSequenceCooldown(candidate);
        }

        private static bool HasSequenceCooldown(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.Semantic != null && candidate.Semantic.Cooldown > 0)
                return true;

            var level = candidate.Spell?.CurrentSpellLevel;
            return level != null
                && (level.MinCastInterval > 0 || level.GlobalCooldown != 0);
        }

        internal static bool ChangesActorPosition(AdventurerCandidate candidate)
        {
            if (candidate?.Semantic == null)
                return false;

            // A root spell can inherit Push/Pull/etc. from a sub-spell while
            // its flattened movement list stays empty. The capability flags
            // are the authoritative recursive contract for those casts.
            const SpellCapability boardPositionChanges =
                SpellCapability.Teleports
                | SpellCapability.Pushes
                | SpellCapability.Pulls
                | SpellCapability.Attracts
                | SpellCapability.Repels
                | SpellCapability.SwitchesPosition
                | SpellCapability.Carries
                | SpellCapability.Throws;

            return candidate.Semantic.Movements.Count > 0
                || candidate.Semantic.HasCapability(boardPositionChanges);
        }

        private static int SelfActionPointGain(AdventurerCandidate candidate)
        {
            if (candidate?.Semantic == null
                || !candidate.IsBuff
                || !candidate.TargetsCaster)
            {
                return 0;
            }

            return candidate.Semantic.Buffs
                .Where(buff => buff != null && buff.Type == BuffType.ActionPoints)
                .Sum(buff => Math.Max(0, buff.Value));
        }

        private static int SearchApCost(AdventurerCandidate candidate)
        {
            return candidate == null
                ? 0
                : candidate.ApCost + Math.Max(0, candidate.ReservedAp);
        }

        private static bool CanRunBeforeMovement(AdventurerCandidate candidate)
        {
            return candidate != null
                && !candidate.IsDamage
                && (candidate.IsSetup
                    || candidate.IsBuff
                    || candidate.IsSummon
                    || candidate.IsHeal);
        }

        private static bool IsZobalMask(int spellId)
        {
            return spellId == 13386 || spellId == 13387 || spellId == 13388;
        }

        private static string TargetKey(AdventurerCandidate candidate)
        {
            var targetId = candidate?.Target != null
                ? candidate.Target.Id
                : candidate?.TargetId ?? 0;
            return BuildTargetCastKey(
                candidate?.SpellId ?? 0,
                targetId,
                candidate?.CastCellId ?? 0);
        }

        internal static string BuildTargetCastKey(int spellId, double targetId, short castCellId)
        {
            return Math.Abs(targetId) > double.Epsilon
                ? spellId + ":actor:" + targetId.ToString(CultureInfo.InvariantCulture)
                : spellId + ":cell:" + castCellId;
        }

        private static void Increment<TKey>(IDictionary<TKey, int> counts, TKey key)
        {
            int count;
            counts.TryGetValue(key, out count);
            counts[key] = count + 1;
        }

        private static void Decrement<TKey>(IDictionary<TKey, int> counts, TKey key)
        {
            var count = counts[key] - 1;
            if (count <= 0)
                counts.Remove(key);
            else
                counts[key] = count;
        }

        private static void Consider(
            IReadOnlyCollection<AdventurerCandidate> actions,
            int movementCost,
            Cell moveCell,
            bool preferSummonBeforeDamage,
            ref AdventurerTurnPlan best)
        {
            var apCost = actions.Sum(candidate => candidate.ApCost);
            double simulatedValue;
            double simulatedDamage;
            if (!TrySimulatePlanValue(actions, moveCell, out simulatedValue, out simulatedDamage))
                return;

            var score = simulatedValue - movementCost;
            var priorityScore = PriorityRank(actions.Max(candidate => candidate.Priority)) * 1000000d + score;

            // Compare before allocating: most explored nodes never beat the
            // current best and must not pay for the ordered plan.
            var isBetter = IsBetterPlan(
                actions,
                simulatedDamage,
                score,
                priorityScore,
                apCost,
                movementCost,
                moveCell,
                best);
            if (!isBetter)
                return;

            var orderedActions = OrderForExecution(actions, moveCell, preferSummonBeforeDamage).ToArray();
            best = new AdventurerTurnPlan(
                moveCell,
                orderedActions,
                apCost,
                movementCost,
                score,
                estimatedDamage: simulatedDamage);
        }

        private static bool IsBetterPlan(
            IReadOnlyCollection<AdventurerCandidate> actions,
            double simulatedDamage,
            double score,
            double priorityScore,
            int apCost,
            int movementCost,
            Cell moveCell,
            AdventurerTurnPlan best)
        {
            if (best == null)
                return true;

            // Emergency protection remains a safety exception. A lethal plan
            // can still beat a weak emergency action; normal damage plans are
            // compared by their expected useful damage first.
            var hasEmergency = actions.Any(action => action.Priority == AdventurerCandidatePriority.Emergency);
            var bestHasEmergency = best.Actions.Any(action => action.Priority == AdventurerCandidatePriority.Emergency);
            var hasKill = actions.Any(IsDeclaredLethalKill);
            var bestHasKill = best.Actions.Any(IsDeclaredLethalKill);
            if (hasEmergency != bestHasEmergency)
            {
                if (hasEmergency && !bestHasKill)
                    return true;
                if (bestHasEmergency && !hasKill)
                    return false;
            }

            // A verified kill outranks everything but an emergency save, even
            // when a banking plan (deferred boost, setup) scores higher.
            if (hasKill != bestHasKill)
                return hasKill;

            // A displacement hit can also be the verified start of a class
            // mechanic. Keep that setup in the priority comparison instead of
            // reducing it to its immediate damage only.
            var isDamageOnlyPlan = actions.All(action => action.IsDamage && !action.IsSetup);
            var bestIsDamageOnlyPlan = best.Actions.All(action => action.IsDamage && !action.IsSetup);
            if (hasKill && bestHasKill && isDamageOnlyPlan != bestIsDamageOnlyPlan)
            {
                // When both choices can finish the target, a direct hit wins
                // over a setup chain.  This keeps a lethal PA opportunity from
                // being replaced by shields/boosts plus a weaker attack.
                return isDamageOnlyPlan;
            }

            if (isDamageOnlyPlan != bestIsDamageOnlyPlan)
            {
                var bestPriorityScore = PriorityRank(best.Actions.Max(action => action.Priority)) * 1000000d + best.Score;
                if (priorityScore > bestPriorityScore + 0.001d)
                    return true;
                if (priorityScore + 0.001d < bestPriorityScore)
                    return false;
            }
            else if (isDamageOnlyPlan)
            {
                if (simulatedDamage > best.EstimatedDamage + 0.001d)
                    return true;
                if (simulatedDamage + 0.001d < best.EstimatedDamage)
                    return false;
            }

            if (score > best.Score + 0.001d)
                return true;
            if (score + 0.001d < best.Score)
                return false;

            if (apCost != best.PlannedApCost)
                return apCost < best.PlannedApCost;

            if (movementCost != best.PlannedMpCost)
                return movementCost < best.PlannedMpCost;

            return CellId(moveCell) < CellId(best.MoveCell);
        }

        private static bool IsDeclaredLethalKill(AdventurerCandidate candidate)
        {
            if (candidate == null || candidate.Priority != AdventurerCandidatePriority.Kill)
                return false;

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            var targetMaxLife = candidate.Target != null
                ? candidate.Target.MaxLifePoints
                : candidate.TargetMaxLifePoints;

            // Some unit candidates intentionally omit target life and use the
            // Kill priority as an explicit declaration.  If life is known,
            // however, do not call a non-lethal hit a kill: that would make a
            // repeated attack beat a proven buff+attack sequence.
            return targetLife <= 0
                || targetMaxLife <= 0
                || candidate.EstimatedDamage >= targetLife;
        }

        private static bool TrySimulatePlanValue(
            IEnumerable<AdventurerCandidate> actions,
            Cell moveCell,
            out double value,
            out double damageValue)
        {
            value = 0d;
            damageValue = 0d;
            var lifeByTarget = new Dictionary<string, int>();
            var maxLifeByTarget = new Dictionary<string, int>();
            var casterFlatDamage = 0d;
            var casterDamagePercent = 0d;
            // Search already follows the exact execution order of the pool.
            // Avoid sorting every partial plan again inside the combinatorial
            // search.
            foreach (var candidate in actions)
            {
                SeedAffectedTargetLife(candidate, lifeByTarget, maxLifeByTarget);
                var targetKey = SimulationTargetKey(candidate);
                if (targetKey == null)
                {
                    var areaSimulatedDamage = candidate.IsDamage
                        ? EstimateDamageAfterSimulatedBuffs(
                            candidate,
                            casterFlatDamage,
                            casterDamagePercent)
                        : 0;
                    var areaDangerValue = 0d;
                    var appliedDamage = areaSimulatedDamage;
                    if (candidate.IsDamage
                        && candidate.AffectedTargets != null
                        && candidate.AffectedTargets.Count > 0)
                    {
                        appliedDamage = ApplyAreaDamage(
                            candidate,
                            null,
                            casterFlatDamage,
                            casterDamagePercent,
                            lifeByTarget,
                            out areaDangerValue);
                        if (appliedDamage <= 0)
                            return false;
                    }

                    value += candidate.IsDamage
                        ? candidate.Score - candidate.EstimatedDamage + appliedDamage + areaDangerValue
                        : candidate.Score;
                    value += TacticalEffectValue(candidate);
                    if (candidate.IsDamage)
                        damageValue += appliedDamage;
                    ApplyCasterDamageBuff(
                        candidate,
                        ref casterFlatDamage,
                        ref casterDamagePercent);
                    continue;
                }

                if (!candidate.IsDamage && !candidate.IsHeal)
                {
                    value += candidate.Score;
                    ApplyCasterDamageBuff(
                        candidate,
                        ref casterFlatDamage,
                        ref casterDamagePercent);
                    continue;
                }

                int life;
                if (!lifeByTarget.TryGetValue(targetKey, out life))
                {
                    life = TargetLife(candidate);
                    lifeByTarget[targetKey] = life;
                    maxLifeByTarget[targetKey] = TargetMaxLife(candidate);
                }

                // A later spell cannot target an actor killed by an earlier
                // simulated spell. The runtime would reject that action.
                if (life <= 0)
                    return false;

                var initialLife = TargetLife(candidate);
                var initialMaxLife = TargetMaxLife(candidate);
                var initialUsefulDamage = candidate.IsDamage
                    ? Math.Min(candidate.EstimatedDamage, Math.Max(0, initialLife))
                    : 0;
                var initialUsefulHeal = candidate.IsHeal
                    ? Math.Min(candidate.EstimatedHeal, Math.Max(0, initialMaxLife - initialLife))
                    : 0;
                var simulatedDamage = candidate.IsDamage
                    ? EstimateDamageAfterSimulatedBuffs(
                        candidate,
                        casterFlatDamage,
                        casterDamagePercent)
                    : 0;
                var usefulDamage = candidate.IsDamage
                    ? Math.Min(simulatedDamage, life)
                    : 0;
                var maximumLife = maxLifeByTarget[targetKey];
                var usefulHeal = candidate.IsHeal
                    ? Math.Min(candidate.EstimatedHeal, Math.Max(0, maximumLife - life))
                    : 0;
                var targetAreaDangerValue = 0d;
                var areaDamage = candidate.IsDamage
                    ? ApplyAreaDamage(
                        candidate,
                        targetKey,
                        casterFlatDamage,
                        casterDamagePercent,
                        lifeByTarget,
                        out targetAreaDangerValue)
                    : 0;

                value += candidate.Score
                    - initialUsefulDamage
                    - initialUsefulHeal * 1.2d
                    + usefulDamage
                    + usefulHeal * 1.2d
                    + areaDamage
                    + targetAreaDangerValue
                    + TacticalEffectValue(candidate);
                if (candidate.IsDamage)
                    damageValue += usefulDamage + areaDamage;

                if (candidate.IsDamage && usefulDamage >= life)
                    value += ScoreKilledTarget(candidate);

                life = Math.Max(0, life - usefulDamage);
                life = Math.Min(maximumLife, life + usefulHeal);
                lifeByTarget[targetKey] = life;

                ApplyCasterDamageBuff(
                    candidate,
                    ref casterFlatDamage,
                    ref casterDamagePercent);
            }

            return true;
        }

        private static void SeedAffectedTargetLife(
            AdventurerCandidate candidate,
            IDictionary<string, int> lifeByTarget,
            IDictionary<string, int> maxLifeByTarget)
        {
            foreach (var target in candidate?.AffectedTargets
                ?? Enumerable.Empty<AdventurerSimulatedTarget>())
            {
                var key = SimulatedTargetKey(target.Id);
                if (lifeByTarget.ContainsKey(key))
                    continue;

                lifeByTarget[key] = Math.Max(0, target.LifePoints);
                maxLifeByTarget[key] = Math.Max(target.LifePoints, target.MaxLifePoints);
            }
        }

        private static int ApplyAreaDamage(
            AdventurerCandidate candidate,
            string primaryTargetKey,
            double flatDamage,
            double damagePercent,
            IDictionary<string, int> lifeByTarget,
            out double dangerValue)
        {
            dangerValue = 0d;
            var totalUsefulDamage = 0;
            foreach (var target in candidate?.AffectedTargets
                ?? Enumerable.Empty<AdventurerSimulatedTarget>())
            {
                var key = SimulatedTargetKey(target.Id);
                if (key == primaryTargetKey)
                    continue;

                int life;
                if (!lifeByTarget.TryGetValue(key, out life) || life <= 0)
                    continue;

                var damage = EstimateDamageAfterSimulatedBuffs(
                    target.EstimatedDamage,
                    candidate,
                    flatDamage,
                    damagePercent);
                var usefulDamage = Math.Min(Math.Max(0, damage), life);
                if (usefulDamage <= 0)
                    continue;

                totalUsefulDamage += usefulDamage;
                lifeByTarget[key] = Math.Max(0, life - usefulDamage);
                if (usefulDamage >= life)
                    dangerValue += ScoreKilledTarget(target);
            }

            return totalUsefulDamage;
        }

        private static double TacticalEffectValue(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            var value = 0d;
            if (candidate.IsControl)
                value += 12d;
            if (candidate.IsDebuff)
                value += 10d;
            if (candidate.IsBuff)
            {
                value += 8d;
                value += DeferredBuffCredit(candidate);
            }
            if (candidate.IsSetup)
                value += 4d;
            return value;
        }

        /// <summary>
        /// A caster damage buff that outlives this turn is a real two-turn
        /// setup: credit the plan for banking the boost instead of always
        /// losing the comparison against an immediate extra attack. Modest on
        /// purpose — it must break near-ties, not displace real damage.
        /// </summary>
        private static double DeferredBuffCredit(AdventurerCandidate candidate)
        {
            if (candidate?.Semantic == null || !candidate.IsBuff || !candidate.TargetsCaster)
                return 0d;

            var credit = 0d;
            foreach (var buff in candidate.Semantic.Buffs.Where(entry => entry != null))
            {
                var isDamageBuff = buff.Type == BuffType.DamagePercent
                    || buff.Type == BuffType.Damage;
                if (!isDamageBuff || buff.Value <= 0 || buff.Duration < 2)
                    continue;

                credit = Math.Max(credit, Math.Min(30d, buff.Value * 0.2d));
            }

            return credit + (HasLongDamageBuff(candidate) ? 6d : 0d);
        }

        private static bool HasLongDamageBuff(AdventurerCandidate candidate)
        {
            return candidate?.Semantic != null
                && candidate.Semantic.Buffs.Any(buff => buff != null
                    && (buff.Type == BuffType.DamagePercent || buff.Type == BuffType.Damage)
                    && buff.Value > 0
                    && buff.Duration >= 3);
        }

        private static double ScoreKilledTarget(AdventurerCandidate candidate)
        {
            return candidate == null
                ? 0d
                : ScoreKilledTarget(candidate.TargetAP, candidate.TargetMP);
        }

        private static double ScoreKilledTarget(AdventurerSimulatedTarget target)
        {
            return target == null
                ? 0d
                : ScoreKilledTarget(target.TargetAP, target.TargetMP);
        }

        private static double ScoreKilledTarget(int targetAp, int targetMp)
        {
            return 12d + Math.Min(36d, Math.Max(0, targetAp) * 2d + Math.Max(0, targetMp) * 2d);
        }

        private static int EstimateDamageAfterSimulatedBuffs(
            AdventurerCandidate candidate,
            double flatDamage,
            double damagePercent)
        {
            if (candidate == null || candidate.EstimatedDamage <= 0)
                return 0;

            return EstimateDamageAfterSimulatedBuffs(
                candidate.EstimatedDamage,
                candidate,
                flatDamage,
                damagePercent);
        }

        private static int EstimateDamageAfterSimulatedBuffs(
            int estimatedDamage,
            AdventurerCandidate candidate,
            double flatDamage,
            double damagePercent)
        {
            var damageEffectCount = candidate.Semantic != null
                ? Math.Max(1, candidate.Semantic.Damages.Count)
                : 1;
            var boosted = (estimatedDamage + flatDamage * damageEffectCount)
                * (1d + damagePercent / 100d);
            return Math.Max(0, (int)Math.Round(boosted));
        }

        private static void ApplyCasterDamageBuff(
            AdventurerCandidate candidate,
            ref double flatDamage,
            ref double damagePercent)
        {
            if (candidate?.Semantic == null
                || !candidate.IsBuff
                || !candidate.TargetsCaster)
            {
                return;
            }

            foreach (var buff in candidate.Semantic.Buffs.Where(entry => entry != null))
            {
                if (buff.Type == BuffType.DamagePercent
                    || buff.Type == BuffType.Damage && buff.IsPercent)
                {
                    damagePercent += Math.Max(0, buff.Value);
                }
                else if (buff.Type == BuffType.Damage)
                {
                    flatDamage += Math.Max(0, buff.Value);
                }
            }
        }

        private static IOrderedEnumerable<AdventurerCandidate> OrderForExecution(
            IEnumerable<AdventurerCandidate> actions,
            Cell moveCell,
            bool preferSummonBeforeDamage)
        {
            var materialized = (actions ?? Enumerable.Empty<AdventurerCandidate>())
                .ToArray();
            // A summon always forces a runtime replan and can close the line of
            // sight used by candidates built from the current board. Secure
            // simple damage which is already legal before placing that actor,
            // unless the role is summon-first (Osamodas / Summoner).
            var simpleDamageBeforeSummon = !preferSummonBeforeDamage
                && moveCell == null
                && materialized.Any(candidate => candidate != null
                    && candidate.IsDamage
                    && !candidate.IsSetup
                    && !ChangesActorPosition(candidate));
            var hasSummon = materialized.Any(candidate => candidate != null && candidate.IsSummon);

            return materialized
                .OrderBy(candidate => moveCell != null && candidate?.MoveCell == null ? 0 : 1)
                .ThenBy(candidate => ExecutionOrder(candidate, simpleDamageBeforeSummon, hasSummon))
                .ThenByDescending(CandidateValue)
                .ThenBy(candidate => candidate.SpellId);
        }

        private static string SimulationTargetKey(AdventurerCandidate candidate)
        {
            if (candidate?.Target != null)
                return SimulatedTargetKey(candidate.Target.Id);
            return candidate != null && Math.Abs(candidate.TargetId) > double.Epsilon
                ? SimulatedTargetKey(candidate.TargetId)
                : null;
        }

        private static string SimulatedTargetKey(double targetId)
        {
            return "actor:" + targetId.ToString(CultureInfo.InvariantCulture);
        }

        private static int TargetLife(AdventurerCandidate candidate)
        {
            return candidate?.Target != null
                ? candidate.Target.LifePoints
                : Math.Max(0, candidate?.TargetLifePoints ?? 0);
        }

        private static int TargetMaxLife(AdventurerCandidate candidate)
        {
            var maximum = candidate?.Target != null
                ? candidate.Target.MaxLifePoints
                : candidate?.TargetMaxLifePoints ?? 0;
            return Math.Max(TargetLife(candidate), maximum);
        }

        private static double CandidateValue(AdventurerCandidate candidate)
        {
            return candidate.Score + PriorityRank(candidate.Priority) * 1000d;
        }

        private static int ExecutionOrder(
            AdventurerCandidate candidate,
            bool simpleDamageBeforeSummon,
            bool hasSummon = false)
        {
            if (candidate.Priority == AdventurerCandidatePriority.Emergency
                || candidate.Priority == AdventurerCandidatePriority.Kill)
                return 0;
            if (candidate.Priority == AdventurerCandidatePriority.BombWall)
                return 1;
            // A charge cast only pays off if the invocation that consumes it
            // happens after: keep the charge ahead of every summon of the plan.
            if (hasSummon && candidate.IsSummonChargeSetup)
                return 1;
            if (candidate.IsSummon && simpleDamageBeforeSummon)
                return 4;
            if (candidate.IsSetup || candidate.IsBuff || candidate.IsSummon || candidate.IsHeal)
                return 2;
            return ChangesActorPosition(candidate) ? 5 : 3;
        }

        internal static int PriorityRank(AdventurerCandidatePriority priority)
        {
            return (int)priority;
        }

        private static short MovementKey(AdventurerCandidate candidate)
        {
            return CellId(candidate?.MoveCell);
        }

        private static short CellId(Cell cell)
        {
            return cell != null ? cell.Id : (short)-1;
        }
    }
}
