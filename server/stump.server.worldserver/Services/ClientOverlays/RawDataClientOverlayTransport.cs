using NLog;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;

namespace Stump.Server.WorldServer.Services.ClientOverlays
{
    internal sealed class RawDataClientOverlayTransport : IClientOverlayTransport
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public void Send(WorldClient client, byte[] payload)
        {
            logger.Info(
                "ClientOverlay: send RawDataMessage overlay ({0} bytes)",
                payload == null ? 0 : payload.Length);
            client.Send(new RawDataMessage(payload));
        }
    }
}
