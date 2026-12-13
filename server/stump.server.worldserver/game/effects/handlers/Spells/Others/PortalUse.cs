using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using Stump.Server.WorldServer.Handlers.Actions;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Others
{
    [EffectHandler(EffectsEnum.Effect_UsePortal)]
    public class PortalUse : SpellEffectHandler
    {
        public PortalUse(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var portals = Fight.GetTriggers().OfType<Portal>()
                .Where(portal => portal.IsActive && Fight.GetOneFighter(portal.CenterCell) == null)
                .ToList();

            if (portals.Count < 2)
                return true;

            foreach (var actor in GetAffectedActors())
            {
                var entry = portals.FirstOrDefault(portal => portal.ContainsCell(actor.Cell));

                if (entry == null)
                    continue;

                var links = Fight.PortalsManager.GetLinks(
                    new MapPoint(entry.CenterCell),
                    Fight.PortalsManager.GetMarksMapPoint(entry.Caster.Team));

                if (links.Count < 2)
                    continue;

                var exitCell = Fight.Map.GetCell(links[links.Count - 1]);

                if (exitCell == null || Fight.GetOneFighter(exitCell) != null)
                    continue;

                ActionsHandler.SendGameActionFightTeleportOnSameMapMessage(Fight.Clients, Caster, actor, exitCell);
                actor.Position.Cell = exitCell;
                actor.TriggerBuffs(actor, BuffTriggerType.UsedPortal);
            }

            return true;
        }
    }
}
