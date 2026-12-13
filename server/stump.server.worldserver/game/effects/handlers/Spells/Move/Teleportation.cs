using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Handlers.Actions;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Move
{
    [EffectHandler(EffectsEnum.Effect_Teleport)]
    public class Teleportation : SpellEffectHandler
    {
        public Teleportation(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var monsterFilters = Targets.OfType<MonsterCriterion>().Where(filter => filter.Required).ToArray();
            if (monsterFilters.Length > 0)
            {
                var actors = Fight.GetAllFighters().Where(actor =>
                    actor != null
                    && !actor.IsDead()
                    && (actor == Caster || actor.Summoner == Caster)
                    && monsterFilters.Any(filter => filter.IsTargetValid(actor, this))).ToArray();
                if (actors.Length == 0)
                    return false;

                foreach (var actor in actors)
                    TeleportActor(actor);

                return true;
            }

            TeleportActor(Caster);
            return true;
        }

        void TeleportActor(FightActor actor)
        {
            var carryingActor = actor.GetCarryingActor();

            if (carryingActor != null)
                carryingActor.ThrowActor(TargetedCell);
            else
            {
                if (!Map.IsCellFreeActor(actor, TargetedCell.Id))
                    actor.Position.Cell = Map.GetFirstFreeCellInDirectionNear(actor, TargetedCell);
                else
                    actor.Position.Cell = TargetedCell;

                Fight.ForEach(entry => ActionsHandler.SendGameActionFightTeleportOnSameMapMessage(entry.Client, Caster, actor, actor.Position.Cell), true);
            }
        }
    }
}