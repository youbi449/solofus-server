using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.ROUBLABOT)]
    public sealed class Tymobot : Brain
    {
        private const int Poussette = 13451;
        private const int Aspirateur = 13452;
        private bool m_expiring;

        public Tymobot(AIFighter fighter)
            : base(fighter)
        {
            // The monster row does not reliably expose both control spells.
            // Roublabot must always have its documented push and pull kit.
            AddControlSpellIfAvailable(fighter, Poussette);
            AddControlSpellIfAvailable(fighter, Aspirateur);

            fighter.TurnPassed += OnTurnPassed;
        }

        private static void AddControlSpellIfAvailable(AIFighter fighter, int spellId)
        {
            if (fighter.Spells.ContainsKey(spellId))
                return;

            if (SpellManager.Instance.GetSpellTemplate(spellId) != null)
                fighter.Spells.Add(spellId, new Spell(spellId, 1));
        }

        public override void Play()
        {
            var walls = GetOwnedWallCells().ToArray();
            var enemies = Fighter.Fight.GetAllFighters()
                .Where(actor => actor != null && actor.IsAlive() && Fighter.IsEnnemyWith(actor) && actor.Cell != null)
                .ToArray();

            foreach (var wall in walls)
            {
                foreach (var enemy in enemies)
                {
                    if (TryPushIntoWall(enemy, wall) || TryPullIntoWall(enemy, wall))
                        return;
                }
            }

            var nearestEnemy = enemies
                .OrderBy(actor => Fighter.Position.Point.ManhattanDistanceTo(actor.Position.Point))
                .FirstOrDefault();
            if (nearestEnemy == null)
                return;

            foreach (var action in new MoveNearTo(Fighter, nearestEnemy).Execute(this))
            {
            }
        }

        private bool TryPushIntoWall(FightActor enemy, Cell wall)
        {
            var spell = Fighter.GetSpell(Poussette);
            if (spell == null || enemy == null || wall == null
                || !Fighter.Position.Point.IsAdjacentTo(enemy.Position.Point)
                || !enemy.Position.Point.IsOnSameLine(new MapPoint(wall))
                || !enemy.Position.Point.IsBetween(Fighter.Position.Point, new MapPoint(wall)))
            {
                return false;
            }

            return Fighter.CanCastSpell(spell, wall) == SpellCastResult.OK
                && Fighter.CastSpell(spell, wall);
        }

        private bool TryPullIntoWall(FightActor enemy, Cell wall)
        {
            var spell = Fighter.GetSpell(Aspirateur);
            if (spell == null || enemy == null || wall == null)
            {
                return false;
            }

            // Aspirateur searches the ray from the bot to its targeted cell
            // and attracts the first fighter found there. Use that exact ray:
            // the enemy has to be found before the wall cell.
            var direction = Fighter.Position.Point.OrientationTo(new MapPoint(wall));
            var enemyFound = false;
            var range = (int)spell.CurrentSpellLevel.Range;
            for (var distance = 1; distance <= range; distance++)
            {
                var point = Fighter.Position.Point.GetCellInDirection(direction, (short)distance);
                if (point == null || point.CellId < 0 || point.CellId >= Fighter.Fight.Map.Cells.Length)
                    break;

                if (point.CellId == wall.Id)
                    break;

                var rayCell = Fighter.Fight.Map.Cells[point.CellId];
                var firstActor = Fighter.Fight.GetOneFighter(rayCell);
                if (firstActor != null)
                {
                    enemyFound = firstActor == enemy;
                    break;
                }
            }

            if (!enemyFound)
                return false;

            // Aspirateur must target a cell beyond the enemy. The enemy itself
            // naturally blocks this ray, so bypass only that LOS gate; range,
            // AP and all other normal cast checks still apply.
            return Fighter.CastSpell(spell, wall, SpellCastResult.NO_LOS);
        }

        private IEnumerable<Cell> GetOwnedWallCells()
        {
            var bombs = Fighter.Fight.GetAllFighters<SummonedBomb>()
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Summoner == Fighter.Summoner)
                .ToArray();

            return bombs
                .SelectMany(bomb => bombs
                    .Where(other => other != bomb && bomb.IsBoundWith(other))
                    .SelectMany(other => bomb.Position.Point.GetCellsOnLineBetween(other.Position.Point))
                    .Where(point => point != null && point.CellId != bomb.Cell.Id)
                    .Select(point => Fighter.Fight.Map.Cells[point.CellId]))
                .Where(cell => cell != null && cell.Id != Fighter.Cell.Id)
                .GroupBy(cell => cell.Id)
                .Select(group => group.First());
        }

        private void OnTurnPassed(FightActor fighter)
        {
            if (fighter != Fighter || m_expiring)
                return;

            // Die() ends the current turn too. Without this guard, that end
            // re-enters TurnPassed and recurses until the server crashes.
            m_expiring = true;
            Fighter.TurnPassed -= OnTurnPassed;
            using (Fighter.Fight.StartSequence(SequenceTypeEnum.SEQUENCE_TURN_END))
            {
                Fighter.Die(fighter);
            }
        }
    }
}
