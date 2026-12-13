using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Defensive neutralization rules for the Eliotrope portal network.
    /// Server-side, portals are neutral to every fighter (trigger accepts any
    /// actor and cast projection ignores the caster's team), so a portal left
    /// within an enemy's reach is a free teleport-and-shot offered to the
    /// opponent. These rules decide — by projected threat differential, not by
    /// blind geometry — when that weapon must be closed, and whether the
    /// portal still carries more offense than danger.
    /// </summary>
    public static class EliotropeDefensiveNeutralRules
    {
        /// <summary>
        /// Minimum threat delta (damage the enemies would project through this
        /// portal that they could not project without it) before spending the
        /// neutralization AP. Indexed on a realistic single-turn output so the
        /// threshold scales with level.
        /// </summary>
        public const double MinimumThreatDelta = 90d;

        /// <summary>
        /// The offensive opportunity must dominate the threat by this factor
        /// to keep a contested portal alive: when the enemy could deal at
        /// least 1.5x what the Eliotrope can still project through it, the
        /// portal is closed.
        /// </summary>
        public const double OffensiveDominanceFactor = 1.5d;

        /// <summary>
        /// Threat the enemies would project on the defender if this portal
        /// stayed open versus if it were neutralized. The delta is the damage
        /// only reachable because of the portal (entry inside enemy reach,
        /// exit near the defender) — the teleport-and-shot vector.
        /// </summary>
        public sealed class ThreatDifferential
        {
            public double ThreatWithPortal { get; internal set; }

            public double ThreatWithoutPortal { get; internal set; }

            public double Delta => ThreatWithPortal - ThreatWithoutPortal;

            public bool EnemyCanReachPortal { get; internal set; }
        }

        /// <summary>
        /// Full defensive verdict for one owned portal: should it be closed?
        /// Three gates, in order — (1) an enemy can actually exploit the
        /// portal this turn or next, (2) the threat delta is meaningful, (3)
        /// the threat also dominates the offensive opportunity the portal
        /// still offers. A portal that fails gate 1 or passes gate 3 is kept.
        /// </summary>
        public static bool ShouldNeutralizePortal(
            ThreatDifferential differential,
            double offensiveOpportunity)
        {
            if (differential == null)
                return false;

            // Gate 1 — no enemy can exploit this portal: it is not a weapon
            // handed to the opponent, keep it.
            if (!differential.EnemyCanReachPortal)
                return false;

            // Gate 2 — the threat delta is noise: closing costs an AP for
            // nothing.
            if (differential.Delta < MinimumThreatDelta)
                return false;

            // Gate 3 — offense dominates: the portal is still the Eliotrope's
            // sniping line, assume it and punish next turn.
            if (differential.ThreatWithPortal <= offensiveOpportunity * OffensiveDominanceFactor)
                return false;

            return true;
        }

        /// <summary>
        /// Computes the threat differential for one owned portal: projected
        /// enemy damage on the defender with the portal active, minus without
        /// it. The estimator is memoized per defender cell, so this reads the
        /// two cached profiles and adds the portal-only vector (enemies that
        /// can reach the portal entry AND whose exit lands the defender in
        /// their firing geometry are the delta contributors — approximated by
        /// the threat measured at the portal cell itself).
        /// </summary>
        public static ThreatDifferential EvaluateThreatDifferential(
            AdventurerContext ctx,
            FightActor defender,
            Portal portal)
        {
            if (ctx?.Fighter == null || defender?.Cell == null || portal?.CenterCell == null)
                return new ThreatDifferential();

            var withPortal = EnemyIntentEstimator.EstimateThreat(ctx, defender);
            var withoutPortal = EnemyIntentEstimator.EstimateThreatAtCell(
                ctx, defender, defender.Cell);

            // Portal-entry threat: an enemy adjacent-or-reaching the portal
            // entry can teleport through and fire from the exit geometry. The
            // threat profile measured at the portal cell approximates the
            // damage an enemy would project from there onto the defender's
            // neighbourhood.
            var portalCell = portal.CenterCell;
            var portalPoint = new MapPoint(portalCell);
            var defenderPoint = defender.Position.Point;
            var entryThreat = 0d;
            var enemyCanReach = false;

            foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy == null || enemy.Cell == null || !enemy.IsAlive() || enemy.AP <= 0)
                    continue;

                var enemyToPortal = enemy.Position.Point.ManhattanDistanceTo(portalPoint);
                if (enemyToPortal > Math.Max(0, enemy.MP))
                    continue;

                // The enemy can reach the entry this turn: whatever it shoots
                // after the teleport lands in the defender's area, and the
                // portal exit sits in the defender's neighbourhood by
                // construction of the network.
                enemyCanReach = true;
                entryThreat = Math.Max(entryThreat, PortalEnemyOutput(enemy));
            }

            return new ThreatDifferential
            {
                ThreatWithPortal = withPortal.TotalDamage + entryThreat,
                ThreatWithoutPortal = withoutPortal.TotalDamage,
                EnemyCanReachPortal = enemyCanReach
            };
        }

        private static double PortalEnemyOutput(FightActor enemy)
        {
            // Cheap per-enemy output approximation for the teleport vector:
            // best direct spell average scaled by an AP-packing factor. Full
            // stat scaling is unnecessary here — the threshold test only
            // needs an ordering, not an exact value.
            var best = 0;
            foreach (var spell in GetKnownSpells(enemy))
            {
                var semantic = spell != null ? SpellSemanticCache.Get(spell) : null;
                if (semantic == null
                    || !semantic.TargetsEnemies
                    || semantic.TotalAverageDamage <= 0
                    || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost <= 0
                    || spell.CurrentSpellLevel.ApCost > enemy.AP)
                {
                    continue;
                }

                var casts = Math.Max(1, enemy.AP / (int)spell.CurrentSpellLevel.ApCost);
                best = Math.Max(best, semantic.TotalAverageDamage * casts);
            }

            return best;
        }

        private static IEnumerable<Stump.Server.WorldServer.Game.Spells.Spell> GetKnownSpells(FightActor actor)
        {
            var characterFighter = actor as CharacterFighter;
            if (characterFighter?.Character?.Spells != null)
                return characterFighter.Character.Spells.GetSpells().Where(spell => spell != null);

            return actor?.Spells?.Values.Where(spell => spell != null) ?? Enumerable.Empty<Stump.Server.WorldServer.Game.Spells.Spell>();
        }
    }
}
