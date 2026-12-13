using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Effects
{
    /// <summary>
    /// 2.73 client spell data carries tooltip/preview effects flagged
    /// ForClientOnly next to the authoritative server effects. Executing both
    /// duplicates damage, shields, summons or class resources, so the server
    /// skips the client copy whenever the data exposes a server one. Osamodas
    /// charge markers are the only strips whose payload is data-less (effect
    /// 666): they stay skipped only when the native 24658/13992 charge path
    /// already drives the same spell.
    /// </summary>
    public static class ClientOnlyEffectRules
    {
        const int OsamodasBreedId = 2;
        const int WhipSpellId = 24658;
        const int ChargeMachineSpellId = 13992;

        static readonly int[] s_summonEffectIds =
        {
            181,  // Effect_Summon
            1011, // Effect_SummonSlave
            405,  // Effect_KillAndSummon
            2796, // Effect_KillAndSummon_2796
        };

        static readonly int[] s_nativeChargeDriverSpellIds =
        {
            WhipSpellId,
            ChargeMachineSpellId,
        };

        static readonly EffectsEnum[] s_directDamageEffectIds =
        {
            EffectsEnum.Effect_DamageWater,
            EffectsEnum.Effect_DamageEarth,
            EffectsEnum.Effect_DamageAir,
            EffectsEnum.Effect_DamageFire,
            EffectsEnum.Effect_DamageNeutral,
        };

        public static bool ShouldSkip(int spellId, uint spellBreed, EffectDice effect, IList<EffectDice> levelEffects)
        {
            if (effect == null || !effect.ForClientOnly)
                return false;

            var isSubSpellCast = effect.EffectId == EffectsEnum.Effect_2794
                || effect.EffectId == EffectsEnum.Effect_CastSpell_1160;

            // Prime/Second/... client-only effects are tooltip duplicates; the
            // real driver is the non-client-only 2794 to 14005. Keep the charge
            // consumption strip, which the 666 handler emulates.
            if (OsamodasSummonChargeRules.IsInvocationSpell(spellId))
                return !(isSubSpellCast && effect.DiceNum == OsamodasSummonChargeRules.ConsumeSpellId);

            // Charge strips to data-less markers would double the native
            // 24658/13992 charge path, but only when that path is present.
            if (spellBreed == OsamodasBreedId
                && isSubSpellCast
                && effect.DiceNum != OsamodasSummonChargeRules.ConsumeSpellId
                && IsDataLessChargeMarker(effect.DiceNum)
                && HasNativeChargeDriver(levelEffects))
                return true;

            // A client-only summon is a tooltip variant as soon as the level
            // holds any server-side effect (the real summon driver).
            if (s_summonEffectIds.Contains((int)effect.EffectId) && HasServerEffect(levelEffects))
                return true;

            // Roublard Stratageme exposes a client-only 50%-level shield next
            // to the authoritative TP-triggered sub-spell 25580.  Executing
            // this preview directly grants the shield even when rollback has
            // no valid previous position, contradicting the 2.73 mechanic.
            if (spellId == 13476
                && effect.EffectId == EffectsEnum.Effect_AddShieldLevelPercent)
                return true;

            // Client previews sometimes keep the same execution surface while
            // exposing display-only dice that differ from the authoritative
            // server effect (Aiguille is one such 2.73 spell). Executing both
            // produces a second damage line. Treat the preview as redundant
            // when a server effect of the same kind targets the same surface.
            return HasServerTwin(effect, levelEffects)
                || HasServerEffectOnSameSurface(effect, levelEffects);
        }

        static bool IsDataLessChargeMarker(int subSpellId)
        {
            var template = SpellManager.Instance.GetSpellTemplate(subSpellId);

            if (template == null)
                return false;

            var sawEffect = false;

            foreach (var level in SpellManager.Instance.GetSpellLevels(template))
            {
                if (level.Effects.Count == 0)
                    continue;

                sawEffect = true;

                if (level.Effects.Any(candidate => candidate.EffectId != EffectsEnum.Effect_666))
                    return false;
            }

            return sawEffect;
        }

        static bool HasNativeChargeDriver(IList<EffectDice> levelEffects)
        {
            if (levelEffects == null)
                return false;

            return levelEffects.Any(candidate =>
                !candidate.ForClientOnly
                && (candidate.EffectId == EffectsEnum.Effect_CastSpell_1160
                    || candidate.EffectId == EffectsEnum.Effect_CastSpell_1017
                    || candidate.EffectId == EffectsEnum.Effect_CastSpell_2160
                    || candidate.EffectId == EffectsEnum.Effect_2794
                    || candidate.EffectId == EffectsEnum.Effect_1019)
                && s_nativeChargeDriverSpellIds.Contains(candidate.DiceNum));
        }

        static bool HasServerEffect(IList<EffectDice> levelEffects)
        {
            return levelEffects != null && levelEffects.Any(candidate => !candidate.ForClientOnly);
        }

        static bool HasServerTwin(EffectDice effect, IList<EffectDice> levelEffects)
        {
            if (levelEffects == null)
                return false;

            return levelEffects.Any(candidate =>
                !candidate.ForClientOnly
                && candidate.EffectId == effect.EffectId
                && candidate.DiceNum == effect.DiceNum
                && candidate.DiceFace == effect.DiceFace
                && candidate.Value == effect.Value
                && candidate.Duration == effect.Duration);
        }

        static bool HasServerEffectOnSameSurface(EffectDice effect, IList<EffectDice> levelEffects)
        {
            if (levelEffects == null || !s_directDamageEffectIds.Contains(effect.EffectId))
                return false;

            return levelEffects.Any(candidate =>
                !candidate.ForClientOnly
                && candidate.EffectId == effect.EffectId
                && candidate.TargetMask == effect.TargetMask
                && candidate.ZoneShape == effect.ZoneShape
                && candidate.ZoneSize == effect.ZoneSize
                && candidate.ZoneMinSize == effect.ZoneMinSize
                && candidate.Duration == effect.Duration
                && candidate.Delay == effect.Delay
                && candidate.Group == effect.Group
                && candidate.Triggers == effect.Triggers);
        }
    }
}
