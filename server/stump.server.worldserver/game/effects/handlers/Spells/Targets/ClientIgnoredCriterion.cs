using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets
{
    /// <summary>
    /// Target-mask token intentionally ignored by the 2.73 client SpellManager.
    /// Keeping it explicit prevents the semantic inventory from treating it as
    /// an unknown server condition while preserving the client's no-op behavior.
    /// </summary>
    public sealed class ClientIgnoredCriterion : TargetCriterion
    {
        public ClientIgnoredCriterion(char token)
        {
            Token = token;
        }

        public char Token { get; }

        public override bool IsDisjonction => false;

        public override bool IsTargetValid(FightActor actor, SpellEffectHandler handler) => true;
    }
}
