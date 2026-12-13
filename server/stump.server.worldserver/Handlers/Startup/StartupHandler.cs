using System.Collections.Generic;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Accounts.Startup;

namespace Stump.Server.WorldServer.Handlers.Startup
{
    public class StartupHandler : WorldHandlerContainer
    {
        public static void SendStartupActionsListMessage(IPacketReceiver client, IEnumerable<StartupAction> actions)
        {
        }

        public static void SendStartupActionFinishedMessage(IPacketReceiver client, StartupAction action)
        {
        }
    }
}
