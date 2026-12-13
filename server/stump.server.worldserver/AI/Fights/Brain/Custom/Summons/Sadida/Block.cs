using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Spells;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.LA_BLOQUEUSE_115)]
    public class BlockBrain : Brain
    {
        public BlockBrain(AIFighter fighter) : base(fighter)
        {
            fighter.Team.FighterAdded += OnFighterAdded;
        }

        void OnFighterAdded(FightTeam team, FightActor fighter)
        {
            if (fighter != Fighter)
                return;
        }

        public override void Play()
        {
            var target = Environment.GetNearestEnemy();

            if (target == null)
            {
                ExecuteRandomMove();
                return;
            }

            foreach (var spell in Fighter.Spells.Values)
            {
                if (spell == null)
                    continue;

                var selector = new PrioritySelector();

                selector.AddChild(new PrioritySelector(
                    new Decorator(
                        ctx => Fighter.CanCastSpell(spell, target.Cell) == SpellCastResult.OK,
                        new Sequence(
                            new SpellCastAction(Fighter, spell, target.Cell, true))),
                    new Sequence(
                        new MoveNearTo(Fighter, target),
                        new Decorator(
                            ctx => Fighter.CanCastSpell(spell, target.Cell) == SpellCastResult.OK,
                            new Sequence(
                                new SpellCastAction(Fighter, spell, target.Cell, true))))));

                foreach (var action in selector.Execute(this)) { }
            }
        }

        private void ExecuteRandomMove()
        {
            var selector = new PrioritySelector();
            selector.AddChild(new Decorator(new RandomMove(Fighter)));
            foreach (var action in selector.Execute(this)) { }
        }
    }
}
