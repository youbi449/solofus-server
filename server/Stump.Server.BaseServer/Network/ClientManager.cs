using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using NLog;
using Stump.Core.Attributes;
using Stump.Core.Pool;
using Stump.Core.Reflection;

namespace Stump.Server.BaseServer.Network
{
    public class ClientManager : Singleton<ClientManager>
    {
        private readonly Logger logger = LogManager.GetCurrentClassLogger();

        #region Config Variables
        /// <summary>
        /// Max number of clients connected
        /// </summary>
        [Variable]
        public static int MaxConcurrentConnections = 2000;

        /// <summary>
        /// Max number of clients waiting for a connection
        /// </summary>
        [Variable]
        public static int MaxPendingConnections = 100;

        /// <summary>
        /// Max number of clients connected on the same IP or NULL for unlimited
        /// </summary>
        [Variable]
        public static int? MaxIPConnexions = 10;

        /// <summary>
        /// Buffer size /!\ Advanced users only /!\
        /// </summary>
        [Variable]
        public static int BufferSize = 8192; 
        #endregion

        #region Events

        public event Action<BaseClient> ClientConnected;

        private void NotifyClientConnected(BaseClient client)
        {
            var handler = ClientConnected;
            if (handler != null) handler(client);
        }

        public event Action<BaseClient> ClientDisconnected;

        private void NotifyClientDisconnected(BaseClient client)
        {
            var handler = ClientDisconnected;
            if (handler != null) handler(client);
        } 

        #endregion

        public delegate BaseClient CreateClientHandler(Socket clientSocket);

        private CreateClientHandler m_createClientDelegate;

        private readonly Socket m_listenSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream,
                                                    ProtocolType.Tcp);

        private readonly List<BaseClient> m_clients = new List<BaseClient>();

        private readonly SocketAsyncEventArgs m_acceptArgs = new SocketAsyncEventArgs(); // async arg used on client connection
        private SemaphoreSlim m_semaphore; // limit the number of threads accessing to a ressource

        private readonly AutoResetEvent m_resumeEvent = new AutoResetEvent(false);
        private int m_acceptFailureCount;
        private DateTime m_lastAcceptFailureLogUtc = DateTime.MinValue;
        private static readonly TimeSpan AcceptFailureLogInterval = TimeSpan.FromSeconds(5);
        private const int ResourceAcceptBackoffMs = 100;

        private const int TcpKeepAliveTimeMs = 60000;
        private const int TcpKeepAliveIntervalMs = 10000;
        private const int SiOKeepAliveVals = unchecked((int)0x98000000);
        private const int TcpKeepAliveSeconds = TcpKeepAliveTimeMs / 1000;
        private const int TcpKeepAliveIntervalSeconds = TcpKeepAliveIntervalMs / 1000;
        private const int LinuxProtocolTcp = 6; // IPPROTO_TCP
        private const int LinuxTcpKeepIdle = 4; // TCP_KEEPIDLE
        private const int LinuxTcpKeepIntvl = 5; // TCP_KEEPINTVL
        private static bool s_tcpKeepAliveUnsupportedLogged;

        [DllImport("libc", SetLastError = true)]
        private static extern int setsockopt(IntPtr socket, int level, int optionName, ref int value, int length);

        /// <summary>
        /// List of connected Clients
        /// </summary>
        public ReadOnlyCollection<BaseClient> Clients
        {
            get { return m_clients.AsReadOnly(); }
        }

        public int Count
        {
            get
            {
                return m_clients.Count;
            }
        }

        public bool Paused
        {
            get;
            private set;
        }

        /// <summary>
        /// Refuses new sockets while keeping current clients connected.
        /// </summary>
        public bool RejectNewConnections
        {
            get;
            private set;
        }

        public bool IsInitialized
        {
            get;
            private set;
        }

        public bool Started
        {
            get;
            private set;
        }

        public string Host
        {
            get;
            private set;
        }

        public int Port
        {
            get;
            private set;
        }

        public bool IsFull
        {
            get;
            private set;
        }

        public void Initialize(CreateClientHandler createClientHandler)
        {
            if (IsInitialized)
                throw new Exception("ClientManager already initialized");

            if (!ObjectPoolMgr.ContainsType<PoolableSocketArgs>())
            {
                ObjectPoolMgr.RegisterType(() => new PoolableSocketArgs());
                ObjectPoolMgr.SetMinimumSize<PoolableSocketArgs>(MaxConcurrentConnections);
            }

            m_createClientDelegate = createClientHandler;

            // init semaphore
            m_semaphore = new SemaphoreSlim(MaxConcurrentConnections, MaxConcurrentConnections);
            m_acceptArgs.Completed += (sender, e) => ProcessAccept(e);

            IsInitialized = true;
        }

        /// <summary>
        /// Start to listen client connections
        /// </summary>
        public void Start(string address, int port)
        {
            if (!IsInitialized)
                throw new Exception("Attempt to start ClientManager before initializing it. Call Initialize()");

            if (Started)
                throw new Exception("ClientManager already started");

            Host = address;
            Port = port;

            var ipEndPoint = new IPEndPoint(Dns.GetHostAddresses(Host).First(ip => ip.AddressFamily == AddressFamily.InterNetwork), Port);
            m_listenSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            m_listenSocket.NoDelay = true;
            m_listenSocket.Bind(ipEndPoint);
            m_listenSocket.Listen(MaxPendingConnections);

            Started = true;

            StartAccept();
        }

        /// <summary>
        /// Pause the listener and reject all new connections
        /// </summary>
        public void Pause()
        {
            Paused = true;
        }

        /// <summary>
        /// Resume the actual pause
        /// </summary>
        public void Resume()
        {
            Paused = false;

            m_resumeEvent.Set();
        }

        public void RejectConnections()
        {
            RejectNewConnections = true;
        }

        public void AllowConnections()
        {
            RejectNewConnections = false;
        }

        /// <summary>
        /// Close the listener and dispose ressources
        /// </summary>
        public void Close()
        {
            // interrupt accept process
            Paused = true;

            m_listenSocket.Close();
            m_listenSocket.Dispose();
        }

        private void StartAccept()
        {
            m_acceptArgs.AcceptSocket = null;

            if (m_semaphore.CurrentCount == 0)
            {
                logger.Warn("Connected clients limits reached ! ({0}) Waiting for a disconnection ...", Count);
                IsFull = true;
            }

            // thread block if the max connections limit is reached
            m_semaphore.Wait();

            if (IsFull)
            {
                IsFull = false;
                logger.Warn("A client get disconnected, connection allowed", m_semaphore.CurrentCount);
            }

            // raise or not the event depending on AcceptAsync return
            if (!m_listenSocket.AcceptAsync(m_acceptArgs))
            {
                ProcessAccept(m_acceptArgs);
            }
        }

        /// <summary>
        /// Called when a new client is connecting
        /// </summary>
        /// <param name="e"></param>
        private void ProcessAccept(SocketAsyncEventArgs e)
        {
            BaseClient client = null;
            try
            {
                var classification = ClassifyAcceptedConnection(e.SocketError, e.AcceptSocket);
                if (classification.Kind != AcceptClassificationKind.Accepted)
                {
                    NotifyAcceptFailure(classification);
                    CloseAcceptedSocket(e.AcceptSocket);
                    m_semaphore.Release();
                    return;
                }

                if (RejectNewConnections)
                {
                    logger.Info("Maintenance state. Rejecting a new connection.");
                    CloseAcceptedSocket(classification.Socket);

                    m_semaphore.Release();
                    return;
                }

                // do not accept connections while pausing
                if (Paused)
                {
                    logger.Warn("Pause state. Connection pending ...", m_semaphore.CurrentCount);
                    // if paused wait until Resume() is called
                    m_resumeEvent.WaitOne();
                }

                var acceptedSocket = classification.Socket;
                try
                {
                    var IP = ((IPEndPoint) acceptedSocket.RemoteEndPoint).Address;

                    if (MaxIPConnexions.HasValue && CountClientWithSameIp(IP) > MaxIPConnexions.Value)
                    {
                        logger.Error("Client {0} try to connect more then {1} times",
                            acceptedSocket.RemoteEndPoint.ToString(), MaxIPConnexions.Value);
                        CloseAcceptedSocket(acceptedSocket);
                        m_semaphore.Release();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    logger.Error("Invalid remote end-point. Exception : {0}", ex);
                    CloseAcceptedSocket(acceptedSocket);
                    m_semaphore.Release();
                    return;
                }

                // use a async arg from the pool avoid to re-allocate memory on each connection

                EnableTcpKeepAlive(acceptedSocket);

                // create the client instance
                client = m_createClientDelegate(acceptedSocket);

                lock (m_clients)
                    m_clients.Add(client);

                NotifyClientConnected(client);

                client.BeginReceive();
            }
            catch (Exception ex)
            {
                // if an error occurs we do our possible to reset all possible allocated ressources
                logger.Error("Cannot accept a connection from {0}. Exception : {1}", e.RemoteEndPoint, ex);

                if (client != null)
                {
                    // Disconnect closes the socket (see BaseClient.Dispose) and untracks the client.
                    // OnClientDisconnected alone left the accepted FD open on this path.
                    client.Disconnect();
                }
                else
                {
                    m_semaphore.Release();
                    CloseAcceptedSocket(e.AcceptSocket);
                }
            }
            finally
            {
                StartAccept();
            }
        }

        internal enum AcceptClassificationKind
        {
            Accepted,
            SocketError,
            InvalidEndPoint,
        }

        internal sealed class AcceptClassification
        {
            public AcceptClassificationKind Kind { get; private set; }
            public SocketError SocketError { get; private set; }
            public Socket Socket { get; private set; }

            public static AcceptClassification Accepted(Socket socket)
            {
                return new AcceptClassification
                {
                    Kind = AcceptClassificationKind.Accepted,
                    SocketError = SocketError.Success,
                    Socket = socket,
                };
            }

            public static AcceptClassification ForSocketError(SocketError socketError)
            {
                return new AcceptClassification
                {
                    Kind = AcceptClassificationKind.SocketError,
                    SocketError = socketError,
                };
            }

            public static AcceptClassification InvalidEndPoint()
            {
                return new AcceptClassification
                {
                    Kind = AcceptClassificationKind.InvalidEndPoint,
                    SocketError = SocketError.Success,
                };
            }
        }

        /// <summary>
        /// Classifies an AcceptAsync completion. SocketError is checked before RemoteEndPoint,
        /// so EMFILE/TooManyOpenSockets is not mislabeled as a null end-point.
        /// </summary>
        internal static AcceptClassification ClassifyAcceptedConnection(SocketError socketError, Socket acceptSocket)
        {
            if (socketError != SocketError.Success)
                return AcceptClassification.ForSocketError(socketError);

            try
            {
                if (acceptSocket == null || acceptSocket.RemoteEndPoint == null)
                    return AcceptClassification.InvalidEndPoint();
            }
            catch (ObjectDisposedException)
            {
                return AcceptClassification.InvalidEndPoint();
            }
            catch (SocketException)
            {
                return AcceptClassification.InvalidEndPoint();
            }

            return AcceptClassification.Accepted(acceptSocket);
        }

        private void NotifyAcceptFailure(AcceptClassification classification)
        {
            m_acceptFailureCount++;
            var now = DateTime.UtcNow;
            if (now - m_lastAcceptFailureLogUtc >= AcceptFailureLogInterval)
            {
                if (classification.Kind == AcceptClassificationKind.SocketError)
                {
                    logger.Error(
                        "Accept failed {0} time(s) since last report. SocketError={1}",
                        m_acceptFailureCount,
                        classification.SocketError);
                }
                else
                {
                    logger.Error(
                        "Accept failed {0} time(s) since last report. Invalid remote end-point (null)",
                        m_acceptFailureCount);
                }

                m_lastAcceptFailureLogUtc = now;
                m_acceptFailureCount = 0;
            }

            // When the process hits nofile/EMFILE, AcceptAsync completes without draining the
            // listen backlog. Tight-looping keeps Recv-Q saturated; brief backoff lets disconnects free FDs.
            if (classification.Kind == AcceptClassificationKind.SocketError &&
                (classification.SocketError == SocketError.TooManyOpenSockets ||
                 classification.SocketError == SocketError.NoBufferSpaceAvailable ||
                 classification.SocketError == SocketError.SystemNotReady))
            {
                Thread.Sleep(ResourceAcceptBackoffMs);
            }
        }

        /// <summary>
        /// Sends periodic TCP probes so idle sessions are not silently dropped by
        /// NAT boxes / firewalls between the client and the server.
        /// SIO_KEEPALIVE_VALS is Windows-only; on Unix (Mono) the per-option
        /// setsockopt calls are used instead. OS defaults keep SO_KEEPALIVE as fallback.
        /// </summary>
        private void EnableTcpKeepAlive(Socket socket)
        {
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);

                var platform = (int)Environment.OSVersion.Platform;
                if (platform == 4 || platform == 128)
                {
                    var tuned =
                        SetLinuxTcpKeepAlive(socket, LinuxTcpKeepIdle, TcpKeepAliveSeconds) &&
                        SetLinuxTcpKeepAlive(socket, LinuxTcpKeepIntvl, TcpKeepAliveIntervalSeconds);

                    if (!tuned)
                        LogTcpKeepAliveUnsupported();
                }
                else
                {
                    var optionInValue = BitConverter.GetBytes(1)
                        .Concat(BitConverter.GetBytes(TcpKeepAliveTimeMs))
                        .Concat(BitConverter.GetBytes(TcpKeepAliveIntervalMs))
                        .ToArray();

                    socket.IOControl(SiOKeepAliveVals, optionInValue, null);
                }
            }
            catch (Exception ex)
            {
                LogTcpKeepAliveUnsupported(ex);
            }
        }

        private static bool SetLinuxTcpKeepAlive(Socket socket, int optionName, int seconds)
        {
            var value = seconds;
            return setsockopt(socket.Handle, LinuxProtocolTcp, optionName, ref value, sizeof(int)) == 0;
        }

        private void LogTcpKeepAliveUnsupported(Exception ex = null)
        {
            if (s_tcpKeepAliveUnsupportedLogged)
                return;

            s_tcpKeepAliveUnsupportedLogged = true;

            if (ex == null)
                logger.Warn("TCP keepalive tuning unavailable on this platform, using OS defaults.");
            else
                logger.Warn(ex, "TCP keepalive tuning unavailable on this platform, using OS defaults.");
        }

        internal static void CloseAcceptedSocket(Socket socket)
        {
            if (socket == null)
                return;

            try
            {
                socket.Close();
            }
            catch (ObjectDisposedException)
            {
                // The socket was already closed while the accept callback was running.
            }
        }

        public void OnClientDisconnected(BaseClient client)
        {
            bool removed;
            lock (m_clients)
                removed = m_clients.Remove(client);

            if (!removed)
                return;

            NotifyClientDisconnected(client);

            m_semaphore.Release();
        }

        public PoolableSocketArgs PopSocketArg()
        {
            var arg = ObjectPoolMgr.ObtainObject<PoolableSocketArgs>();
            return arg;
        }

        public void PushSocketArg(PoolableSocketArgs args)
        {
            ObjectPoolMgr.ReleaseObject(args);
        }

        public BaseClient[] FindAll(Predicate<BaseClient> predicate)
        {
            lock (m_clients)
            {
                return m_clients.Where(entry => predicate(entry)).ToArray();
            }
        }

        public T[] FindAll<T>(Predicate<T> predicate)
        {
            lock (m_clients)
            {
                return m_clients.OfType<T>().Where(entry => predicate(entry)).ToArray();
            }
        }

        public T[] FindAll<T>()
        {
            lock (m_clients)
            {
                return m_clients.OfType<T>().ToArray();
            }
        }

        public int CountClientWithSameIp(IPAddress ipAddress)
        {
            lock (m_clients)
            {
                var count = 0;
                foreach (var t in m_clients)
                {
                    // Intentionally not gated on Socket.Connected (stale flag): a tracked
                    // client still holds its slot until OnClientDisconnected removes it.
                    if (t.Socket != null && t.Socket.RemoteEndPoint != null)
                    {
                        var ip = ((IPEndPoint) t.Socket.RemoteEndPoint).Address;
                        if (ip.Equals(ipAddress) && ip.AddressFamily == AddressFamily.InterNetwork)
                            count++;
                    }
                }

                return count;
            }
        }
    }
}
