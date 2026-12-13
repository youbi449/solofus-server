using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Spells;
using TreeSharp;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.SAC_ANIME)]
    public class LivingBagBrain : Brain
    {
        public LivingBagBrain(AIFighter fighter)
            : base(fighter)
        {
            fighter.Team.FighterAdded += OnFighterAdded;
        }

        void OnFighterAdded(FightTeam team, FightActor fighter)
        {
            if (fighter != Fighter)
                return;

            fighter.CastAutoSpell(new Spell((int)SpellIdEnum.BAGRIFICE_3252, 1), fighter.Cell);
        }

        public override void Play()
        {
            // Priority 1: Always try to flee from enemies
            var enemies = Environment.GetVisibleEnemies().ToArray();
            
            if (enemies.Length > 0)
            {
                // Check if we're too close to enemies (within 2 cells)
                var nearestEnemy = enemies.OrderBy(e => e.Position.Point.ManhattanDistanceTo(Fighter.Position.Point)).First();
                var distanceToNearest = nearestEnemy.Position.Point.ManhattanDistanceTo(Fighter.Position.Point);
                
                if (distanceToNearest <= 2)
                {
                    // We're too close, flee immediately
                    var fleeAction = new FleeAction(Fighter);
                    foreach (var result in fleeAction.Execute(this))
                    {
                        if (result == RunStatus.Success)
                            return; // Successfully fled, end turn
                    }
                }
            }

            // Priority 2: If no immediate threat, try to stay in a safe position
            // Move away from enemies while staying close to allies
            var allies = Fighter.Fight.GetAllFighters(entry => entry.IsFriendlyWith(Fighter) && entry != Fighter && Fighter.CanSee(entry)).ToArray();
            var safeCell = GetSafePosition(allies, enemies);
            
            if (safeCell != null && safeCell.Id != Fighter.Cell.Id)
            {
                var moveAction = new MoveAction(Fighter, safeCell);
                foreach (var result in moveAction.Execute(this))
                {
                    if (result == RunStatus.Success)
                        return; // Successfully moved to safe position
                }
            }

            // Priority 3: If we can't find a safe position, use default flee behavior
            var defaultFleeAction = new FleeAction(Fighter);
            foreach (var result in defaultFleeAction.Execute(this))
            {
                if (result == RunStatus.Success)
                    return;
            }
        }

        private Cell GetSafePosition(FightActor[] allies, FightActor[] enemies)
        {
            var moveZone = Environment.GetMoveZone();
            var bestCell = (Cell)null;
            var bestScore = -1;

            foreach (var point in moveZone)
            {
                var cell = Fighter.Map.Cells[point.CellId];
                if (!cell.Walkable) continue;

                var score = 0;

                // Bonus for being close to allies (but not too close)
                foreach (var ally in allies)
                {
                    var distanceToAlly = point.ManhattanDistanceTo(ally.Position.Point);
                    if (distanceToAlly <= 3) // Stay within 3 cells of allies
                        score += 5;
                    else if (distanceToAlly <= 6) // Acceptable distance
                        score += 2;
                }

                // Penalty for being close to enemies
                foreach (var enemy in enemies)
                {
                    var distanceToEnemy = point.ManhattanDistanceTo(enemy.Position.Point);
                    if (distanceToEnemy <= 2) // Too close to enemy
                        score -= 20;
                    else if (distanceToEnemy <= 4) // Close to enemy
                        score -= 10;
                    else if (distanceToEnemy <= 6) // Moderate distance
                        score -= 5;
                }

                // Bonus for being in a corner or edge (harder to reach)
                var adjacentCells = point.GetAdjacentCells();
                var walkableAdjacent = adjacentCells.Count(p => Fighter.Map.Cells[p.CellId].Walkable);
                if (walkableAdjacent <= 3) // Fewer adjacent cells = safer position
                    score += 3;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestCell = cell;
                }
            }

            return bestCell;
        }
    }

    [BrainIdentifier((int)MonsterIdEnum.MUSETTE_ANIMEE)]
    public class MusetteBrain : Brain
    {
        public MusetteBrain(AIFighter fighter)
            : base(fighter)
        {
            fighter.Team.FighterAdded += OnFighterAdded;
        }

        void OnFighterAdded(FightTeam team, FightActor fighter)
        {
            if (fighter != Fighter)
                return;

            fighter.CastAutoSpell(new Spell((int)SpellIdEnum.SHARING_9549, 1), fighter.Cell);
        }
    }

    [BrainIdentifier((int)MonsterIdEnum.PELLE_ANIMEE)]
    [BrainIdentifier((int)MonsterIdEnum.BECHE_ANIMEE)]
    [BrainIdentifier((int)MonsterIdEnum.COFFRE_ANIME)]
    [BrainIdentifier((int)MonsterIdEnum.COFFRE_REGENERANT)]
    public class EnuBrain : Brain
    {
        public EnuBrain(AIFighter fighter)
            : base(fighter)
        {
            fighter.Team.FighterAdded += OnFighterAdded;
        }

        void OnFighterAdded(FightTeam team, FightActor fighter)
        {
            if (fighter != Fighter)
                return;

            fighter.CastAutoSpell(new Spell((int)SpellIdEnum.FRASCH_9556, 1), fighter.Cell);
        }
    }
}
