using System.Net;
using System.Net.Sockets;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ClientManagerAcceptClassificationTests
    {
        [Fact]
        public void ClassifyAcceptedConnection_ReportsSocketErrorBeforeNullEndpoint()
        {
            var result = ClientManager.ClassifyAcceptedConnection(SocketError.TooManyOpenSockets, null);

            Assert.Equal(ClientManager.AcceptClassificationKind.SocketError, result.Kind);
            Assert.Equal(SocketError.TooManyOpenSockets, result.SocketError);
            Assert.Null(result.Socket);
        }

        [Fact]
        public void ClassifyAcceptedConnection_NullSocketWithSuccess_IsInvalidEndpoint()
        {
            var result = ClientManager.ClassifyAcceptedConnection(SocketError.Success, null);

            Assert.Equal(ClientManager.AcceptClassificationKind.InvalidEndPoint, result.Kind);
        }

        [Fact]
        public void ClassifyAcceptedConnection_ConnectedSocket_IsAccepted()
        {
            using (var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            using (var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                listener.Listen(1);
                client.Connect((IPEndPoint)listener.LocalEndPoint);

                using (var accepted = listener.Accept())
                {
                    var result = ClientManager.ClassifyAcceptedConnection(SocketError.Success, accepted);

                    Assert.Equal(ClientManager.AcceptClassificationKind.Accepted, result.Kind);
                    Assert.Same(accepted, result.Socket);
                    Assert.NotNull(result.Socket.RemoteEndPoint);
                }
            }
        }

        [Fact]
        public void ClassifyAcceptedConnection_DisposedSocket_IsInvalidEndpoint()
        {
            using (var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            using (var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                listener.Listen(1);
                client.Connect((IPEndPoint)listener.LocalEndPoint);

                var accepted = listener.Accept();
                accepted.Close();

                var result = ClientManager.ClassifyAcceptedConnection(SocketError.Success, accepted);

                Assert.Equal(ClientManager.AcceptClassificationKind.InvalidEndPoint, result.Kind);
            }
        }
    }
}
