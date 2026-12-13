using System.Collections.Generic;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Exchanges.Paddock;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Paddocks;
using System.Linq;

namespace Stump.Server.WorldServer.Handlers.Interactives
{
    public class InteractiveHandler : WorldHandlerContainer
    {
        [WorldHandler(InteractiveUseRequestMessage.Id)]
        public static void HandleInteractiveUseRequestMessage(WorldClient client, InteractiveUseRequestMessage message)
        {
            client.Character.Map.UseInteractiveObject(client.Character, (int)message.ElemId, (int)message.SkillInstanceUid);
        }

        [WorldHandler(TeleportRequestMessage.Id)]
        public static void HandleTeleportRequestMessage(WorldClient client, TeleportRequestMessage message)
        {
            if (client.Character.IsInZaapDialog())
            {
                var map = World.Instance.GetMap((int)message.MapId);

                if (map == null)
                    return;

                client.Character.ZaapDialog.Teleport(map);
            }
            else if (client.Character.IsInZaapiDialog())
            {
                var map = World.Instance.GetMap((int)message.MapId);

                if (map == null)
                    return;

                client.Character.ZaapiDialog.Teleport(map);
            }
            else if (client.Character.IsInDungsDialog())
            {
                var map = World.Instance.GetMap((int)message.MapId);

                if (map == null)
                    return;

                client.Character.DungsDialog.Teleport(map);
            }
        }

        [WorldHandler(ZaapRespawnSaveRequestMessage.Id)]
        public static void HandleZaapRespawnSaveRequestMessage(WorldClient client, ZaapRespawnSaveRequestMessage message)
        {
            if (client.Character.Map.Zaap == null)
                return;

            client.Character.SetSpawnPoint(client.Character.Map);
        }

        public static void SendZaapRespawnUpdatedMessage(WorldClient client)
        {
            client.Send(new ZaapRespawnUpdatedMessage(client.Character.Record.SpawnMapId ?? 0));
        }

        // The 2.73 map viewer (Ankama_Cartography BannerMap) draws the "?" icon for
        // every zaap hint whose map is missing from PlayedCharacterManager's known
        // list, and that list is only fed by KnownZaapListMessage (5253). The zaap
        // dialog alone never populates it, so the icon stayed unknown forever.
        // Send the persisted list on login and after each discovery, filtered with
        // the same 2.73 catalog as the dialog.
        public static void SendKnownZaapListMessage(WorldClient client)
        {
            var character = client == null ? null : client.Character;

            if (character == null)
                return;

            var destinations = character.KnownZaaps
                .Where(map => map != null && ClientMapCatalog.IsClientCompatible(map.Id))
                .Select(map => (double)map.Id)
                .ToArray();

            client.Send(new KnownZaapListMessage(destinations));
        }

        public static void SendInteractiveUsedMessage(IPacketReceiver client, Character user, InteractiveObject interactiveObject, Skill skill, int? clientElementId = null)
        {
            var elementId = clientElementId ?? interactiveObject.ElementId;
            client.Send(new InteractiveUsedMessage((uint)user.Id, (uint)elementId, (ushort) skill.SkillTemplate.Id, (ushort) (skill.GetDuration(user, true)/100), true));
        }

        public static void SendInteractiveUseErrorMessage(IPacketReceiver client, int interactiveId, int skillId)
        {
            client.Send(new InteractiveUseErrorMessage((uint)interactiveId, (uint)skillId));
        }

        public static void SendStatedElementUpdatedMessage(IPacketReceiver client, int elementId, short elementCellId, int state)
        {
            client.Send(new StatedElementUpdatedMessage(new StatedElement(elementId, (ushort)elementCellId, (uint)state, true)));
        }

        public static void SendMapObstacleUpdatedMessage(IPacketReceiver client, IEnumerable<MapObstacle> obstacles)
        {
            client.Send(new MapObstacleUpdateMessage(obstacles.ToArray()));
        }

        public static void SendInteractiveElementUpdatedMessage(IPacketReceiver client, Character character, InteractiveObject interactive)
        {
            client.Send(new InteractiveElementUpdatedMessage(interactive.GetInteractiveElement(character)));
        }

        public static void SendInteractiveUseEndedMessage(IPacketReceiver client, InteractiveObject interactive, Skill skill, int? clientElementId = null)
        {
            var elementId = clientElementId ?? interactive.ElementId;
            client.Send(new InteractiveUseEndedMessage((uint)elementId, (ushort)skill.SkillTemplate.Id));
        }
    }
}
