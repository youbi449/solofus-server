using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Spells;
using TreeSharp;
using Spell = Stump.Server.WorldServer.Game.Spells.Spell;

namespace Stump.Server.WorldServer.AI.Fights.Actions
{
    public class SpellCastAction : AIAction
    {
        public const int MaxCastLimit = 20;

        public SpellCastAction(FightActor fighter, Spell spell, Cell target)
            : base(fighter)
        {
            Spell = spell;
            Target = target;
        }

        public SpellCastAction(FightActor fighter, Spell spell, Cell target, bool multipleCast)
            : base(fighter)
        {
            Spell = spell;
            Target = target;
            MultipleCast = multipleCast;
        }

        public Spell Spell
        {
            get;
            private set;
        }

        public Cell Target
        {
            get;
            private set;
        }

        public bool MultipleCast
        {
            get;
            set;
        }

        protected override RunStatus Run(object context)
        {
            if (Spell == null)
                return RunStatus.Failure;

            var silentCheck = new SpellCastInformations(Fighter, Spell, Target) { Silent = true };
            if (Fighter.CanCastSpell(silentCheck) != SpellCastResult.OK)
                return RunStatus.Failure;

            var i = 0;
            var castSucceeded = false;
            do
            {
                if (!Fighter.CastSpell(Spell, Target))
                    break;

                castSucceeded = true;
                i++;
            } while (MultipleCast && Fighter.CanCastSpell(new SpellCastInformations(Fighter, Spell, Target) { Silent = true }) == SpellCastResult.OK && i <= MaxCastLimit);

            return castSucceeded ? RunStatus.Success : RunStatus.Failure;
        }
    }
}
