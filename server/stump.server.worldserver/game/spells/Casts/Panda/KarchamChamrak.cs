using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Others;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.States;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;

namespace Stump.Server.WorldServer.Game.Spells.Casts.Panda
{
    /// <summary>
    /// Karcham/Chamrak share one 2.73 effect list for two mutually exclusive
    /// modes.  The generic handler eagerly executes the raw AddState(3) effect
    /// on the targeted actor before Effect_Carry; FightActor.CarryActor then
    /// correctly refuses that actor because it is already marked Porteur.
    ///
    /// CarryActor/ThrowActor already own the real carrier/carried state
    /// transition.  Select the mode from the live carrier state, keep only the
    /// matching movement effect, and suppress the redundant raw carrier-state
    /// effect so the server executes the same two-mode contract as the 2.73
    /// spell instead of applying contradictory states to the target.
    /// </summary>
    [SpellCastHandler(12787)]
    [SpellCastHandler(12810)]
    public sealed class KarchamChamrak : DefaultSpellCastHandler
    {
        private bool m_throwMode;

        public KarchamChamrak(SpellCastInformations cast)
            : base(cast)
        {
        }

        public override bool Initialize()
        {
            m_throwMode = Caster?.IsCarrying() == true;
            if (!base.Initialize())
                return false;

            Handlers = Handlers
                .Where(handler => KeepHandlerForMode(handler, m_throwMode))
                .ToArray();

            var movement = m_throwMode
                ? Handlers.OfType<ThrowActor>().Cast<SpellEffectHandler>().FirstOrDefault()
                : Handlers.OfType<CarryActor>().Cast<SpellEffectHandler>().FirstOrDefault();
            if (movement == null)
            {
                Informations.HandlerInitializationFailureReason = m_throwMode
                    ? "Karcham/Chamrak throw mode has no Effect_Throw handler"
                    : "Karcham/Chamrak carry mode has no Effect_Carry handler";
                return false;
            }

            return true;
        }

        public override void Execute()
        {
            if (!m_initialized && !Initialize())
                return;

            var movement = m_throwMode
                ? Handlers.OfType<ThrowActor>().Cast<SpellEffectHandler>().FirstOrDefault()
                : Handlers.OfType<CarryActor>().Cast<SpellEffectHandler>().FirstOrDefault();
            if (movement == null || !movement.Apply())
                return;

            if (m_throwMode)
            {
                // ThrowActor returns true even when the destination became
                // occupied; the live carrier relation is the authoritative
                // success signal.
                if (Caster.IsCarrying())
                    return;

                RemoveCarryRangeBoost();
            }
            else if (!Caster.IsCarrying())
            {
                // Never apply support buffs/subspells after a failed carry.
                return;
            }

            foreach (var handler in Handlers
                .Where(handler => handler != movement)
                .OrderBy(handler => handler.Priority))
            {
                handler.Apply();
            }
        }

        private void RemoveCarryRangeBoost()
        {
            var rangeBuffs = Caster.GetBuffs(buff =>
                    buff is SpellBuff
                    && buff.Spell != null
                    && (buff.Spell.Id == 12787 || buff.Spell.Id == 12810)
                    && buff.Effect != null
                    && buff.Effect.EffectId == EffectsEnum.Effect_SpellRangeIncrease)
                .ToArray();
            foreach (var buff in rangeBuffs)
                Caster.RemoveBuff(buff);
        }

        internal static bool KeepHandlerForMode(SpellEffectHandler handler, bool throwMode)
        {
            if (handler == null)
                return false;

            var addState = handler as AddState;
            return KeepEffectForMode(
                handler.Effect.EffectId,
                addState?.Dice.Value ?? 0,
                throwMode);
        }

        internal static bool KeepEffectForMode(
            EffectsEnum effectId,
            int stateValue,
            bool throwMode)
        {
            if (effectId == EffectsEnum.Effect_Carry)
                return !throwMode;
            if (effectId == EffectsEnum.Effect_Throw)
                return throwMode;
            if (effectId == EffectsEnum.Effect_AddState
                && stateValue == (int)SpellStatesEnum.PORTEUR_3)
            {
                return false;
            }
            if (throwMode && effectId == EffectsEnum.Effect_SpellRangeIncrease)
                return false;

            return true;
        }
    }
}
