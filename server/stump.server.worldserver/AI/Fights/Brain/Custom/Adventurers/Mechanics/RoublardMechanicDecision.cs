using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum RoublardMechanicIntentKind
    {
        Unknown,
        PlaceBomb,
        MoveEnemy,
        MoveBomb,
        Detonate,
        ProtectBomb,
        DirectDamage,
        Utility
    }

    public sealed class RoublardTacticalState
    {
        public int ActiveBombs { get; set; }
        public int LinkedBombPairs { get; set; }
        public int ExploitableEntryCells { get; set; }
        public int MovableEnemies { get; set; }
        public int ThreatenedBombs { get; set; }
        public int PreservationValue { get; set; }
        public int ImmediateExplosionValue { get; set; }
        public int AvailableAp { get; set; }
        public int AvailableMp { get; set; }
        public bool CanImproveNetwork { get; set; }
        public bool SelfOrAllyInWall { get; set; }
        public bool SelfOrAllyInBlast { get; set; }
        public bool WallCanStillBeExploited { get; set; }
        public bool RebuildingNetwork { get; set; }
        public int BestDirectDamage { get; set; }
        public bool HasSafeUsefulBombAction { get; set; }
    }

    public sealed class RoublardMechanicIntent
    {
        public RoublardMechanicIntentKind Kind { get; set; }
        public int SpellId { get; set; }
        public int ApCost { get; set; }
        public int MpCost { get; set; }
        public int EnemiesHit { get; set; }
        public int EnemiesOnGlyph { get; set; }
        public int EstimatedDamage { get; set; }
        public int LowestEnemyLife { get; set; }
        public int DangerBefore { get; set; }
        public int DangerAfter { get; set; }
        public bool HasLineOfSight { get; set; } = true;
        public bool DestinationIsLegal { get; set; } = true;
        public bool ObservableEffect { get; set; }
        public bool CrossesOrBreaksWall { get; set; }
        public bool ImprovesBlastSafety { get; set; } = true;
        public bool ProjectedBombThreatened { get; set; }
        public bool ProjectedSelfOrAllyInBlast { get; set; }
        public int ProjectedFollowUpDamage { get; set; }
        public bool BreaksEnemyContact { get; set; }
    }

    public sealed class RoublardMechanicDecision
    {
        private RoublardMechanicDecision(bool accepted, int score, string reason)
        {
            Accepted = accepted;
            Score = score;
            Reason = reason;
        }

        public bool Accepted { get; }
        public int Score { get; }
        public string Reason { get; }

        public static RoublardMechanicDecision Evaluate(RoublardTacticalState state, RoublardMechanicIntent intent)
        {
            if (state == null || intent == null)
                return Reject("missing tactical input");

            if (!intent.ObservableEffect)
                return Reject("no observable effect");

            if (!intent.DestinationIsLegal)
                return Reject("illegal final cell");

            if (!intent.HasLineOfSight)
                return Reject("missing line of sight");

            if (intent.ApCost > state.AvailableAp)
                return Reject("not enough AP");

            if (intent.MpCost > state.AvailableMp)
                return Reject("not enough MP");

            if (intent.CrossesOrBreaksWall)
                return Reject("action crosses or breaks allied wall");

            switch (intent.Kind)
            {
                case RoublardMechanicIntentKind.Detonate:
                    return EvaluateDetonation(state, intent);
                case RoublardMechanicIntentKind.PlaceBomb:
                    if (intent.ProjectedSelfOrAllyInBlast)
                        return Reject("bomb placement risks self or ally");

                    if (state.SelfOrAllyInWall)
                        return Reject("ally inside owned bomb wall");

                    if (state.ActiveBombs == 0)
                        return Accept(450 + Math.Max(0, intent.DangerAfter - intent.DangerBefore), "bomb starts network");

                    // A first wall is a real two-turn investment: the second
                    // bomb makes Botte/Aimantation usable on the following turn.
                    // Do not discard it only because a small direct spell exists
                    // or because the new bomb will be threatened.
                    var createsFirstWall = state.ActiveBombs == 1
                        && state.LinkedBombPairs == 0
                        && intent.DangerAfter >= intent.DangerBefore + 500;
                    if (createsFirstWall)
                        return Accept(900 + intent.DangerAfter - intent.DangerBefore, "bomb creates first wall");

                    if (intent.ProjectedBombThreatened
                        && state.ActiveBombs > 0
                        && !state.RebuildingNetwork)
                    {
                        return Reject("new bomb is immediately threatened");
                    }

                    if (intent.ProjectedBombThreatened
                        && state.ActiveBombs > 0
                        && state.RebuildingNetwork
                        && intent.ProjectedFollowUpDamage <= state.BestDirectDamage)
                    {
                        return Reject("rebuild bomb has no better follow-up");
                    }

                    return intent.DangerAfter > intent.DangerBefore
                        ? Accept(500 + intent.DangerAfter - intent.DangerBefore, "bomb improves network")
                        : Reject("bomb does not improve network");
                case RoublardMechanicIntentKind.MoveEnemy:
                    if (intent.BreaksEnemyContact)
                        return Accept(620, "enemy displacement escapes contact");

                    if (intent.DangerAfter > intent.DangerBefore + 50
                        || intent.ProjectedFollowUpDamage > state.BestDirectDamage)
                    {
                        return Accept(650 + intent.DangerAfter - intent.DangerBefore, "enemy enters bomb payoff");
                    }

                    // Recel and Mitraille are damage spells with an optional
                    // displacement.  If the push/pull cannot improve a wall,
                    // the cast is still a valid dominant-element hit.  Do not
                    // turn that hit into an idle turn just because no useful
                    // destination was found for the movement part.
                    return intent.EstimatedDamage > 0
                        ? Accept(200 + intent.EstimatedDamage, "direct damage fallback")
                        : Reject("enemy move has no wall payoff");
                case RoublardMechanicIntentKind.MoveBomb:
                    if (state.SelfOrAllyInBlast && !intent.ImprovesBlastSafety)
                        return Reject("bomb move risks self or ally");

                    if (intent.SpellId == 13439
                        && intent.DestinationIsLegal
                        && !state.WallCanStillBeExploited)
                        return Accept(600, "bomb switch repairs network");
                    return intent.DangerAfter > intent.DangerBefore + 200
                        || intent.ProjectedFollowUpDamage > state.BestDirectDamage
                        ? Accept(550 + intent.DangerAfter - intent.DangerBefore, "bomb move improves network")
                        : Reject("bomb move has no concrete gain");
                case RoublardMechanicIntentKind.ProtectBomb:
                    return intent.DangerAfter > intent.DangerBefore
                        ? Accept(350 + intent.DangerAfter - intent.DangerBefore, "protection preserves bomb payoff")
                        : Reject("protection has no proven value");
                case RoublardMechanicIntentKind.DirectDamage:
                    if (intent.LowestEnemyLife > 0 && intent.EstimatedDamage >= intent.LowestEnemyLife)
                        return Accept(900, "direct damage lethal");

                    if (state.HasSafeUsefulBombAction)
                        return Reject("safe bomb action has priority");

                    // A wall is useful only while it can be detonated safely.
                    // When the current blast would hit the Roublard or an ally,
                    // keep the turn alive with a legal direct hit instead of
                    // rejecting every attack and ending with AP unused.
                    if (state.SelfOrAllyInBlast && intent.EstimatedDamage > 0)
                        return Accept(200 + intent.EstimatedDamage, "direct damage fallback");

                    // Three bombs are already the hard network limit. If no
                    // bomb can improve the setup, do not keep the wall rule
                    // above a legal direct spell for the whole turn.
                    if (state.ActiveBombs >= 3
                        && !state.CanImproveNetwork
                        && intent.EstimatedDamage > 0)
                    {
                        return Accept(200 + intent.EstimatedDamage, "direct damage fallback");
                    }

                    // Wall geometry alone is not a playable Botte/Aimantation.
                    // Ranking drops this fallback only when a proven wall
                    // candidate survived the real cast plan.
                    return intent.EstimatedDamage > 0
                        ? Accept(200 + intent.EstimatedDamage, "direct damage fallback")
                        : Reject("direct damage has no effect");
                default:
                    return Reject("utility has no proven payoff");
            }
        }

        private static RoublardMechanicDecision EvaluateDetonation(
            RoublardTacticalState state,
            RoublardMechanicIntent intent)
        {
            if (state.SelfOrAllyInBlast)
                return Reject("detonation risks self or ally");

            if (intent.EnemiesHit > 0
                && intent.LowestEnemyLife > 0
                && intent.EstimatedDamage >= intent.LowestEnemyLife)
            {
                // When both a direct spell and Detonateur can finish, consume
                // the prepared bomb network as the requested finisher.
                return Accept(3000, "detonation lethal");
            }

            if (state.ActiveBombs >= 2
                && state.LinkedBombPairs > 0
                && intent.EnemiesOnGlyph > 0
                && intent.EnemiesHit > 0)
            {
                return Accept(
                    2200 + intent.EstimatedDamage,
                    "wall glyph detonation payoff");
            }

            if (state.ActiveBombs >= 2
                && state.LinkedBombPairs > 0
                && intent.EnemiesHit > 0
                && intent.EstimatedDamage > state.BestDirectDamage)
            {
                return Accept(
                    1800 + intent.EstimatedDamage - state.BestDirectDamage,
                    "detonation beats direct fallback");
            }

            return Reject("detonation is not a finisher");
        }

        internal static bool IsUnsafeEntourloupe(
            IEnumerable<short> projectedWallCells,
            short casterDestination,
            IEnumerable<short> allyCells)
        {
            var wallIds = new HashSet<short>(projectedWallCells ?? Enumerable.Empty<short>());
            return wallIds.Contains(casterDestination)
                || (allyCells ?? Enumerable.Empty<short>()).Any(wallIds.Contains);
        }

        internal static bool ShouldPreserveWallForRoublabot(
            bool hasRoublabotPayoff,
            bool directDamageIsLethal,
            bool directDamageDisruptsSetup)
        {
            return hasRoublabotPayoff
                && !directDamageIsLethal
                && directDamageDisruptsSetup;
        }

        private static RoublardMechanicDecision Accept(int score, string reason)
        {
            return new RoublardMechanicDecision(true, score, reason);
        }

        private static RoublardMechanicDecision Reject(string reason)
        {
            return new RoublardMechanicDecision(false, 0, reason);
        }
    }
}
