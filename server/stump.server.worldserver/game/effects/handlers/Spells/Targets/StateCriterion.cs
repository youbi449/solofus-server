using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets
{
    public class StateCriterion : TargetCriterion
    {
        public StateCriterion(int state, bool caster, bool required)
        {
            State = state;
            Caster = caster;
            Required = required;
        }

        public int State
        {
            get;
            set;
        }

        public bool Caster
        {
            get;
            set;
        }

        public bool Required
        {
            get;
            set;
        }

        public override bool IsDisjonction => false;

        public override bool IsTargetValid(FightActor actor, SpellEffectHandler handler)
        {
            if (Caster)
                return Required ? HasStateOrAlias(handler.Caster, State) : !HasStateOrAlias(handler.Caster, State);

            return Required ? HasStateOrAlias(actor, State) : !HasStateOrAlias(actor, State);
        }

        private static bool HasStateOrAlias(FightActor actor, int state)
        {
            if (actor == null)
                return false;

            if (actor.HasState(state))
                return true;

            switch (state)
            {
                case 432:
                    return actor.HasState(451);
                case 433:
                    return actor.HasState(452);
                case 434:
                    return actor.HasState(453);
                case 599:
                    return actor.HasState(644);
                default:
                    return false;
            }
        }
    }
}
