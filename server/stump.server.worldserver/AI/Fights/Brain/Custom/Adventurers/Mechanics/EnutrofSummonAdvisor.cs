using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EnutrofSummonAdvisor : IBreedMechanicAdvisor
    {
        private static readonly int[] CoreSummonMonsterIds = { 237, 238, 285, 5125, 5126, 5127 };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Enutrof;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            if (!ShouldSearchForSummon(ctx.Fighter.CanSummon(), HasOwnedCoreSummon(ctx)))
                return false;

            var enemy = actions.SelectBestEnemy();
            if (enemy?.Cell == null)
                return false;

            var lifeRatio = ctx.Fighter.MaxLifePoints <= 0
                ? 1d
                : ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints;
            var enemyDistance = (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point);
            var survival = lifeRatio <= 0.60d;
            var threatened = enemyDistance <= 4;

            foreach (var spellId in GetSummonPriority(survival, threatened).Where(actions.IsSpellKnown))
            {
                foreach (var cell in FindPlacementCells(ctx, enemy, spellId, survival || threatened))
                {
                    if (!actions.CanCastOnCellFromCurrentCell(spellId, cell))
                        continue;

                    if (!AdventurerMechanicExecution.TryExecuteOnCell(
                            actions,
                            spellId,
                            cell,
                            GetReason(spellId, survival, threatened)))
                    {
                        continue;
                    }

                    ctx.Refresh();
                    return true;
                }
            }

            return false;
        }

        internal static int[] GetSummonPriority(bool survival, bool threatened)
        {
            if (survival)
                return new[] { 13354, 13328, 13371, 13347, 13344, 13361 };

            if (threatened)
                return new[] { 13328, 13354, 13344, 13361, 13371, 13347 };

            return new[] { 13344, 13361, 13347, 13371, 13328, 13354 };
        }

        internal static bool ShouldSearchForSummon(bool canSummon, bool hasOwnedCoreSummon)
        {
            return canSummon && !hasOwnedCoreSummon;
        }

        private static IEnumerable<Cell> FindPlacementCells(
            AdventurerContext ctx,
            FightActor enemy,
            int spellId,
            bool defensive)
        {
            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= 6)
                .OrderBy(cell => defensive
                    ? DistanceToSegment(origin, enemy.Position.Point, new MapPoint(cell))
                    : (int)new MapPoint(cell).ManhattanDistanceTo(enemy.Position.Point))
                .ThenByDescending(cell => AdventurerSightlineAdvisor.ScorePlacement(
                    ctx,
                    cell,
                    AdventurerSightlinePlacementKind.PlacedActor))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .ToArray();
        }

        private static int DistanceToSegment(MapPoint owner, MapPoint enemy, MapPoint cell)
        {
            var ownerDistance = (int)cell.ManhattanDistanceTo(owner);
            var enemyDistance = (int)cell.ManhattanDistanceTo(enemy);
            var directDistance = (int)owner.ManhattanDistanceTo(enemy);
            return Math.Abs(ownerDistance + enemyDistance - directDistance);
        }

        private static bool HasOwnedCoreSummon(AdventurerContext ctx)
        {
            return ctx.Fighter.Summons
                .OfType<SummonedMonster>()
                .Any(summon => summon != null
                    && summon.IsAlive()
                    && summon.Monster != null
                    && CoreSummonMonsterIds.Contains(summon.Monster.MonsterId));
        }

        private static string GetReason(int spellId, bool survival, bool threatened)
        {
            if (survival)
                return "advisor: enutrof survival summon";
            if (threatened)
                return "advisor: enutrof protective blocker summon";
            return "advisor: enutrof control summon";
        }
    }
}
