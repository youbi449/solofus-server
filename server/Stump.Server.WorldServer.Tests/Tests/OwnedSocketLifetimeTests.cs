using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class OwnedSocketLifetimeTests
    {
        [Fact]
        public void Close_IgnoresNullSocket()
        {
            Socket ownedSocket = null;

            OwnedSocketLifetime.Close(ref ownedSocket);

            Assert.Null(ownedSocket);
        }

        [Fact]
        public void Close_ClosesSocketAfterPeerAlreadyDisconnected()
        {
            using (var listener = CreateListener())
            using (var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                client.Connect((IPEndPoint)listener.LocalEndPoint);

                using (var accepted = listener.Accept())
                {
                    client.Shutdown(SocketShutdown.Both);
                    client.Close();

                    try
                    {
                        var buffer = new byte[1];
                        accepted.ReceiveTimeout = 500;
                        accepted.Receive(buffer);
                    }
                    catch (SocketException)
                    {
                    }

                    Socket ownedSocket = accepted;

                    OwnedSocketLifetime.Close(ref ownedSocket);

                    Assert.Null(ownedSocket);
                    AssertSocketDisposed(accepted);
                }
            }
        }

        [Fact]
        public void Close_ClosesConnectedSocket()
        {
            using (var listener = CreateListener())
            using (var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                client.Connect((IPEndPoint)listener.LocalEndPoint);

                using (var accepted = listener.Accept())
                {
                    Socket ownedSocket = accepted;

                    OwnedSocketLifetime.Close(ref ownedSocket);

                    Assert.Null(ownedSocket);
                    AssertSocketDisposed(accepted);
                }
            }
        }

        [Fact]
        public void Close_CanBeCalledTwice()
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            Socket ownedSocket = socket;

            OwnedSocketLifetime.Close(ref ownedSocket);
            OwnedSocketLifetime.Close(ref ownedSocket);

            Assert.Null(ownedSocket);
            AssertSocketDisposed(socket);
        }

        [Fact]
        public void Close_CanBeCalledConcurrently()
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            Socket ownedSocket = socket;
            using (var start = new ManualResetEventSlim(false))
            {
                var first = Task.Run(() =>
                {
                    start.Wait();
                    OwnedSocketLifetime.Close(ref ownedSocket);
                });
                var second = Task.Run(() =>
                {
                    start.Wait();
                    OwnedSocketLifetime.Close(ref ownedSocket);
                });

                start.Set();
                Task.WaitAll(first, second);
            }

            Assert.Null(ownedSocket);
            AssertSocketDisposed(socket);
        }

        [Fact]
        public void Close_IgnoresAlreadyDisposedSocket()
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.Dispose();
            Socket ownedSocket = socket;

            OwnedSocketLifetime.Close(ref ownedSocket);

            Assert.Null(ownedSocket);
        }

        private static Socket CreateListener()
        {
            var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen(1);
            return listener;
        }

        private static void AssertSocketDisposed(Socket socket)
        {
            Assert.Throws<ObjectDisposedException>(() => socket.Send(new byte[] { 1 }));
        }
    }
}
