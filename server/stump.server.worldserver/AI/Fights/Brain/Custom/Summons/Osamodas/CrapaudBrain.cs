using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.CRAPAUD_NOIR, (int)MonsterIdEnum.CRAPAUD_ALBINOS, (int)MonsterIdEnum.CRAPAUD_BAVEUX)]
    public class CrapaudBrain : Brain
    {
        public CrapaudBrain(AIFighter fighter)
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
