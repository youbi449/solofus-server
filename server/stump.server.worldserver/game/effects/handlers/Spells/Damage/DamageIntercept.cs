using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage
{
    [EffectHandler(EffectsEnum.Effect_DamageIntercept)]
    public class DamageIntercept : SpellEffectHandler
    {
        private const int EgideSpellId = 13018;
        private const int EgideAuraSpellId = 29086;
        private const int LivingBagSpellId = 13328;
        private const int LivingBagMonsterId = 5830;
        private const int SoulBreakerSpellId = 13849;

        private readonly Dictionary<TriggerBuff, FightActor> m_interceptorOverrides =
            new Dictionary<TriggerBuff, FightActor>();

        public DamageIntercept(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
            DefaultDispellableStatus = FightDispellableEnum.DISPELLABLE_BY_DEATH;

        }

        public override bool CanApply() => !GetAffectedActors().Any(x => x.GetBuffs(y => y.Effect.EffectId == EffectsEnum.Effect_DamageIntercept).Any());

        protected override bool InternalApply()
        {
            var interceptorOverride = ResolveSpellSpecificInterceptor();

            foreach (var actor in GetAffectedActors())
            {
                var buff = (TriggerBuff)AddTriggerBuff(actor, TriggerBuffApply);
                if (interceptorOverride != null)
                    m_interceptorOverrides[buff] = interceptorOverride;
            }

            return true;
        }

        private FightActor ResolveSpellSpecificInterceptor()
        {
            if (Spell.Id == SoulBreakerSpellId)
            {
                var turret = Fight.GetOneFighter(TargetedCell) as SummonedTurret;
                if (turret != null && turret.IsAlive() && Caster.IsFriendlyWith(turret))
                    return turret;
            }

            if (Spell.Id == LivingBagSpellId)
            {
                var bag = Fight.GetOneFighter(TargetedCell) as SummonedMonster;
                if (bag != null
                    && bag.IsAlive()
                    && Caster.IsFriendlyWith(bag)
                    && bag.Monster.Template.Id == LivingBagMonsterId
                    && bag.SummoningEffect != null
                    && bag.SummoningEffect.Spell.Id == LivingBagSpellId)
                {
                    return bag;
                }
            }

            if (Spell.Id == EgideAuraSpellId &&
                MarkTrigger != null &&
                MarkTrigger.CastedSpell != null &&
                MarkTrigger.CastedSpell.Id == EgideSpellId)
            {
                var shield = Fight.GetOneFighter(MarkTrigger.CenterCell) as SummonedMonster;
                if (shield != null &&
                    shield.IsAlive() &&
                    Caster.IsFriendlyWith(shield) &&
                    shield.SummoningEffect != null &&
                    shield.SummoningEffect.Spell.Id == EgideSpellId)
                {
                    return shield;
                }
            }

            return null;
        }

        public void TriggerBuffApply(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            var target = buff.Target;

            if (target == null)
                return;

            var damage = token as Fights.Damage;
            if (damage == null || damage.Amount == 0)
                return;

            damage.IgnoreDamageBoost = true;
            damage.IgnoreDamageReduction = true;
            damage.Generated = true;

            FightActor interceptor;
            if (!m_interceptorOverrides.TryGetValue(buff, out interceptor))
                interceptor = Caster;

            // Spell-specific interceptors (Égide / Brise l'Âme) must receive
            // the redirected hit themselves. If that object died, the
            // protection simply stops instead of falling back to the summoner.
            if (interceptor == null || !interceptor.IsAlive())
                return;

            // first, apply damage to sacrifier/interceptor
            interceptor.InflictDamage(damage);

            // then, negate damage given to target
            damage.Amount = 0;
        }
    }
}
