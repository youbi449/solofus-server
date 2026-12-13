using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Projects the damage each living enemy could deal to a fighter on the
    /// enemy's next turn: reachable cells (MP) crossed with offensive spells
    /// (AP budget), scaled by the enemy's real stats and the victim's
    /// resistances. This replaces the boolean "threatened" heuristics with a
    /// number the planner can trade against damage, shields and positioning.
    /// Purely read-only over the board; memoized per analysis-cache lifetime
    /// (invalidated on every Refresh like every other board-derived entry).
    /// </summary>
    public static class EnemyIntentEstimator
    {
        private const int MaxReachableCellsPerEnemy = 60;
        private const int MaxAttackSpellsPerEnemy = 8;

        public sealed class EnemyThreat
        {
            public double EnemyId { get; internal set; }
            public int TotalDamage { get; internal set; }
            public int AttackingSpellCount { get; internal set; }
            public int MaxSingleHit { get; internal set; }
            public bool CanReachMelee { get; internal set; }
        }

        public sealed class ThreatProfile
        {
            public int TotalDamage { get; internal set; }
            public int MaxSingleHit { get; internal set; }
            public int ThreateningEnemyCount { get; internal set; }
            public bool AnyMeleeThreat { get; internal set; }

            public static readonly ThreatProfile Empty = new ThreatProfile();
        }

        /// <summary>
        /// Aggregated threat against <paramref name="victim"/> from every
        /// living enemy, evaluated for the victim standing on its current
        /// cell. Memoized per (victim, cell) in the analysis cache.
        /// </summary>
        public static ThreatProfile EstimateThreat(AdventurerContext ctx, FightActor victim)
        {
            if (ctx?.Fighter?.Fight == null || victim?.Cell == null || ctx.Enemies == null)
                return ThreatProfile.Empty;

            var cache = ctx.AnalysisCache;
            var cached = cache != null ? cache.GetEnemyThreat(victim.Id, victim.Cell.Id, () => BuildThreat(ctx, victim, victim.Cell)) : null;
            return cached ?? ThreatProfile.Empty;
        }

        /// <summary>
        /// Threat against a hypothetical position: used by the movement policy
        /// to compare destination cells by projected damage, not just by
        /// "some enemy can reach me".
        /// </summary>
        public static ThreatProfile EstimateThreatAtCell(AdventurerContext ctx, FightActor victim, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null || cell == null || ctx.Enemies == null)
                return ThreatProfile.Empty;

            var cache = ctx.AnalysisCache;
            var cached = cache != null ? cache.GetEnemyThreat(victim.Id, cell.Id, () => BuildThreat(ctx, victim, cell)) : null;
            return cached ?? ThreatProfile.Empty;
        }

        private static ThreatProfile BuildThreat(AdventurerContext ctx, FightActor victim, Cell victimCell)
        {
            var profile = new ThreatProfile();
            var victimPoint = new MapPoint(victimCell);

            foreach (var enemy in ctx.Enemies)
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive())
                    continue;

                var apBudget = EstimateEnemyApBudget(enemy);
                if (apBudget <= 0)
                    continue;

                var threat = EvaluateEnemyThreat(ctx, enemy, apBudget, victim, victimCell, victimPoint);
                if (threat.AttackingSpellCount == 0)
                    continue;

                profile.TotalDamage += threat.TotalDamage;
                profile.MaxSingleHit = Math.Max(profile.MaxSingleHit, threat.MaxSingleHit);
                profile.ThreateningEnemyCount++;
                profile.AnyMeleeThreat |= threat.CanReachMelee;
            }

            return profile;
        }

        private static EnemyThreat EvaluateEnemyThreat(
            AdventurerContext ctx,
            FightActor enemy,
            int apBudget,
            FightActor victim,
            Cell victimCell,
            MapPoint victimPoint)
        {
            var threat = new EnemyThreat { EnemyId = enemy.Id };
            var fight = ctx.Fighter.Fight;
            var cache = ctx.AnalysisCache;
            var mpBudget = EstimateEnemyMpBudget(enemy);

            var attackSpells = GetEnemyAttackSpells(enemy, apBudget);
            if (attackSpells.Count == 0)
                return threat;

            var reachablePoints = cache != null
                ? cache.GetReachablePoints(fight, enemy, mpBudget)
                : new Pathfinder(new AIFightCellsInformationProvider(fight, enemy)).FindReachableCells(enemy.Position.Point, mpBudget);
            if (reachablePoints == null || reachablePoints.Length == 0)
                return threat;

            // Greedy AP packing from the strongest hit: an enemy will not
            // mathematically optimise its turn either, but packing the best
            // affordable sequence approximates a competent player far better
            // than "can any single spell reach me".
            var remainingAp = apBudget;
            var consideredCells = 0;
            var orderedSpells = attackSpells
                .OrderByDescending(entry => entry.AverageDamage)
                .ToList();

            foreach (var entry in orderedSpells)
            {
                if (remainingAp < entry.ApCost)
                    continue;

                // Try the current cell first (no move needed), then the
                // reachable ring. The first legal source cell for this spell
                // is enough to estimate its contribution.
                var bestForSpell = 0;
                var reachesMelee = false;
                foreach (var point in reachablePoints)
                {
                    if (point == null || point.CellId < 0 || point.CellId >= fight.Map.Cells.Length)
                        continue;

                    if (consideredCells++ > MaxReachableCellsPerEnemy * orderedSpells.Count)
                        break;

                    var sourceCell = fight.Map.Cells[point.CellId];
                    if (sourceCell == null)
                        continue;

                    var sourcePoint = new MapPoint(sourceCell);
                    var distance = sourcePoint.ManhattanDistanceTo(victimPoint);
                    if (distance < entry.Semantic.MinRange || distance > Math.Max(1, entry.Semantic.Range))
                        continue;

                    if (entry.Semantic.CastInLine && !sourcePoint.IsOnSameLine(victimPoint))
                        continue;

                    if (entry.Semantic.CastInDiagonal && !sourcePoint.IsOnSameDiagonal(victimPoint))
                        continue;

                    if (entry.Semantic.NeedsLos && !fight.CanBeSeen(sourceCell, victimCell, false, enemy))
                        continue;

                    bestForSpell = entry.AverageDamage;
                    if (distance <= 1)
                        reachesMelee = true;
                    break;
                }

                if (bestForSpell <= 0)
                    continue;

                threat.TotalDamage += bestForSpell;
                threat.MaxSingleHit = Math.Max(threat.MaxSingleHit, bestForSpell);
                threat.AttackingSpellCount++;
                threat.CanReachMelee |= reachesMelee;
                remainingAp -= entry.ApCost;
                if (remainingAp <= 0)
                    break;
            }

            return threat;
        }

        private static int EstimateEnemyApBudget(FightActor enemy)
        {
            if (enemy == null)
                return 0;

            var ap = enemy.Stats?[PlayerFields.AP] as StatsAP;
            return Math.Max(0, ap != null ? ap.TotalMax : enemy.AP);
        }

        private static int EstimateEnemyMpBudget(FightActor enemy)
        {
            if (enemy == null)
                return 0;

            var mp = enemy.Stats?[PlayerFields.MP] as StatsMP;
            return Math.Max(0, mp != null ? mp.TotalMax : enemy.MP);
        }

        private static IReadOnlyList<EnemyAttackSpell> GetEnemyAttackSpells(FightActor enemy, int apBudget)
        {
            var spells = GetKnownSpells(enemy);
            if (spells == null)
                return Array.Empty<EnemyAttackSpell>();

            var list = new List<EnemyAttackSpell>();
            foreach (var spell in spells)
            {
                if (spell == null || spell.CurrentSpellLevel == null)
                    continue;

                var apCost = spell.CurrentSpellLevel.ApCost;
                if (apCost <= 0 || apCost > apBudget)
                    continue;

                var semantic = SpellSemanticCache.Get(spell);
                if (semantic == null
                    || !semantic.TargetsEnemies
                    || (!semantic.IsAttack && !semantic.IsControl && !semantic.IsDebuff)
                    || semantic.TotalAverageDamage <= 0)
                {
                    continue;
                }

                list.Add(new EnemyAttackSpell
                {
                    ApCost = (int)apCost,
                    Semantic = semantic,
                    AverageDamage = semantic.TotalAverageDamage
                });
                if (list.Count >= MaxAttackSpellsPerEnemy)
                    break;
            }

            return list;
        }

        private static IEnumerable<Spell> GetKnownSpells(FightActor actor)
        {
            var characterFighter = actor as CharacterFighter;
            if (characterFighter?.Character?.Spells != null)
                return characterFighter.Character.Spells.GetSpells().Where(spell => spell != null);

            return actor?.Spells?.Values.Where(spell => spell != null) ?? Enumerable.Empty<Spell>();
        }

        private sealed class EnemyAttackSpell
        {
            public int ApCost;
            public SpellSemantic Semantic;
            public int AverageDamage;
        }
    }
}
