using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Buffs
{
    [EffectHandler(EffectsEnum.Effect_SpellBoost)]
    [EffectHandler(EffectsEnum.Effect_SpellRangeIncrease)]
    [EffectHandler(EffectsEnum.Effect_SpellObstaclesDisable)]
    [EffectHandler(EffectsEnum.Effect_ApCostReduce)]
    [EffectHandler(EffectsEnum.Effect_IncreaseSpellMinRange)]
    [EffectHandler(EffectsEnum.Effect_DecreaseSpellMinRange)]
    [EffectHandler(EffectsEnum.Effect_IncreaseSpellApCost)]
    [EffectHandler(EffectsEnum.Effect_CastOnFreeCell)]
    [EffectHandler(EffectsEnum.Effect_CastOnVisibleTarget)]
    [EffectHandler(EffectsEnum.Effect_BoostMaxCastPerTurn)]
    [EffectHandler(EffectsEnum.Effect_BoostMaxCastPerTarget)]
    [EffectHandler(EffectsEnum.Effect_SetSpellMaxRange)]
    [EffectHandler(EffectsEnum.Effect_SetSpellMinRange)]
    public class SpellBoost : SpellEffectHandler
    {
        public SpellBoost(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            foreach (var actor in GetAffectedActors())
            {
                if (Spell.Id == 13358 && Effect.Triggers == "CCMPARR")
                {
                    // Tourbiere's 2.73 effect 293 is client-only metadata for
                    // the current cast: +5 base damage for each MP already
                    // spent this turn.  The spell is limited to one cast per
                    // turn and this effect is ordered after its damage line,
                    // so installing a future OnMPUsed SpellBuff would boost a
                    // later turn instead of the cast being resolved.  The
                    // authoritative scaling is applied in DirectDamage.
                    continue;
                }

                var integerEffect = GenerateEffect();

                if (Dice.DiceNum != 9835 && (integerEffect == null || !actor.HasSpell(Dice.DiceNum)))
                    return false;

                Spell boostedSpell;
                if (Dice.DiceNum == 9835)
                {
                    // 9835 is the legacy wildcard used by a few spell-boost
                    // effects.  The 2.73 data set does not necessarily ship
                    // that template; constructing Spell(int, level) first
                    // would dereference a null template before the handler can
                    // reject the effect.
                    var wildcardTemplate = SpellManager.Instance.GetSpellTemplate(9835);
                    if (wildcardTemplate == null)
                        return false;

                    boostedSpell = new Spell(wildcardTemplate, 1);
                }
                else
                {
                    boostedSpell = actor.GetSpell(Dice.DiceNum);
                }



                if (Dice.DiceFace == 0 && Dice.DiceNum == 0 && Effect.EffectId == EffectsEnum.Effect_SpellObstaclesDisable)
                {
                    var chara = actor as Actors.Fight.CharacterFighter;
                    if (chara != null && actor is CharacterFighter)
                    {
                        var spells = (actor as Actors.Fight.CharacterFighter).Character.Spells.GetPlayableSpells().Where(x => x.CurrentSpellLevel.CastTestLos == true && x.CurrentSpellLevel.Range > 1 && (actor as Actors.Fight.CharacterFighter).Character.SpellsModifications.All(v => v.SpellId != x.Template.Id)).ToList();
                        var buffd = new SpellBuff(actor.PopNextBuffId(), actor, Caster, this, Spell, boostedSpell, (short)Dice.Value, false, FightDispellableEnum.DISPELLABLE_BY_DEATH, spells);
                        actor.AddBuff(buffd);
                        chara.Character.RefreshStats();
                        return true;
                    }
                }

                if (boostedSpell == null)
                    return false;

                if (Effect.EffectId == EffectsEnum.Effect_ApCostReduce && (boostedSpell.CurrentSpellLevel.ApCost - boostedSpell.ApCostReduction) <= 1) return false;

                var boost = (short)Dice.Value;

                if (Effect.EffectId == EffectsEnum.Effect_SetSpellMaxRange)
                    boost = (short)((int)Dice.Value - (int)boostedSpell.CurrentSpellLevel.Range);
                else if (Effect.EffectId == EffectsEnum.Effect_SetSpellMinRange)
                    boost = (short)((int)Dice.Value - (int)boostedSpell.CurrentSpellLevel.MinRange);

                var buff = new SpellBuff(actor.PopNextBuffId(), actor, Caster, this, Spell, boostedSpell, boost, false, FightDispellableEnum.DISPELLABLE_BY_DEATH);

                actor.AddBuff(buff);
            }

            return true;
        }

    }
}
