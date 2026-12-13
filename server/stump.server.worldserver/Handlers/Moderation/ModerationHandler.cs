using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Handlers.Moderation
{
    public class ModerationHandler : WorldHandlerContainer
    {
        public static void SendPopupWarningMessage(IPacketReceiver client, string content, string author, sbyte lockDuration)
        {
            client.Send(new PopupWarningMessage(
                (byte)lockDuration,
                TextEncodingRepair.NormalizeVisibleText(author),
                TextEncodingRepair.NormalizeVisibleText(content)));
        }
    }
}
