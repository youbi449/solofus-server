using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Buffs
{
    [EffectHandler(EffectsEnum.Effect_IncreaseFinalHealPercent)]
    public class IncreaseFinalHealPercent : SpellEffectHandler
    {
        public IncreaseFinalHealPercent(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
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
                AddTriggerBuff(actor, BuffTriggerType.OnHeal, OnHealTriggered);
            }

            return true;
        }

        static void OnHealTriggered(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            var damage = token as Fights.Damage;

            if (damage == null || damage.Amount <= 0)
                return;

            damage.Amount = (int)Math.Round(damage.Amount * (1 + buff.Dice.DiceNum / 100.0));
        }
    }
}
