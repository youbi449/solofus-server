using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.DRAGONNET_ROUGE_4565, (int)MonsterIdEnum.DRAGONNET_NOIR)]
    public class DragonnetBrain : Brain
    {
        private const int DragonfireSpellId = 7052;
        private const int DragonhealSpellId = 7104;

        public DragonnetBrain(AIFighter fighter)
            : base(fighter)
        {
        }

        public override void Play()
        {
            var enemy = Fighter.Fight.GetAllFighters(entry => entry.IsAlive()
                    && entry.IsEnnemyWith(Fighter)
                    && entry.IsVisibleFor(Fighter))
                .OrderBy(entry => Fighter.Position.Point.ManhattanDistanceTo(entry.Position.Point))
                .FirstOrDefault();

            var attack = Spells.ContainsKey(DragonfireSpellId) ? Spells[DragonfireSpellId] : null;
            if (attack != null && enemy != null)
            {
                if (TryCast(attack, enemy))
                {
                    ExecuteRetreatAfterAttack();
                    return;
                }

                foreach (var action in new MoveNearTo(Fighter, enemy).Execute(this)) { }

                if (TryCast(attack, enemy))
                {
                    ExecuteRetreatAfterAttack();
                    return;
                }
            }

            var heal = Spells.ContainsKey(DragonhealSpellId) ? Spells[DragonhealSpellId] : null;
            var ally = Fighter.Team.GetAllFighters(entry => entry.IsAlive()
                    && entry != Fighter
                    && entry.LifePoints < entry.MaxLifePoints
                    && entry.IsVisibleFor(Fighter))
                .OrderBy(entry => (double)entry.LifePoints / entry.MaxLifePoints)
                .FirstOrDefault();

            if (heal != null && ally != null && TryCast(heal, ally))
                return;

            if (enemy != null)
                foreach (var action in new MoveNearTo(Fighter, enemy).Execute(this)) { }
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

        private bool TryCast(Spell spell, FightActor target)
        {
            if (spell == null || target == null || Fighter.AP < spell.CurrentSpellLevel.ApCost)
                return false;

            if (Fighter.CanCastSpell(spell, target.Cell) != SpellCastResult.OK)
                return false;

            return Fighter.CastSpell(spell, target.Cell);
        }
    }
}
