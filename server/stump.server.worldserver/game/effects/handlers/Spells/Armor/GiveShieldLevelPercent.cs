using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Armor
{
    [EffectHandler(EffectsEnum.Effect_AddShieldLevelPercent)]
    public class GiveShieldLevelPercent : SpellEffectHandler
    {
        static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public GiveShieldLevelPercent(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        public static short ComputeShieldAmount(int casterLevel, int summonerLevel, int percent)
        {
            var level = summonerLevel > 0 ? summonerLevel : casterLevel;
            if (level < 1)
                level = 1;
            if (level > 200)
                level = 200;
            return (short)(level * (percent / 100d));
        }

        protected override bool InternalApply()
        {
            foreach (var actor in GetAffectedActors())
            {
                var integerEffect = GenerateEffect();

                if (integerEffect == null)
                    return false;

                if (actor.Stats[PlayerFields.Shield].Context < 0)
                    actor.Stats[PlayerFields.Shield].Context = 0;

                var summonerLevel = Caster.Summoner != null ? Caster.Summoner.Level : 0;
                var shieldAmount = ComputeShieldAmount(Caster.Level, summonerLevel, integerEffect.Value);
                Logger.Info(
                    "GiveShieldLevelPercent casterId={0} casterLevel={1} summonerLevel={2} percent={3} shield={4} targetId={5}",
                    Caster.Id,
                    Caster.Level,
                    summonerLevel,
                    integerEffect.Value,
                    shieldAmount,
                    actor.Id);

                if (Effect.Duration != 0 || Effect.Delay != 0)
                {
                    AddStatBuff(actor, shieldAmount, PlayerFields.Shield, (short)EffectsEnum.Effect_AddShield);
                }
                else
                {
                    actor.Stats[PlayerFields.Shield].Context += shieldAmount;
                }
            }

            return true;
        }
    }
}
