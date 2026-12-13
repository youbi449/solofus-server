using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage
{
    [EffectHandler(EffectsEnum.Effect_LifePointsLostBestElement)]
    [EffectHandler(EffectsEnum.Effect_LifePointsLostWorstElement)]
    public class BestElementDamage : SpellEffectHandler
    {
        public BestElementDamage(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var school = GetElementSchool();

            foreach (var actor in GetAffectedActors())
            {
                var damage = new Fights.Damage(Dice, school, Caster, Spell, TargetedCell, EffectZone)
                {
                    MarkTrigger = MarkTrigger,
                    IsCritical = Critical
                };

                damage.GenerateDamages();
                damage.Amount = (short)(damage.Amount * Efficiency);
                actor.InflictDamage(damage);
            }

            return true;
        }

        EffectSchoolEnum GetElementSchool()
        {
            var stats = Caster.Stats;
            var elements = new[]
            {
                new { School = EffectSchoolEnum.Earth, Value = stats[PlayerFields.Strength].Total },
                new { School = EffectSchoolEnum.Fire, Value = stats[PlayerFields.Intelligence].Total },
                new { School = EffectSchoolEnum.Water, Value = stats[PlayerFields.Chance].Total },
                new { School = EffectSchoolEnum.Air, Value = stats[PlayerFields.Agility].Total },
            };

            return Effect.EffectId == EffectsEnum.Effect_LifePointsLostWorstElement
                ? elements.OrderBy(entry => entry.Value).First().School
                : elements.OrderByDescending(entry => entry.Value).First().School;
        }
    }
}
