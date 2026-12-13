using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Social;
using System.Linq;

namespace Stump.Server.WorldServer.Handlers.Chat
{
    public partial class ChatHandler : WorldHandlerContainer
    {
        [WorldHandler(ChannelEnablingMessage.Id)]
        public static void HandleChannelEnablingMessage(WorldClient client, ChannelEnablingMessage message)
        {
        }

        public static void SendEnabledChannelsMessage(IPacketReceiver client, sbyte[] allows, sbyte[] disallows)
        {
            client.Send(new EnabledChannelsMessage(allows.Select(x => (byte)x).ToArray(), disallows.Select(x => (byte)x).ToArray()));
        }

        public static sbyte[] GetEnabledChannels(RoleEnum role)
        {
            if (role >= ChatManager.AdministratorChatMinAccess)
                return new sbyte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13 };

            return new sbyte[] { 0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 12, 13 };
        }

        public static sbyte[] GetDisallowedChannels(RoleEnum role)
        {
            if (role >= ChatManager.AdministratorChatMinAccess)
                return new sbyte[] { };

            return new sbyte[] { (sbyte)ChatActivableChannelsEnum.CHANNEL_ADMIN };
        }
    }
}
