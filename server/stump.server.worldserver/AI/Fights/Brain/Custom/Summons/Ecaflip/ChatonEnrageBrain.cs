using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.CHATON_ENRAGE)]
    public class ChatonEnrageBrain : Brain
    {
        private const int ChatataqueSpellId = 209;

        public ChatonEnrageBrain(AIFighter fighter)
            : base(fighter)
        {
        }

        public override void Play()
        {
            var spell = Spells.ContainsKey(ChatataqueSpellId) ? Spells[ChatataqueSpellId] : null;
            var target = Fighter.Fight.GetAllFighters()
                .Where(fighter => fighter.IsAlive()
                    && fighter.Team != Fighter.Team
                    && fighter.IsVisibleFor(Fighter))
                .OrderBy(fighter => Fighter.Position.Point.ManhattanDistanceTo(fighter.Position.Point))
                .ThenBy(fighter => fighter.LifePoints)
                .FirstOrDefault();

            if (spell == null || target == null)
            {
                ExecuteRandomMove();
                return;
            }

            if (TryCastHostileSpell(spell, target))
                return;

            foreach (var action in new MoveNearTo(Fighter, target).Execute(this)) { }
            TryCastHostileSpell(spell, target);
        }

        private bool TryCastHostileSpell(Spell spell, FightActor target)
        {
            if (spell == null || target == null || target.Team == Fighter.Team)
                return false;

            if (Fighter.CanCastSpell(spell, target.Cell) != SpellCastResult.OK)
                return false;

            return Fighter.CastSpell(spell, target.Cell);
        }

        private void ExecuteRandomMove()
        {
            var selector = new PrioritySelector();
            selector.AddChild(new Decorator(new RandomMove(Fighter)));
            foreach (var action in selector.Execute(this)) { }
        }
    }
}
