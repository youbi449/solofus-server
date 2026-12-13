using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Others
{
    /// <summary>
    /// 333 "Change une couleur" only drives the client skin/color preview; the
    /// server has no color state to persist during a fight.
    /// </summary>
    [EffectHandler(EffectsEnum.Effect_ChangeColor)]
    public class ChangeColorEffect : SpellEffectHandler
    {
        public ChangeColorEffect(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            return true;
        }
    }
}
