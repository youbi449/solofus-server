using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Expectimax light: one ply of "my best move" followed by one ply of
    /// "the enemy's realistic answer". For a candidate turn plan the evaluator
    /// computes the net outcome as plan gain minus the damage the enemies
    /// would project on the fighter's post-plan position, weighted by how
    /// alive and aggressive the enemies still are after the plan (a plan that
    /// kills its threat faces no answer at all).
    ///
    /// This reuses the EnemyIntentEstimator memoized profiles: the response
    /// ply costs one dictionary lookup per candidate, not a new flood fill.
    /// The result is a scoring bias only — the planner still owns the ranking
    /// and its existing gates (lethal overrides, emergency saves) stay
    /// authoritative.
    /// </summary>
    public static class ExpectimaxEvaluator
    {
        /// <summary>
        /// Expected enemy damage after this plan executes. The projection uses
        /// the post-plan cell (candidate MoveCell when the plan moves, the
        /// current cell otherwise) and discounts the threat of enemies the
        /// plan damaged, approximating that a hurt enemy sometimes loses its
        /// turn to a reaction rather than a full attack.
        /// </summary>
        public static double ExpectedAnswerDamage(
            AdventurerContext ctx,
            Cell postPlanCell,
            double damageDealtToEnemies,
            bool killedAnyTarget)
        {
            if (ctx?.Fighter == null || postPlanCell == null || ctx.Enemies == null)
                return 0d;

            var threat = EnemyIntentEstimator.EstimateThreatAtCell(ctx, ctx.Fighter, postPlanCell);
            if (threat.TotalDamage <= 0)
                return 0d;

            // A plan that kills a target removes its answer entirely; a plan
            // that only wounds it slightly reduces the answer (the enemy may
            // panic-heal, reposition or lose offense to a reaction). The
            // discount is deliberately modest: expectimax light must not
            // pretend a wounded enemy stops hitting.
            var livingEnemies = ctx.Enemies.Count(enemy => enemy != null && enemy.IsAlive());
            if (livingEnemies <= 0)
                return 0d;

            var discount = 1d;
            if (killedAnyTarget)
                discount *= Math.Max(0.35d, 1d - 1d / Math.Max(1, livingEnemies));
            else if (damageDealtToEnemies > 0)
                discount *= Math.Max(0.8d, 1d - damageDealtToEnemies * 0.0004d);

            // The expected answer is the projected damage discounted by a
            // competence factor: the enemy may misposition, fail a roll or
            // prioritize another target. 0.8 models "a decent player, not a
            // perfect one", which is the level expectimax light assumes.
            return threat.TotalDamage * discount * 0.8d;
        }

        /// <summary>
        /// Net value of a candidate plan: the plan's own score minus the
        /// expected answer damage, expressed on the planner's score scale.
        /// The conversion mirrors a trade decision: taking an answer worth
        /// 600 damage costs about the same as dealing 350 damage, so a plan
        /// that deals 400 while eating 600 is re-ranked below a safer plan
        /// that deals 350 while eating nothing. The cap keeps real damage
        /// plans above pure safety plans.
        /// </summary>
        public static double NetScore(
            double planScore,
            double expectedAnswerDamage,
            double lifePool)
        {
            if (expectedAnswerDamage <= 0d)
                return planScore;

            // The lifePool argument is kept for call-site compatibility and
            // future per-fighter weighting; the trade-based conversion below
            // no longer divides by it.
            return planScore - Math.Min(260d, expectedAnswerDamage * 0.35d);
        }
    }
}
