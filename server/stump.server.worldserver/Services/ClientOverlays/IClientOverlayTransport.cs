using Stump.Server.WorldServer.Core.Network;

namespace Stump.Server.WorldServer.Services.ClientOverlays
{
    internal interface IClientOverlayTransport
    {
        void Send(WorldClient client, byte[] payload);
    }
}
