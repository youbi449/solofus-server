using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EniripsaLapinoAdvisor : IBreedMechanicAdvisor
    {
        private static readonly int[] LapinoSpells = { 25795 };
        private static readonly int[] LapinoMonsterIds =
        {
            (int)MonsterIdEnum.LAPINO,
            (int)MonsterIdEnum.LAPINO_PROTECTEUR,
            39,
            7370
        };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Eniripsa;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null || HasOwnedLapino(ctx))
                return false;

            var anchor = actions.SelectMostDamagedAlly() ?? ctx.Fighter;
            var origin = ctx.Fighter.Position.Point;
            var stimulableAllyPositions = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null
                    && ally.Cell != null
                    && EniripsaTacticalRules.CanReceiveStimulation(ally))
                .Select(ally => ally.Position.Point)
                .ToArray();
            var cells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= 3
                    && DistanceToNearestEnemy(ctx, cell) >= 2)
                .OrderByDescending(cell => EniripsaTacticalRules.CountStimulableAllies(
                    stimulableAllyPositions,
                    new MapPoint(cell)))
                .ThenBy(cell => anchor?.Cell == null
                    ? 0
                    : new MapPoint(cell).ManhattanDistanceTo(anchor.Position.Point))
                .ThenByDescending(cell => AdventurerSightlineAdvisor.ScorePlacement(
                    ctx,
                    cell,
                    AdventurerSightlinePlacementKind.PlacedActor))
                .ThenByDescending(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => cell.Id)
                .ToArray();

            foreach (var spellId in LapinoSpells.Where(actions.IsSpellKnown))
            {
                foreach (var cell in cells)
                {
                    if (!AdventurerMechanicExecution.TryExecuteOnCell(
                        actions,
                        spellId,
                        cell,
                        "advisor: eniripsa reason=lapino_priority summon before rotation"))
                    {
                        continue;
                    }

                    ctx.Refresh();
                    return true;
                }
            }

            return false;
        }

        private static bool HasOwnedLapino(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Monster != null
                        && LapinoMonsterIds.Contains(summon.Monster.MonsterId));
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (cell == null || ctx?.Enemies == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();
            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }
    }
}
