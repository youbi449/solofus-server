using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets
{
    /// <summary>
    /// Dofus 2.73 target-mask q/Q criterion.
    /// q requires a free summon slot, Q requires the summon limit to be reached.
    /// </summary>
    public sealed class SummonCapacityCriterion : TargetCriterion
    {
        public SummonCapacityCriterion(bool caster, bool requiresFreeSlot)
        {
            Caster = caster;
            RequiresFreeSlot = requiresFreeSlot;
        }

        public bool Caster { get; }

        public bool RequiresFreeSlot { get; }

        public override bool IsDisjonction => false;

        public override bool IsTargetValid(FightActor actor, SpellEffectHandler handler)
        {
            var fighter = Caster ? handler.Caster : actor;
            return fighter != null && Matches(fighter.SummonedCount, fighter.Stats[Stump.DofusProtocol.Enums.PlayerFields.SummonLimit].Total, RequiresFreeSlot);
        }

        internal static bool Matches(int currentSummons, int summonLimit, bool requiresFreeSlot)
        {
            var hasFreeSlot = currentSummons < summonLimit;
            return requiresFreeSlot ? hasFreeSlot : !hasFreeSlot;
        }
    }
}
