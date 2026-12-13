using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Interactives;
using Stump.Server.WorldServer.Game.HavenBags;
using Stump.Server.WorldServer.Game.Maps;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    [Discriminator((int)SkillTemplateEnum.USE_114, typeof(Skill), typeof(int), typeof(InteractiveSkillTemplate), typeof(InteractiveObject))]
    [Discriminator("ZaapTeleport", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillZaapTeleport : Skill
    {
        public SkillZaapTeleport(int id, InteractiveSkillTemplate record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public SkillZaapTeleport(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record.Template, interactiveObject)
        {
        }

        public override int StartExecute(Character character)
        {
            var isInHavenBag = HavenBagManager.Instance.IsHavenBagMap(character.Map.Id);
            character.Record.IsInHavenBag = isInHavenBag;

            var sourceWorldMap = InteractiveObject.Map.WorldMap;
            if (isInHavenBag)
            {
                var mapBeforeHavenBag = World.Instance.GetMap(character.Record.MapBeforeHavenBagId);
                if (mapBeforeHavenBag != null)
                {
                    var superAreaWorldMapId = mapBeforeHavenBag.SubArea?.SuperArea != null
                        ? mapBeforeHavenBag.SubArea.SuperArea.WorldmapId
                        : mapBeforeHavenBag.WorldMap;
                    sourceWorldMap = ZaapTravelRules.ResolveSourceWorldMap(
                        mapBeforeHavenBag.WorldMap, superAreaWorldMapId);
                }
            }

            var destinations = character.KnownZaaps.Where(destination =>
                ClientMapCatalog.IsClientCompatible(destination.Id) &&
                (isInHavenBag
                    ? ZaapTravelRules.CanTravelFromHavenBag(sourceWorldMap, destination.WorldMap,
                        character.IsGameMaster())
                    : ZaapTravelRules.CanTravel(sourceWorldMap, destination.WorldMap,
                        character.IsGameMaster())));
            var dialog = new ZaapDialog(character, InteractiveObject, destinations);
            dialog.Open();

            return base.StartExecute(character);
        }
    }
}
