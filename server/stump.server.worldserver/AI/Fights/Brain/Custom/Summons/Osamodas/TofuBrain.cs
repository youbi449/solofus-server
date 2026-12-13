using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    public abstract class TofuBrain : Brain
    {
        protected TofuBrain(AIFighter fighter)
            : base(fighter)
        {
        }

        public override void Play()
        {
            Environment.ResetMoveZone();
            SpellSelector.AnalysePossibilities();
            ExecuteSpellCast();
            ExecuteRetreatAfterAttack();
        }

        private void ExecuteRetreatAfterAttack()
        {
            if (!Fighter.CanMove())
                return;

            var retreatAction = new RetreatFromAction(Fighter);
            foreach (var result in retreatAction.Execute(this))
            {
                if (result == RunStatus.Success)
                    return;
            }
        }
    }
}
