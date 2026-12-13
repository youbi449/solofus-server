using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class RoublardBombNetworkSnapshot
    {
        public sealed class Snapshot
        {
            public SummonedBomb[] Bombs { get; private set; }
            public int ActiveBombs { get; private set; }
            public int LinkedPairs { get; private set; }
            public int ThreatenedEnemies { get; private set; }
            public int HighestBonus { get; private set; }
            public int? PreferredMonsterId { get; private set; }
            public SummonedBomb FocusBomb { get; private set; }
            public Cell[] WallCells { get; private set; }
            public Cell[] EntryCells { get; private set; }
            public FightActor[] MovableEnemies { get; private set; }
            public int ThreatenedBombs { get; private set; }
            public int PreservationValue { get; private set; }
            public int ImmediateExplosionValue { get; private set; }
            public bool WallCanStillBeExploited { get; private set; }

            public bool IsDetonationReady =>
                FocusTarget != null
                && ActiveBombs >= 2
                && LinkedPairs > 0
                && IsThreatened(FocusTarget, Bombs)
                && FocusTarget.LifePoints <= ConservativeDetonationDamage;

            private FightActor FocusTarget { get; set; }

            public int EstimatedDetonationDamage
            {
                get
                {
                    if (ActiveBombs == 0)
                        return 0;

                    return 90 + (ActiveBombs * 70) + (LinkedPairs * 60) + HighestBonus;
                }
            }

            private int ConservativeDetonationDamage
            {
                get
                {
                    if (ActiveBombs == 0)
                        return 0;

                    return 80 + (ActiveBombs * 55) + (LinkedPairs * 35) + Math.Min(HighestBonus, 120);
                }
            }

            public static Snapshot Create(AdventurerContext ctx, FightActor target)
            {
                var bombs = ctx.Fighter?.Bombs.Where(entry => entry != null && entry.IsAlive()).ToArray()
                    ?? new SummonedBomb[0];
                var wallCells = FindWallCells(ctx, bombs);
                var entryCells = FindEntryCells(ctx, wallCells);
                var movableEnemies = FindMovableEnemies(ctx, entryCells);
                var threatenedEnemies = CountThreatenedEnemies(ctx, bombs, wallCells);
                var linkedPairs = CountLinkedPairs(bombs);
                var highestBonus = bombs.Any() ? bombs.Max(entry => entry.DamageBonusPercent) : 0;
                var threatenedBombs = CountThreatenedBombs(ctx, bombs);
                var estimatedDamage = bombs.Length == 0
                    ? 0
                    : 90 + (bombs.Length * 70) + (linkedPairs * 60) + highestBonus;
                var preservationValue = (bombs.Length * 60)
                    + (linkedPairs * 220)
                    + (wallCells.Length * 45)
                    + (entryCells.Length * 20)
                    + (movableEnemies.Length * 140)
                    + highestBonus
                    - (threatenedBombs * 80);

                return new Snapshot
                {
                    Bombs = bombs,
                    ActiveBombs = bombs.Length,
                    LinkedPairs = linkedPairs,
                    ThreatenedEnemies = threatenedEnemies,
                    HighestBonus = highestBonus,
                    PreferredMonsterId = SelectPreferredMonsterId(bombs, target),
                    FocusBomb = bombs.OrderByDescending(ScoreBomb).FirstOrDefault(),
                    FocusTarget = target,
                    WallCells = wallCells,
                    EntryCells = entryCells,
                    MovableEnemies = movableEnemies,
                    ThreatenedBombs = threatenedBombs,
                    PreservationValue = preservationValue,
                    ImmediateExplosionValue = threatenedEnemies * estimatedDamage,
                    WallCanStillBeExploited = wallCells.Length > 0
                        && (threatenedEnemies > 0 || movableEnemies.Length > 0)
                };
            }

            public int ScoreCellDanger(Cell cell)
            {
                if (cell == null)
                    return 0;

                if (WallCells.Any(entry => entry.Id == cell.Id))
                    return 1000;

                var point = new MapPoint(cell);
                var explosionDistance = Bombs.Length == 0
                    ? int.MaxValue
                    : Bombs.Min(bomb => (int)point.ManhattanDistanceTo(bomb.Position.Point));
                var wallDistance = WallCells.Length == 0
                    ? int.MaxValue
                    : WallCells.Min(entry => (int)point.ManhattanDistanceTo(new MapPoint(entry)));

                if (explosionDistance <= SummonedBomb.ExplosionZone)
                    return 500 - (explosionDistance * 50);

                return wallDistance == int.MaxValue ? 0 : Math.Max(0, 220 - (wallDistance * 35));
            }

            public int ScoreBombPlacement(Cell cell, int? monsterId)
            {
                if (cell == null)
                    return PreservationValue;

                var point = new MapPoint(cell);
                var createsWall = monsterId.HasValue && Bombs.Any(bomb =>
                    bomb.MonsterBombTemplate?.Template?.Id == monsterId.Value
                    && point.IsOnSameLine(bomb.Position.Point)
                    && point.ManhattanDistanceTo(bomb.Position.Point) > SummonedBomb.WallMinSize
                    && point.ManhattanDistanceTo(bomb.Position.Point) <= SummonedBomb.WallMaxSize + 1);
                var wallPayoff = 0;
                if (createsWall)
                {
                    var projected = Bombs
                        .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                        .Select(bomb => new RoublardTacticalBombState
                        {
                            Id = bomb.Id,
                            FamilyId = bomb.MonsterBombTemplate?.Template?.Id ?? 0,
                            BindingTemplateId = bomb.MonsterBombTemplate?.Id ?? 0,
                            CellId = bomb.Cell.Id,
                            IsCarried = bomb.IsCarried()
                        })
                        .Concat(new[]
                        {
                            new RoublardTacticalBombState
                            {
                                Id = double.MinValue,
                                FamilyId = monsterId.Value,
                                BindingTemplateId = Bombs
                                    .Where(bomb => bomb.MonsterBombTemplate?.Template?.Id == monsterId.Value)
                                    .Select(bomb => bomb.MonsterBombTemplate?.Id ?? 0)
                                    .FirstOrDefault(),
                                CellId = cell.Id
                            }
                        })
                        .ToArray();
                    var payoff = RoublardTacticalEvaluator.EvaluateWallCreation(
                        RoublardTacticalEvaluator.GetWallCellIds(projected),
                        projected.Select(bomb => bomb.CellId),
                        FocusTarget?.Cell != null ? new[] { FocusTarget.Cell.Id } : new short[0],
                        new short[0],
                        true);
                    wallPayoff = payoff.Accepted ? 500 : 0;
                }
                var enemyPressure = FocusTarget?.Cell == null
                    ? 0
                    : Math.Max(0, 180 - ((int)point.ManhattanDistanceTo(FocusTarget.Position.Point) * 35));

                return PreservationValue + enemyPressure + wallPayoff;
            }

            public int ScoreBombMove(SummonedBomb bomb, Cell destination)
            {
                if (bomb == null || destination == null)
                    return PreservationValue;

                var point = new MapPoint(destination);
                var createsWall = Bombs.Any(other => other != null
                    && other != bomb
                    && other.MonsterBombTemplate == bomb.MonsterBombTemplate
                    && point.IsOnSameLine(other.Position.Point)
                    && point.ManhattanDistanceTo(other.Position.Point) > SummonedBomb.WallMinSize
                    && point.ManhattanDistanceTo(other.Position.Point) <= SummonedBomb.WallMaxSize + 1);
                var breaksWall = bomb.Walls.Count > 0 && !createsWall;
                var enemyPressure = FocusTarget?.Cell == null
                    ? 0
                    : Math.Max(0, 180 - ((int)point.ManhattanDistanceTo(FocusTarget.Position.Point) * 35));

                return PreservationValue
                    + enemyPressure
                    + (createsWall ? 500 : 0)
                    - (breaksWall ? 700 : 0);
            }

            private static int CountLinkedPairs(SummonedBomb[] bombs)
            {
                var count = 0;
                for (var i = 0; i < bombs.Length; i++)
                {
                    for (var j = i + 1; j < bombs.Length; j++)
                    {
                        if (bombs[i].IsBoundWith(bombs[j]) || bombs[i].IsInExplosionZone(bombs[j]))
                            count++;
                    }
                }

                return count;
            }

            private static int CountThreatenedEnemies(
                AdventurerContext ctx,
                SummonedBomb[] bombs,
                Cell[] wallCells)
            {
                if (ctx.Enemies == null || bombs.Length == 0)
                    return 0;

                return ctx.Enemies.Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && (IsThreatened(enemy, bombs)
                        || wallCells.Any(cell => cell != null && enemy.Cell != null && cell.Id == enemy.Cell.Id)));
            }

            private static int CountThreatenedBombs(AdventurerContext ctx, SummonedBomb[] bombs)
            {
                if (ctx?.Enemies == null)
                    return 0;

                return bombs.Count(bomb => bomb != null
                    && bomb.IsAlive()
                    && (bomb.MaxLifePoints > 0
                        && bomb.LifePoints <= bomb.MaxLifePoints * 40 / 100
                        || ctx.Enemies.Any(enemy => enemy != null
                            && enemy.IsAlive()
                            && enemy.Cell != null
                            && enemy.AP > 0
                            && enemy.Position.Point.ManhattanDistanceTo(bomb.Position.Point)
                                <= Math.Max(1, enemy.MP) + 1)));
            }

            private static Cell[] FindWallCells(AdventurerContext ctx, SummonedBomb[] bombs)
            {
                if (ctx?.Fighter?.Fight?.Map?.Cells == null)
                    return new Cell[0];

                var ids = new System.Collections.Generic.HashSet<short>();
                for (var i = 0; i < bombs.Length; i++)
                {
                    for (var j = i + 1; j < bombs.Length; j++)
                    {
                        if (!bombs[i].IsBoundWith(bombs[j]))
                            continue;

                        foreach (var point in bombs[i].Position.Point.GetCellsOnLineBetween(bombs[j].Position.Point))
                            ids.Add(point.CellId);
                    }
                }

                return ids
                    .Where(id => id >= 0 && id < ctx.Fighter.Fight.Map.Cells.Length)
                    .Select(id => ctx.Fighter.Fight.Map.Cells[id])
                    .Where(cell => cell != null)
                    .OrderBy(cell => cell.Id)
                    .ToArray();
            }

            private static Cell[] FindEntryCells(AdventurerContext ctx, Cell[] wallCells)
            {
                if (ctx?.Fighter?.Fight?.Map?.Cells == null || wallCells.Length == 0)
                    return new Cell[0];

                var fight = ctx.Fighter.Fight;
                var wallIds = new System.Collections.Generic.HashSet<short>(wallCells.Select(cell => cell.Id));
                return wallCells
                    .SelectMany(cell => new MapPoint(cell).GetAdjacentCells())
                    .Where(point => point != null
                        && point.CellId >= 0
                        && point.CellId < fight.Map.Cells.Length
                        && !wallIds.Contains(point.CellId))
                    .Select(point => fight.Map.Cells[point.CellId])
                    .Where(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && fight.GetOneFighter(cell) == null)
                    .GroupBy(cell => cell.Id)
                    .Select(group => group.First())
                    .OrderBy(cell => cell.Id)
                    .ToArray();
            }

            private static FightActor[] FindMovableEnemies(AdventurerContext ctx, Cell[] entryCells)
            {
                if (ctx?.Enemies == null || entryCells.Length == 0)
                    return new FightActor[0];

                return ctx.Enemies
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                    .Where(enemy => entryCells.Any(cell => enemy.Position.Point.ManhattanDistanceTo(new MapPoint(cell)) <= 5))
                    .OrderBy(enemy => enemy.Id)
                    .ToArray();
            }

            private static bool IsThreatened(FightActor enemy, SummonedBomb[] bombs)
            {
                return bombs.Any(bomb => bomb.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= SummonedBomb.ExplosionZone)
                    || bombs.Any(bomb => bomb.Walls.Any(wall => wall.Contains(enemy.Cell)));
            }

            private static int? SelectPreferredMonsterId(SummonedBomb[] bombs, FightActor target)
            {
                if (bombs.Length == 0)
                    return null;

                return bombs
                    .GroupBy(entry => entry.MonsterBombTemplate.Template.Id)
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => target == null ? 0 : group.Min(bomb => bomb.Position.Point.ManhattanDistanceTo(target.Position.Point)))
                    .Select(group => (int?)group.Key)
                    .FirstOrDefault();
            }
        }

        public static int ScoreBomb(SummonedBomb bomb)
        {
            if (bomb == null)
                return 0;

            return bomb.DamageBonusPercent + (bomb.Walls.Count * 40) + (bomb.GetBombsBoundedWith().Length * 20);
        }

        public static Cell FindBombPlacementCell(AdventurerContext ctx, FightActor target, Snapshot snapshot)
        {
            if (ctx.Fighter == null || ctx.Fighter.Fight == null || target == null)
                return target?.Cell;

            var fight = ctx.Fighter.Fight;
            var sourcePoint = snapshot.FocusBomb != null ? snapshot.FocusBomb.Position.Point : ctx.Fighter.Position.Point;

            var candidates = target.Position.Point
                .GetAdjacentCells(cellId => fight.IsCellFree(fight.Map.Cells[cellId]))
                .OrderBy(point => point.ManhattanDistanceTo(sourcePoint))
                .Select(point => fight.Map.Cells[point.CellId])
                .ToArray();

            return candidates.FirstOrDefault(cell => IsSafeBombCell(ctx, cell))
                ?? candidates.FirstOrDefault()
                ?? target.Cell;
        }

        private static bool IsSafeBombCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .All(ally => point.ManhattanDistanceTo(ally.Position.Point) > SummonedBomb.ExplosionZone);
        }

        public static int[] GetBombSpellPriority(AdventurerContext ctx, Snapshot snapshot)
        {
            var list = new System.Collections.Generic.List<int>();
            if (snapshot.PreferredMonsterId.HasValue)
            {
                switch ((MonsterIdEnum)snapshot.PreferredMonsterId.Value)
                {
                    case MonsterIdEnum.EXPLOBOMBE:
                        AddKnownBombVariant(list, ctx, 13444, 13471);
                        break;
                    case MonsterIdEnum.TORNABOMBE:
                        AddKnownBombVariant(list, ctx, 13435, 13474);
                        break;
                    case MonsterIdEnum.BOMBE_A_EAU:
                        AddKnownBombVariant(list, ctx, 13436, 13478);
                        break;
                    case MonsterIdEnum.SISMOBOMBE:
                        AddKnownBombVariant(list, ctx, 13491, 13486);
                        break;
                }
            }

            switch (ctx.DominantElement)
            {
                case AdventurerElement.Fire:
                    AddKnownBombVariant(list, ctx, 13444, 13471);
                    break;
                case AdventurerElement.Air:
                    AddKnownBombVariant(list, ctx, 13435, 13474);
                    break;
                case AdventurerElement.Water:
                    AddKnownBombVariant(list, ctx, 13436, 13478);
                    break;
                case AdventurerElement.Earth:
                    AddKnownBombVariant(list, ctx, 13491, 13486);
                    break;
            }

            AddKnownBombVariant(list, ctx, 13444, 13471);
            AddKnownBombVariant(list, ctx, 13435, 13474);
            AddKnownBombVariant(list, ctx, 13436, 13478);
            AddKnownBombVariant(list, ctx, 13491, 13486);
            return list.Distinct().ToArray();
        }

        private static void AddKnownBombVariant(
            System.Collections.Generic.ICollection<int> list,
            AdventurerContext ctx,
            int baseSpellId,
            int resilientSpellId)
        {
            if (ctx?.Fighter?.GetSpell(baseSpellId) != null)
                list.Add(baseSpellId);
            if (ctx?.Fighter?.GetSpell(resilientSpellId) != null)
                list.Add(resilientSpellId);
            if (ctx?.Fighter == null
                || ctx.Fighter.GetSpell(baseSpellId) == null && ctx.Fighter.GetSpell(resilientSpellId) == null)
            {
                list.Add(baseSpellId);
            }
        }
    }
}
