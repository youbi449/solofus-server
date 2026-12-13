using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using NLog;

namespace Stump.Server.WorldServer.Handlers.Dialogs
{
    public class DialogHandler : WorldHandlerContainer
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        [WorldHandler(LeaveDialogRequestMessage.Id)]
        public static void HandleLeaveDialogRequestMessage(WorldClient client, LeaveDialogRequestMessage message)
        {
            if (client != null && client.TryConsumeIgnoredNpcDialogLeaveRequest())
            {
                logger.Debug("[DialogHandler] Ignored stale NPC dialog leave request after bounty dialog refresh. Character={0}", client.Character?.Name);
                return;
            }

            logger.Warn("[DialogHandler] Client requested to leave dialog. Character={0}", client?.Character?.Name);
            client.Character.LeaveDialog();
        }

        [WorldHandler(LeaveDialogMessage.Id)]
        public static void HandleLeaveDialogMessage(WorldClient client, LeaveDialogMessage message)
        {
            logger.Debug("[DialogHandler] LeaveDialogMessage received from server side handler (type={0}) for Character={1}", message.DialogType, client?.Character?.Name);
            client.Character.LeaveDialog();
        }

        public static void SendLeaveDialogMessage(IPacketReceiver client, DialogTypeEnum dialogType)
        {
            client.Send(new LeaveDialogMessage((sbyte)dialogType));
        }
    }
}
