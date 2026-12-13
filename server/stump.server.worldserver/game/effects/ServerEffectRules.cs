using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Effects
{
    /// <summary>
    /// 2.73 spell levels sometimes carry two execute-spell drivers for the same
    /// sub-spell (1160/2160/2794 plus 2960). Both are server-side, but running
    /// them twice duplicates summons, buffs and damages, so the redundant 2960
    /// copy is skipped whenever a sibling effect already drives the sub-spell.
    /// </summary>
    public static class ServerEffectRules
    {
        static readonly int[] s_executeSpellEffectIds =
        {
            1160, // Effect_CastSpell_1160
            2160, // Effect_CastSpell_2160
            2794, // Effect_2794
            1017, // Effect_CastSpell_1017
            1018, // Effect_1018
            1019, // Effect_1019
        };

        public static bool ShouldSkipExecuteSpell(EffectDice effect, IList<EffectDice> levelEffects)
        {
            if (effect == null || levelEffects == null)
                return false;

            if (effect.EffectId != EffectsEnum.Effect_ExecuteSpell_2960)
                return false;

            if (EffectCategoryMapper.IsTechnicalMissingExecuteSpell(effect))
                return true;

            return levelEffects.Any(candidate =>
                !ReferenceEquals(candidate, effect)
                && !candidate.ForClientOnly
                && s_executeSpellEffectIds.Contains((int)candidate.EffectId)
                && candidate.DiceNum == effect.DiceNum);
        }
    }
}
