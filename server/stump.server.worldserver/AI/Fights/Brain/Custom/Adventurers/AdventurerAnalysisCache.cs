using System;
using System.Collections.Generic;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Per-board-state analysis cache for the adventurer AI. Lives on
    /// <see cref="AdventurerContext"/> and is replaced on every Refresh and every
    /// effective action (move or cast), so cached values can never describe a
    /// stale board. All entries are memoizations of pure functions of the board
    /// state: a cache hit must return exactly what the uncached code would have
    /// computed.
    /// </summary>
    public sealed class AdventurerAnalysisCache
    {
        private struct ReachableKey : IEquatable<ReachableKey>
        {
            public double ActorId;
            public short CellId;
            public int MovementPoints;

            public bool Equals(ReachableKey other)
            {
                return ActorId.Equals(other.ActorId)
                    && CellId == other.CellId
                    && MovementPoints == other.MovementPoints;
            }

            public override bool Equals(object obj)
            {
                return obj is ReachableKey && Equals((ReachableKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = ActorId.GetHashCode();
                    hash = (hash * 397) ^ CellId.GetHashCode();
                    hash = (hash * 397) ^ MovementPoints;
                    return hash;
                }
            }
        }

        private sealed class ReachableEntry
        {
            public MapPoint[] Points;
            public IReadOnlyDictionary<short, int> Costs;
        }

        private readonly Dictionary<ReachableKey, ReachableEntry> m_reachable =
            new Dictionary<ReachableKey, ReachableEntry>();

        /// <summary>
        /// Reachable points for (actor, position, MP), in the exact order
        /// Pathfinder.FindReachableCells would return them. Null when it cannot
        /// be computed (caller must fall back to its own pathfinding).
        /// </summary>
        public MapPoint[] GetReachablePoints(IFight fight, FightActor actor, int movementPoints)
        {
            var entry = GetOrComputeReachable(fight, actor, movementPoints);
            return entry?.Points;
        }

        /// <summary>
        /// Minimal movement cost per reachable cell for (actor, position, MP).
        /// A cell present in this map with cost &lt;= MP is exactly a cell for
        /// which FindPath would return a complete path within the MP budget.
        /// </summary>
        public IReadOnlyDictionary<short, int> GetReachableCosts(IFight fight, FightActor actor, int movementPoints)
        {
            var entry = GetOrComputeReachable(fight, actor, movementPoints);
            return entry?.Costs;
        }

        private ReachableEntry GetOrComputeReachable(IFight fight, FightActor actor, int movementPoints)
        {
            if (fight?.Map == null || actor?.Position?.Point == null || movementPoints < 0)
                return null;

            var key = new ReachableKey
            {
                ActorId = actor.Id,
                CellId = actor.Cell?.Id ?? (short)-1,
                MovementPoints = movementPoints
            };

            ReachableEntry entry;
            if (m_reachable.TryGetValue(key, out entry))
                return entry;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fight, actor));
            IReadOnlyDictionary<short, int> costs;
            var points = pathfinder.FindReachableCellsWithCosts(actor.Position.Point, movementPoints, out costs);
            entry = new ReachableEntry
            {
                Points = points ?? new MapPoint[0],
                Costs = costs ?? new Dictionary<short, int>()
            };
            m_reachable[key] = entry;
            return entry;
        }

        private readonly Dictionary<long, bool> m_threatByEnemyAndCell = new Dictionary<long, bool>();

        private static long ThreatKey(double enemyId, short cellId)
        {
            return (long)(ulong)BitConverter.DoubleToInt64Bits(enemyId) * 397 ^ cellId;
        }

        public bool TryGetThreat(double enemyId, short cellId, out bool threatened)
        {
            return m_threatByEnemyAndCell.TryGetValue(ThreatKey(enemyId, cellId), out threatened);
        }

        public void SetThreat(double enemyId, short cellId, bool threatened)
        {
            m_threatByEnemyAndCell[ThreatKey(enemyId, cellId)] = threatened;
        }

        private readonly Dictionary<short, int> m_threatCountByCell = new Dictionary<short, int>();

        public bool TryGetThreatCount(short cellId, out int count)
        {
            return m_threatCountByCell.TryGetValue(cellId, out count);
        }

        public void SetThreatCount(short cellId, int count)
        {
            m_threatCountByCell[cellId] = count;
        }

        private readonly Dictionary<long, EnemyIntentEstimator.ThreatProfile> m_enemyThreatByVictimAndCell =
            new Dictionary<long, EnemyIntentEstimator.ThreatProfile>();

        /// <summary>
        /// Memoized projected-damage profile (EnemyIntentEstimator) keyed by
        /// victim and the cell the victim would stand on. Lives exactly one
        /// analysis-cache lifetime, like the boolean threat entries.
        /// </summary>
        public EnemyIntentEstimator.ThreatProfile GetEnemyThreat(
            double victimId,
            short cellId,
            Func<EnemyIntentEstimator.ThreatProfile> factory)
        {
            var key = ThreatKey(victimId, cellId);
            EnemyIntentEstimator.ThreatProfile profile;
            if (m_enemyThreatByVictimAndCell.TryGetValue(key, out profile))
                return profile;

            profile = factory != null ? factory() : null;
            if (profile != null)
                m_enemyThreatByVictimAndCell[key] = profile;
            return profile;
        }

        private struct PathCostKey : IEquatable<PathCostKey>
        {
            public double ActorId;
            public short FromCellId;
            public short ToCellId;
            public int MaximumMovement;

            public bool Equals(PathCostKey other)
            {
                return ActorId.Equals(other.ActorId)
                    && FromCellId == other.FromCellId
                    && ToCellId == other.ToCellId
                    && MaximumMovement == other.MaximumMovement;
            }

            public override bool Equals(object obj)
            {
                return obj is PathCostKey && Equals((PathCostKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = ActorId.GetHashCode();
                    hash = (hash * 397) ^ FromCellId.GetHashCode();
                    hash = (hash * 397) ^ ToCellId.GetHashCode();
                    hash = (hash * 397) ^ MaximumMovement;
                    return hash;
                }
            }
        }

        private readonly Dictionary<PathCostKey, int> m_pathCosts = new Dictionary<PathCostKey, int>();

        public bool TryGetPathCost(double actorId, short fromCellId, short toCellId, int maximumMovement, out int cost)
        {
            return m_pathCosts.TryGetValue(
                new PathCostKey
                {
                    ActorId = actorId,
                    FromCellId = fromCellId,
                    ToCellId = toCellId,
                    MaximumMovement = maximumMovement
                },
                out cost);
        }

        public void SetPathCost(double actorId, short fromCellId, short toCellId, int maximumMovement, int cost)
        {
            m_pathCosts[new PathCostKey
            {
                ActorId = actorId,
                FromCellId = fromCellId,
                ToCellId = toCellId,
                MaximumMovement = maximumMovement
            }] = cost;
        }

        private sealed class EnemyAttackSpellsEntry
        {
            public object Value;
        }

        private readonly Dictionary<double, EnemyAttackSpellsEntry> m_enemyAttackSpells =
            new Dictionary<double, EnemyAttackSpellsEntry>();        /// <summary>
        /// Memoizes the per-enemy attack spell list built by the movement
        /// policy. Stored as object to keep the policy's element type private.
        /// </summary>
        public T GetEnemyAttackSpells<T>(double enemyId, Func<T> factory) where T : class
        {
            EnemyAttackSpellsEntry entry;
            if (m_enemyAttackSpells.TryGetValue(enemyId, out entry))
                return entry.Value as T;

            var value = factory != null ? factory() : null;
            m_enemyAttackSpells[enemyId] = new EnemyAttackSpellsEntry { Value = value };
            return value;
        }

        private IReadOnlyDictionary<short, int> m_sightlineBlockCounts;

        /// <summary>
        /// Memoized map: cell id to the number of currently-open ally-to-enemy
        /// sightlines that an actor on that cell would block. Rebuilt on every
        /// Refresh and every effective action like every other entry, so a hit
        /// always reflects the live board.
        /// </summary>
        public IReadOnlyDictionary<short, int> GetSightlineBlockCounts(
            Func<IReadOnlyDictionary<short, int>> factory)
        {
            if (m_sightlineBlockCounts == null)
                m_sightlineBlockCounts = factory != null
                    ? factory()
                    : new Dictionary<short, int>();
            return m_sightlineBlockCounts;
        }

        private List<AdventurerSpellFacts> m_spellFacts;

        public List<AdventurerSpellFacts> GetSpellFacts(Func<List<AdventurerSpellFacts>> factory)
        {
            if (m_spellFacts == null)
                m_spellFacts = factory != null ? factory() : new List<AdventurerSpellFacts>();
            return m_spellFacts;
        }

        private HashSet<int> m_dominantElementSpellIds;

        public HashSet<int> GetDominantElementSpellIds(Func<IEnumerable<int>> factory)
        {
            if (m_dominantElementSpellIds == null)
            {
                m_dominantElementSpellIds = new HashSet<int>(
                    factory != null ? factory() : EnumerableEmpty());
            }

            return m_dominantElementSpellIds;
        }

        private static IEnumerable<int> EnumerableEmpty()
        {
            yield break;
        }

        private struct CastPlanKey : IEquatable<CastPlanKey>
        {
            public int SpellId;
            public double TargetId;
            public short TargetCellId;
            public short FighterCellId;
            public int Ap;
            public int Mp;
            public bool IgnoreStateConstraints;

            public bool Equals(CastPlanKey other)
            {
                return SpellId == other.SpellId
                    && TargetId.Equals(other.TargetId)
                    && TargetCellId == other.TargetCellId
                    && FighterCellId == other.FighterCellId
                    && Ap == other.Ap
                    && Mp == other.Mp
                    && IgnoreStateConstraints == other.IgnoreStateConstraints;
            }

            public override bool Equals(object obj)
            {
                return obj is CastPlanKey && Equals((CastPlanKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = SpellId;
                    hash = (hash * 397) ^ TargetId.GetHashCode();
                    hash = (hash * 397) ^ TargetCellId.GetHashCode();
                    hash = (hash * 397) ^ FighterCellId.GetHashCode();
                    hash = (hash * 397) ^ Ap;
                    hash = (hash * 397) ^ Mp;
                    hash = (hash * 397) ^ IgnoreStateConstraints.GetHashCode();
                    return hash;
                }
            }
        }

        private sealed class CastPlanEntry
        {
            public AdventurerCastPlan Plan;
        }

        private readonly Dictionary<CastPlanKey, CastPlanEntry> m_castPlans =
            new Dictionary<CastPlanKey, CastPlanEntry>();

        public bool TryGetCastPlan(
            int spellId,
            FightActor target,
            Database.World.Cell targetCell,
            Database.World.Cell fighterCell,
            int ap,
            int mp,
            bool ignoreStateConstraints,
            out AdventurerCastPlan plan)
        {
            CastPlanEntry entry;
            if (m_castPlans.TryGetValue(
                BuildCastPlanKey(spellId, target, targetCell, fighterCell, ap, mp, ignoreStateConstraints),
                out entry))
            {
                plan = entry.Plan;
                return true;
            }

            plan = null;
            return false;
        }

        public void SetCastPlan(
            int spellId,
            FightActor target,
            Database.World.Cell targetCell,
            Database.World.Cell fighterCell,
            int ap,
            int mp,
            bool ignoreStateConstraints,
            AdventurerCastPlan plan)
        {
            m_castPlans[BuildCastPlanKey(spellId, target, targetCell, fighterCell, ap, mp, ignoreStateConstraints)] =
                new CastPlanEntry { Plan = plan };
        }

        private static CastPlanKey BuildCastPlanKey(
            int spellId,
            FightActor target,
            Database.World.Cell targetCell,
            Database.World.Cell fighterCell,
            int ap,
            int mp,
            bool ignoreStateConstraints)
        {
            return new CastPlanKey
            {
                SpellId = spellId,
                TargetId = target?.Id ?? 0d,
                TargetCellId = targetCell?.Id ?? (short)-1,
                FighterCellId = fighterCell?.Id ?? (short)-1,
                Ap = ap,
                Mp = mp,
                IgnoreStateConstraints = ignoreStateConstraints
            };
        }
    }
}
