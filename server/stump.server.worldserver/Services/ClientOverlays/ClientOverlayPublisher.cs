using System;
using System.Text;
using Stump.Server.WorldServer.Core.Network;

namespace Stump.Server.WorldServer.Services.ClientOverlays
{
    public sealed class ClientOverlayPublisher : IClientOverlayPublisher
    {
        private static readonly ClientOverlayPublisher s_instance =
            new ClientOverlayPublisher(new RawDataClientOverlayTransport());

        private readonly IClientOverlayTransport m_transport;

        public static ClientOverlayPublisher Instance
        {
            get { return s_instance; }
        }

        internal ClientOverlayPublisher(IClientOverlayTransport transport)
        {
            if (transport == null)
                throw new ArgumentNullException(nameof(transport));

            m_transport = transport;
        }

        public void Publish(WorldClient client, ClientOverlayPublication publication)
        {
            if (client == null || publication == null || !client.Connected)
                return;

            var prefix = publication.Kind == ClientOverlayPublicationKind.GameData
                ? "SOLOFUS_GDATA:"
                : "SOLOFUS_I18N:";
            var payload = Encoding.UTF8.GetBytes(prefix + publication.Json);
            if (payload == null || payload.Length == 0)
                return;

            m_transport.Send(client, payload);
        }
    }
}
