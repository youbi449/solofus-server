using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    internal static class EcaflipTacticalRules
    {
        private const int PerceptionRadius = 3;
        private const int MinimumPerceptionMissingHp = 100;

        public static bool CanUsePerception(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null
                || target == null
                || target.Team != ctx.Fighter.Team
                || !target.IsAlive()
                || target.Cell == null)
            {
                return false;
            }

            return HasInvisibleEnemyInZone(ctx, target)
                || MissingHp(target) >= MinimumPerceptionMissingHp
                    && CountEnemiesInZone(ctx, target) > 0;
        }

        private static bool HasInvisibleEnemyInZone(AdventurerContext ctx, FightActor target)
        {
            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.VisibleState == GameActionFightInvisibilityStateEnum.INVISIBLE
                    && target.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= PerceptionRadius);
        }

        private static int CountEnemiesInZone(AdventurerContext ctx, FightActor target)
        {
            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && target.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= PerceptionRadius);
        }

        private static int MissingHp(FightActor actor)
        {
            return actor == null ? 0 : System.Math.Max(0, actor.MaxLifePoints - actor.LifePoints);
        }
    }
}
