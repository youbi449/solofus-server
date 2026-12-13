using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using System.Linq;
using NLog;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Others
{
    [EffectHandler(EffectsEnum.Effect_TriggerBuff)]
    [EffectHandler(EffectsEnum.Effect_TriggerBuff_793)]
    [EffectHandler(EffectsEnum.Effect_CastSpell_1160)]
    [EffectHandler(EffectsEnum.Effect_CastSpell_1017)]
    [EffectHandler(EffectsEnum.Effect_CastSpell_2160)]
    [EffectHandler(EffectsEnum.Effect_CastSpell_1175)]
    [EffectHandler(EffectsEnum.Effect_2792)]
    [EffectHandler(EffectsEnum.Effect_2794)]
    [EffectHandler(EffectsEnum.Effect_1019)]
    [EffectHandler(EffectsEnum.Effect_1018)]
    [EffectHandler(EffectsEnum.Effect_TargetExecuteSpell)]
    [EffectHandler(EffectsEnum.Effect_ExecuteSpell_2960)]
    public class CastSpellEffect : SpellEffectHandler
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public CastSpellEffect(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var subSpellId = Dice.DiceNum;
            var subSpellLevel = (byte)Dice.DiceFace;

            // Grimace's starting spell (13427) stores its two TriggerBuff
            // transitions as (level, spellId): (2,13427) for the tackle
            // shield and (3,13427) for the death/cooldown reaction.  The
            // generic TriggerBuff layout is normally (spellId, level), so
            // resolve this one 2.73 encoding explicitly.
            if (Spell.Id == 13427
                && Effect.EffectId == EffectsEnum.Effect_TriggerBuff
                && Dice.DiceFace == 13427
                && (Dice.DiceNum == 2 || Dice.DiceNum == 3))
            {
                subSpellId = 13427;
                subSpellLevel = (byte)Dice.DiceNum;
            }

            if (SpellManager.Instance.GetSpellTemplate(subSpellId) == null)
                return false;

            // 2793 is used as a global animation marker on the spell itself
            // (Osamodas 5790); re-casting it would recurse forever.
            if (Effect.EffectId == EffectsEnum.Effect_TargetExecuteSpell && subSpellId == Spell.Id)
                return true;

            // 2.73 sub-spells with an unrestricted mask (a,A) belong to the
            // caster: Osamodas charge strips must increment the caster's
            // charge, not the struck target's.
            if (Effect.EffectId == EffectsEnum.Effect_2794
                && (Targets == null || Targets.Length == 0)
                && Dice.Duration == 0
                && Dice.Delay == 0)
            {
                Caster.CastAutoSpell(new Spell(subSpellId, subSpellLevel), TargetedCell);
                return true;
            }

            var spelll = new Spell(subSpellId, subSpellLevel);

            if(spelll.Id == 4840)
            {
                this.Caster.CastAutoSpell(spelll, this.Caster.Cell);
                return true;
            }

            foreach (var affectedActor in GetAffectedActors())
            {
                if (Dice.Duration != 0 || Dice.Delay != 0)
                {
                    var buffId = affectedActor.PopNextBuffId();

                    var spell = new Spell(subSpellId, subSpellLevel);

                    var buff = new TriggerBuff(buffId, affectedActor, Caster, this, spell, Spell, false, FightDispellableEnum.DISPELLABLE_BY_DEATH, Priority, DefaultBuffTrigger);

                    // Grimace's 2.73 starting spell (13427) uses CT for the
                    // reaction described as "when an enemy is tackled by the
                    // Mask".  The server already exposes that event on the
                    // tackler as OnTackle (tS).  Keep this mapping narrow: CT
                    // also exists in non-Adventurer data with unrelated
                    // semantics.
                    if (Spell.Id == 13427 && Effect.Triggers == "CT")
                        buff.SetTrigger(BuffTriggerType.OnTackle);

                    affectedActor.AddBuff(buff);
                }
                else
                {
                    var spell = new Spell(subSpellId, subSpellLevel);

                    if (Effect.EffectId == EffectsEnum.Effect_CastSpell_1160 || Effect.EffectId == EffectsEnum.Effect_CastSpell_2160)
                    {
                        if (Spell.Id == (int)SpellIdEnum.ABYSSAL_DOFUS)
                        {
                            var ignored = new[]
                                {
                                    SpellCastResult.CANNOT_PLAY,
                                    SpellCastResult.CELL_NOT_FREE,
                                    SpellCastResult.HAS_NOT_SPELL,
                                    SpellCastResult.HISTORY_ERROR,
                                    SpellCastResult.NOT_ENOUGH_AP,
                                    SpellCastResult.NOT_IN_ZONE,
                                    SpellCastResult.STATE_FORBIDDEN,
                                    SpellCastResult.STATE_REQUIRED,
                                    SpellCastResult.UNWALKABLE_CELL
                                };

                            Caster.CastSpell(new SpellCastInformations(Caster, spell, affectedActor.Cell)
                                {
                                    Silent = true,
                                    ApFree = true,
                                    BypassedConditions = ignored
                                });
                        }
                        else
                        {
                            Caster.CastAutoSpell(spell, affectedActor.Cell);
                        }
                    }
                    else if (Effect.EffectId == EffectsEnum.Effect_CastSpell_1017)
                    {
                        affectedActor.CastAutoSpell(spell, Caster.Cell);
                    }
                    else if(Effect.EffectId == EffectsEnum.Effect_2794)
                    {
                        affectedActor.CastAutoSpell(spell, TargetedCell);
                    }
                    else if (Effect.EffectId == EffectsEnum.Effect_1019)
                    {
                        Caster.CastAutoSpell(spell, Caster.Cell);
                    }
                    else if (Effect.EffectId == EffectsEnum.Effect_ExecuteSpell_2960)
                    {
                        Caster.CastAutoSpell(spell, affectedActor.Cell);
                    }
                    else
                    {
                        affectedActor.CastAutoSpell(spell, affectedActor.Cell);
                    }
                }
            }

            return true;
        }

        void DefaultBuffTrigger(TriggerBuff buff, FightActor triggerrer, BuffTriggerType trigger, object token)
        {
            var damages = token as Fights.Damage;

            if (damages != null && damages.Spell != null && damages.Spell.Id == buff.Spell.Id)
                return;

            if (Effect.EffectId == EffectsEnum.Effect_CastSpell_1160)
            {
                if (Spell.Id == 25878 && buff.Spell.Id == 25895 && trigger == BuffTriggerType.OnMPUsed)
                {
                    var usedMp = token == null ? 1 : System.Convert.ToInt32(token);
                    var currentStacks = buff.Target.GetBuffs(x => x.Spell.Id == 25895).Count();
                    var casts = System.Math.Min(System.Math.Max(0, usedMp), System.Math.Max(0, 10 - currentStacks));

                    for (var i = 0; i < casts; i++)
                    {
                        buff.Caster.CastSpell(new SpellCastInformations(buff.Caster, buff.Spell, buff.Target.Cell)
                        {
                            Force = true,
                            Silent = true,
                            ApFree = true,
                            TriggerEffect = this,
                            Triggerer = triggerrer
                        });
                    }

                    return;
                }

                if(buff.Spell.Id == 9917)
                {
                    buff.Target.CastSpell(new SpellCastInformations(buff.Target, buff.Spell, buff.Target.Cell)
                    {
                        Force = true,
                        Silent = true,
                        ApFree = true,
                        TriggerEffect = this,
                        Triggerer = triggerrer
                    });
                }
                else
                {
                    buff.Caster.CastSpell(new SpellCastInformations(buff.Caster, buff.Spell, buff.Target.Cell)
                    {
                        Force = true,
                        Silent = true,
                        ApFree = true,
                        TriggerEffect = this,
                        Triggerer = triggerrer
                    });
                }
            }
            else if (Effect.EffectId == EffectsEnum.Effect_CastSpell_1017 ||
                buff.Spell.Id == (int)SpellIdEnum.FRIKT)
            {
                buff.Target.CastSpell(new SpellCastInformations(buff.Target, buff.Spell, triggerrer.Cell)
                {
                    Force = true,
                    Silent = true,
                    ApFree = true,
                    TriggerEffect = this,
                    Triggerer = triggerrer
                });
            }
            else if (Effect.EffectId == EffectsEnum.Effect_1018)
            {
                buff.Target.CastSpell(new SpellCastInformations(triggerrer, buff.Spell, buff.Target.Cell)
                {
                    Force = true,
                    Silent = true,
                    ApFree = true,
                    TriggerEffect = this,
                    Triggerer = triggerrer
                });
            }
            else if (Effect.EffectId == EffectsEnum.Effect_2794 && (Spell.Id == 10027 || Spell.Id == 10020 || Spell.Id == 10023 || Spell.Id == 10035))
            {
                var cellToCast = buff.Target.Fight.GetTriggers().Where(x => x is Rune && x.Caster == buff.Target && x.OriginEffect.SpellId == Spell.Id).FirstOrDefault().CenterCell;
                if (cellToCast != null)
                {
                    buff.Target.CastSpell(new SpellCastInformations(buff.Target, buff.Spell, cellToCast)
                    {
                        Force = true,
                        Silent = true,
                        ApFree = true,
                        TriggerEffect = this,
                        Triggerer = triggerrer
                    });
                }
                else
                {
                    return;
                }
            }
            else
            {
                if (buff.Spell.Id == (int)SpellIdEnum.BEARBARKENTINE)
                {
                    buff.Target.CastSpell(new SpellCastInformations(buff.Target, buff.Spell, buff.Caster.Cell)
                    {
                        Force = true,
                        Silent = true,
                        ApFree = true,
                        TriggerEffect = this,
                        Triggerer = triggerrer
                    });
                }
                else
                {
                    buff.Target.CastSpell(new SpellCastInformations(buff.Target, buff.Spell, buff.Target.Cell)
                    {
                        Force = true,
                        Silent = true,
                        ApFree = true,
                        TriggerEffect = this,
                        Triggerer = triggerrer
                    });
                }
            }
        }
    }
}
