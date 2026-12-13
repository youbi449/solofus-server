using System;
using System.Net;
using System.Net.Sockets;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ClientManagerSocketCleanupTests
    {
        [Fact]
        public void CloseAcceptedSocket_ClosesSocketAfterPeerDisconnects()
        {
            using (var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            using (var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                listener.Listen(1);
                client.Connect((IPEndPoint)listener.LocalEndPoint);

                using (var accepted = listener.Accept())
                {
                    client.Shutdown(SocketShutdown.Both);
                    client.Close();

                    ClientManager.CloseAcceptedSocket(accepted);

                    Assert.Throws<ObjectDisposedException>(() => accepted.Send(new byte[] { 1 }));
                }
            }
        }

        [Fact]
        public void CloseAcceptedSocket_IgnoresNullSocket()
        {
            ClientManager.CloseAcceptedSocket(null);
        }
    }
}
