using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Heal
{
    [EffectHandler(EffectsEnum.Effect_HealPercentOfDamageDealt)]
    public class HealPercentOfDamageDealt : SpellEffectHandler
    {
        public HealPercentOfDamageDealt(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var integerEffect = GenerateEffect();

            if (integerEffect == null)
                return false;

            foreach (var actor in GetAffectedActors())
            {
                AddTriggerBuff(actor, BuffTriggerType.AfterAttack, OnAfterAttack);
            }

            return true;
        }

        static void OnAfterAttack(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            var damage = token as Fights.Damage;

            if (damage == null || damage.Amount <= 0)
                return;

            if (damage.School == EffectSchoolEnum.Healing || damage.School == EffectSchoolEnum.Pushback)
                return;

            var healAmount = (int)(damage.Amount * (buff.Dice.DiceNum / 100.0));

            if (healAmount > 0)
                buff.Target.Heal(healAmount, buff.Target, true);
        }
    }
}
