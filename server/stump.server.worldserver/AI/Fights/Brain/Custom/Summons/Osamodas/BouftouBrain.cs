using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.BOUFTOU, (int)MonsterIdEnum.BOUFTOU_NOIR_4564, (int)MonsterIdEnum.BOUFTON)]
    public class BouftouBrain : Brain
    {
        public BouftouBrain(AIFighter fighter)
            : base(fighter)
        {
        }

        public override void Play()
        {
            Environment.ResetMoveZone();
            SpellSelector.AnalysePossibilities();
            ExecuteSpellCast();

            // Le bouftou fonce au cac et y reste : pas de repli
            if (!Fighter.CanMove())
                return;

            var nearestEnemy = Environment.GetNearestEnemy();
            if (nearestEnemy == null)
                return;

            foreach (var action in new MoveNearTo(Fighter, nearestEnemy).Execute(this)) { }
        }
    }
}
