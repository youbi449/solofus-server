using System;
using System.Net.Sockets;
using System.Threading;

namespace Stump.Server.BaseServer.Network
{
    public static class OwnedSocketLifetime
    {
        public static void Close(ref Socket ownedSocket)
        {
            var socket = Interlocked.Exchange(ref ownedSocket, null);
            if (socket == null)
                return;

            try
            {
                if (socket.Connected)
                    socket.Shutdown(SocketShutdown.Both);
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }

            try
            {
                socket.Close();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}
