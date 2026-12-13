using Stump.Server.WorldServer.Core.Network;

namespace Stump.Server.WorldServer.Services.ClientOverlays
{
    public interface IClientOverlayPublisher
    {
        void Publish(WorldClient client, ClientOverlayPublication publication);
    }
}
