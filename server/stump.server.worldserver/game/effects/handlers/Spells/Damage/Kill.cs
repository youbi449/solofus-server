using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells.Casts;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage
{
    [EffectHandler(EffectsEnum.Effect_Kill)]
    public class Kill : SpellEffectHandler
    {
        public Kill(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
            base.Priority = 9999;
        }

        protected override bool InternalApply()
        {
            foreach (var actor in GetAffectedActors())
            {
                if (Effect.Duration != 0 || Effect.Delay != 0)
                {
                    // Sac Animé (13328) : la donnee 2.73 pose un Kill retarde sur le lanceur ("C")
                    // dans un sort d'invocation. L'expiration du sac est deja portee par le sort
                    // du sac lui-meme ; tuer l'invocateur au bout du delai est un faux positif.
                    if (IsSummonerSelfKill(actor))
                        continue;

                    AddTriggerBuff(actor, KillTrigger);
                }
                else
                {
                    var ascendedInformo = Spell != null && Spell.Id == OsamodasSummonChargeRules.AscendantSpellId
                        ? actor as SummonedMonster
                        : null;
                    var transferMotivatingShot = ascendedInformo != null
                        && ascendedInformo.GetBuffs(buff => buff.Spell != null && buff.Spell.Id == 12554).Any();

                    actor.Die(Caster);

                    if (ascendedInformo != null
                        && ascendedInformo.Monster.Template.Id == OsamodasSummonChargeRules.InformoMonsterId)
                        OsamodasSummonChargeRules.ReinvokeAfterAscendant(ascendedInformo, transferMotivatingShot);
                }
            }

            return true;
        }

        private bool IsSummonerSelfKill(FightActor actor)
        {
            if (actor != Caster || Caster is SummonedMonster || Spell == null)
                return false;

            var level = Spell.CurrentSpellLevel;
            return level != null && level.Effects.Any(x => x.EffectId == EffectsEnum.Effect_Summon);
        }

        void KillTrigger(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            buff.Target.Die(buff.Caster);
        }
    }
}
