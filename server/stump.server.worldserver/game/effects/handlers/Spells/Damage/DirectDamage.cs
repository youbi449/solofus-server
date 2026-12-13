using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Handlers.Actions;
using Spell = Stump.Server.WorldServer.Game.Spells.Spell;
using Stump.Server.WorldServer.Game.Spells.Casts;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage
{
    [EffectHandler(EffectsEnum.Effect_DamageWater)]
    [EffectHandler(EffectsEnum.Effect_DamageEarth)]
    [EffectHandler(EffectsEnum.Effect_DamageAir)]
    [EffectHandler(EffectsEnum.Effect_DamageFire)]
    [EffectHandler(EffectsEnum.Effect_DamageNeutral)]
    public class DirectDamage : SpellEffectHandler
    {
        private const int TourbiereSpellId = 13358;
        private const int TourbiereBaseDamagePerUsedMp = 5;

        // Keep code compatible with environments lacking NLog; guard logging
        public DirectDamage(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
            BuffTriggerType = BuffTriggerType.Unknown;
        }

        public BuffTriggerType BuffTriggerType
        {
            get;
            set;
        }

        protected override bool InternalApply()
        {
            if (IsCastByPortal)
            {
                double coef = (double)(((double)(2 * CastHandler.m_CastDistance) + 25d) / 100);
                Efficiency += coef;
            }
            // Generic correction moved to base: SpellEffectHandler.GetAffectedActors handles ring fallback.

            var affectedActors = GetAffectedActors().ToArray();
            // Optional AoE debug could be added with a logger here if available

            foreach (var actor in affectedActors)
            {
                if (Effect.Duration != 0 || Effect.Delay != 0)
                {
                    if(Caster.IsPoisonSpellCast(Spell)) BuffTriggerType = BuffTriggerType.OnTurnBegin;
                    if (BuffTriggerType == BuffTriggerType.Unknown)
                        AddTriggerBuff(actor, DamageBuffTrigger);
                    else
                        AddTriggerBuff(actor, BuffTriggerType, DamageBuffTrigger);
                }
                else
                {
                    // spell reflected
                    var buff = actor.GetBestReflectionBuff();
                    if (buff != null && buff.ReflectedLevel >= Spell.CurrentLevel
                        && Spell.Template.Id != 0 && !Caster.IsIndirectSpellCast(Spell) && !Caster.IsPoisonSpellCast(Spell))
                    {
                        NotifySpellReflected(actor);

                        var damage = CreateDamage(Caster.Cell, null);
                        damage.ReflectedDamages = true;
                        damage.MarkTrigger = MarkTrigger;
                        damage.IsCritical = Critical;
                        damage.GenerateDamages();
                        damage.Amount = (short)(damage.Amount * Efficiency);

                        Caster.InflictDamage(damage);

                        if (buff.Duration <= 0)
                            actor.RemoveBuff(buff);
                    }
                    else
                    {                        
                        var damage = CreateDamage(TargetedCell, EffectZone);
                        damage.MarkTrigger = MarkTrigger;
                        damage.IsCritical = Critical;
                        damage.GenerateDamages();
                        damage.Amount = (short)(damage.Amount * Efficiency);
                        actor.InflictDamage(damage);
                    }
                }
            }

            return true;
        }

        private Fights.Damage CreateDamage(Cell targetCell, Stump.Server.WorldServer.Game.Maps.Cells.Shapes.Zone zone)
        {
            var damage = new Fights.Damage(Dice, GetEffectSchool(Dice.EffectId), Caster, Spell, targetCell, zone);

            // Tourbiere (13358): its CCMPARR SpellBoost row is ForClientOnly
            // metadata.  2.73 describes the current hit as gaining +5 base
            // damage for every MP the caster has already spent on movement in
            // this turn.  MP removed by an enemy must not count, hence the
            // movement-only counter rather than Stats.MP.Used.
            if (Spell.Id == TourbiereSpellId && Caster.MovementMPUsedThisTurn > 0)
            {
                var boost = Caster.MovementMPUsedThisTurn * TourbiereBaseDamagePerUsedMp;
                damage.BaseMinDamages += boost;
                damage.BaseMaxDamages += boost;
            }

            return damage;
        }

        void DamageBuffTrigger(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            var damages = token as Fights.Damage;

            if (damages != null && (damages.Spell == null || damages.ReflectedDamages))
                return;

            var damage = new Fights.Damage(buff.Dice, GetEffectSchool(Dice.EffectId), buff.Caster, null, buff.Target.Cell)
            {
                IsCritical = buff.Critical,
                ReflectedDamages = true
            };

            damage.GenerateDamages();
            damage.Amount = (short)(damage.Amount * buff.Efficiency);

            buff.Target.InflictDamage(damage);
        }

        public static EffectSchoolEnum GetEffectSchool(EffectsEnum effect)
        {
            switch (effect)
            {
                case EffectsEnum.Effect_DamageWater:
                    return EffectSchoolEnum.Water;
                case EffectsEnum.Effect_DamageEarth:
                    return EffectSchoolEnum.Earth;
                case EffectsEnum.Effect_DamageAir:
                    return EffectSchoolEnum.Air;
                case EffectsEnum.Effect_DamageFire:
                    return EffectSchoolEnum.Fire;
                case EffectsEnum.Effect_DamageNeutral:
                    return EffectSchoolEnum.Neutral;
                default:
                    throw new Exception(string.Format("Effect {0} has not associated School Type", effect));
            }
        }

        

        void NotifySpellReflected(FightActor source)
        {
            ActionsHandler.SendGameActionFightReflectSpellMessage(Fight.Clients, Caster, source);
        }
    }
}
