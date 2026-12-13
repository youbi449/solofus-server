using System.Linq;
using NLog;
using Stump.Core.Threading;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.States;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon
{
    /// <summary>
    /// 2.73 Osamodas charge sub-spells use effect 666, whose D2O payload is
    /// empty ("Pas d'effet supplémentaire"). The rank states and the morphose
    /// payload live in dedicated helper spells, so the actual transition is
    /// resolved here by sub-spell id.
    /// </summary>
    [EffectHandler(EffectsEnum.Effect_666)]
    public class OsamodasSummonCharges : SpellEffectHandler
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();
        const int ForgelanceArmedStateId = 3360;
        const int ForgelanceDisarmedStateId = 3361;
        const int ForgelanceArmedSpellId = 23385;
        const int ForgelanceDisarmedSpellId = 23286;

        static readonly int[] ForgelanceDisarmResourceSpells =
        {
            24729, // Lance du Lac
            24734, // Javelot-Foudre
            25449  // Javelot-Foudre helper
        };

        static readonly int[] ForgelanceRearmResourceSpells =
        {
            24297,
            24348,
            24349,
            25437
        };

        public OsamodasSummonCharges(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            if (Spell == null)
                return true;

            var forgelanceStateSpell = ResolveForgelanceStateSpell(
                Spell.Id,
                Caster.HasState(ForgelanceArmedStateId),
                Caster.HasState(ForgelanceDisarmedStateId));
            if (forgelanceStateSpell != 0)
            {
                Caster.CastAutoSpell(new Spell(forgelanceStateSpell, 1), Caster.Cell);
                return true;
            }

            if (Spell.Id == OsamodasSummonChargeRules.ConsumeSpellId)
            {
                ConsumeCharges();
                return true;
            }

            if (!OsamodasSummonChargeRules.TryResolveChargeSpell(Spell.Id, out var family, out var minCount, out var maxCount))
                return true;

            var count = minCount;
            if (maxCount > minCount)
                count = new AsyncRandom().Next(minCount, maxCount + 1);

            var result = OsamodasSummonChargeRules.Apply(GetActiveChargeStates(), family, count);
            ApplyResult(result);

            for (var i = 0; i < result.MorphoseTriggers; i++)
            {
                Caster.CastAutoSpell(
                    new Spell(OsamodasSummonChargeRules.MorphoseSpellId, (byte)((int)family + 1)),
                    Caster.Cell);
            }

            return true;
        }

        internal static int ResolveForgelanceStateSpell(int resourceSpellId, bool isArmed, bool isDisarmed)
        {
            if (isArmed && ForgelanceDisarmResourceSpells.Contains(resourceSpellId))
                return ForgelanceDisarmedSpellId;

            if (isDisarmed && ForgelanceRearmResourceSpells.Contains(resourceSpellId))
                return ForgelanceArmedSpellId;

            return 0;
        }

        void ConsumeCharges()
        {
            RemoveAllChargeStates();
            ApplyStateBuff(Caster, OsamodasSummonChargeRules.DepletedStateId, Spell);
        }

        void ApplyResult(OsamodasSummonChargeResult result)
        {
            RemoveAllChargeStates();

            var stateId = result.Rank > 0
                ? OsamodasSummonChargeRules.GetRankStates(result.Family)[result.Rank - 1]
                : OsamodasSummonChargeRules.DepletedStateId;

            ApplyStateBuff(Caster, stateId, Spell);
        }

        void RemoveAllChargeStates()
        {
            foreach (var stateId in OsamodasSummonChargeRules.AllRankStateIds.ToArray())
                RemoveStateBuff(Caster, (SpellStatesEnum)stateId);
        }

        public static void ApplyStateBuff(FightActor target, int stateId, Spell spell)
        {
            if (target == null || target.HasState(stateId))
                return;

            var state = SpellManager.Instance.GetSpellState((uint)stateId);

            if (state == null)
            {
                logger.Error("Cannot apply Osamodas charge state {0} (not found)", stateId);
                return;
            }

            var effect = new EffectDice(EffectsEnum.Effect_AddState, (short)stateId, 0, 0) { Duration = -1 };
            var handler = new AddState(effect, target, null, target.Cell, false);
            var buff = new StateBuff(target.PopNextBuffId(), target, target, handler, spell, FightDispellableEnum.DISPELLABLE_BY_DEATH, state);

            target.AddBuff(buff, true);
        }

        System.Collections.Generic.ICollection<int> GetActiveChargeStates()
        {
            return OsamodasSummonChargeRules.AllRankStateIds.Where(Caster.HasState).ToList();
        }
    }
}

