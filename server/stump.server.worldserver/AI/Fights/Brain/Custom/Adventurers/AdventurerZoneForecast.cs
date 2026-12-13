using System;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Evaluates who will actually stand inside an effect zone over the next
    /// round instead of only looking at the instant T: enemies able to step
    /// into the zone before their turn ends count as future payoff, and
    /// allies that already played this round cannot leave it anymore, so
    /// they count as extra risk.
    /// </summary>
    public static class AdventurerZoneForecast
    {
        public static int CountEnemiesInZone(AdventurerContext ctx, MapPoint point, int radius)
        {
            if (ctx?.Enemies == null || point == null)
                return 0;

            return ctx.Enemies.Count(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && enemy.Position.Point.ManhattanDistanceTo(point) <= radius);
        }

        public static int CountAlliesInZone(AdventurerContext ctx, MapPoint point, int radius)
        {
            if (ctx?.Allies == null || point == null)
                return 0;

            return ctx.Allies.Count(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && ally.Position.Point.ManhattanDistanceTo(point) <= radius);
        }

        public static int CountEnemiesAbleToEnterZone(AdventurerContext ctx, MapPoint point, int radius)
        {
            var fight = ctx?.Fighter?.Fight;
            if (ctx?.Enemies == null || fight?.TimeLine == null || point == null)
                return 0;

            return ctx.Enemies.Count(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                // not already inside the zone
                && enemy.Position.Point.ManhattanDistanceTo(point) > radius
                // can step to the zone edge with its movement points
                && enemy.Position.Point.ManhattanDistanceTo(point) - radius <= Math.Max(0, enemy.MP)
                && !HasAlreadyPlayed(fight, enemy));
        }

        public static int CountAlliesLockedInZone(AdventurerContext ctx, MapPoint point, int radius)
        {
            var fight = ctx?.Fighter?.Fight;
            if (ctx?.Allies == null || fight?.TimeLine == null || point == null)
                return 0;

            return ctx.Allies.Count(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && ally.Position.Point.ManhattanDistanceTo(point) <= radius
                && HasAlreadyPlayed(fight, ally));
        }

        private static bool HasAlreadyPlayed(Stump.Server.WorldServer.Game.Fights.IFight fight, FightActor actor)
        {
            return fight.TimeLine.PassedActors != null && fight.TimeLine.PassedActors.Contains(actor);
        }
    }
}
