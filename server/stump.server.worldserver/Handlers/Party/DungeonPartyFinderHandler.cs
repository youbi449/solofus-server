using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Parties;

namespace Stump.Server.WorldServer.Handlers.Party
{
    /// <summary>Recherche d'équipe de donjon : donjons proposés, inscription, écoute d'une salle.</summary>
    public class DungeonPartyFinderHandler : WorldHandlerContainer
    {
        [WorldHandler(DungeonPartyFinderAvailableDungeonsRequestMessage.Id)]
        public static void HandleDungeonPartyFinderAvailableDungeonsRequestMessage(WorldClient client, DungeonPartyFinderAvailableDungeonsRequestMessage message)
        {
            client.Send(new DungeonPartyFinderAvailableDungeonsMessage(DungeonPartyFinder.Instance.AvailableDungeons(client.Character)));
        }

        [WorldHandler(DungeonPartyFinderRegisterRequestMessage.Id)]
        public static void HandleDungeonPartyFinderRegisterRequestMessage(WorldClient client, DungeonPartyFinderRegisterRequestMessage message)
        {
            if (DungeonPartyFinder.Instance.Register(client.Character, message.DungeonIds))
                client.Send(new DungeonPartyFinderRegisterSuccessMessage(DungeonPartyFinder.Instance.GetRegistered(client.Character)));
            else
                client.Send(new DungeonPartyFinderRegisterErrorMessage());
        }

        [WorldHandler(DungeonPartyFinderListenRequestMessage.Id)]
        public static void HandleDungeonPartyFinderListenRequestMessage(WorldClient client, DungeonPartyFinderListenRequestMessage message)
        {
            if (!DungeonPartyFinder.Instance.Listen(client.Character, message.DungeonId))
                client.Send(new DungeonPartyFinderListenErrorMessage(message.DungeonId));
        }
    }
}
