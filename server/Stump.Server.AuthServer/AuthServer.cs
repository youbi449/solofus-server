
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using Stump.Core.Attributes;
using Stump.Core.Threading;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.ORM;
using Stump.Server.AuthServer.IO;
using Stump.Server.AuthServer.IPC;
using Stump.Server.AuthServer.Managers;
using Stump.Server.AuthServer.Network;
using Stump.Server.AuthServer.Gateway;
using Stump.Server.AuthServer.Commands.Trigger;
using Stump.Server.BaseServer;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.BaseServer.Network;
using DatabaseConfiguration = Stump.ORM.DatabaseConfiguration;

namespace Stump.Server.AuthServer
{
    public class AuthServer : ServerBase<AuthServer>
    {
        [Variable]
        public static readonly bool HostAutoDefined = true;

        /// <summary>
        /// Current server address. Used if HostAutoDefined = false
        /// </summary>
        [Variable]
        public static readonly string Host = "127.0.0.1";

        /// <summary>
        /// Public server address. Used for AntiBotMesure
        /// </summary>
        [Variable]
        public static readonly string CustomHost = "127.0.0.1";

        /// <summary>
        /// Server port
        /// </summary>
        [Variable]
        public static readonly int Port = 443;

        [Variable]
        public static string IpcAddress = "localhost";

        [Variable]
        public static int IpcPort = 9102;

        [Variable]
        public static bool AuthGatewayEnabled = false;

        [Variable]
        public static string AuthGatewayHost = "127.0.0.1";

        [Variable]
        public static int AuthGatewayPort = 9103;

        [Variable]
        public static string AuthGatewaySecret = "";

        [Variable]
        public static bool AuthGatewayUseTls = false;


        [Variable]
        public static string ConnectionSwfPatch = "./swf_patchs/AuthPatch.swf";

        [Variable(Priority = 10)]
        public static string MaintenanceControlFile = "./maintenance.command";

        string m_host;

        [Variable(Priority = 10)]
        public static DatabaseConfiguration DatabaseConfiguration = new DatabaseConfiguration
        {
            ProviderName = "MySql.Data.MySqlClient",
            Host = "localhost",
            Port = "3306",
            DbName = "stump_auth",
            User = "root",
            Password = "",
        };

        private byte[] m_patchBuffer;
        public bool m_maintenanceMode;

        public IPCHost IpcHost
        {
            get;
            private set;
        }

        internal AuthGatewayServer AuthGateway
        {
            get;
            private set;
        }

        public AuthPacketHandler HandlerManager
        {
            get;
            private set;
        }

        public AuthServer() :
            base(Definitions.ConfigFilePath, Definitions.SchemaFilePath)
        {
        }

        public override void Initialize()
        {

            try
            {
                base.Initialize();
                ConsoleInterface = new AuthConsole();
                ConsoleBase.SetTitle($"#Solofus Authentification Server - {Version}");

                logger.Info("Initializing Database...");
                DBAccessor = new DatabaseAccessor(DatabaseConfiguration);
                DBAccessor.RegisterMappingAssembly(Assembly.GetExecutingAssembly());
                InitializationManager.Initialize(InitializationPass.Database);
                DBAccessor.Initialize();

                logger.Info("Opening Database...");
                DBAccessor.OpenConnection();
                DataManager.DefaultDatabase = DBAccessor.Database;
                DataManagerAllocator.Assembly = Assembly.GetExecutingAssembly();

                logger.Info("Register Messages...");
                MessageReceiver.Initialize();
                ProtocolTypeManager.Initialize();

                logger.Info("Register Packets Handlers...");
                HandlerManager = AuthPacketHandler.Instance;
                HandlerManager.RegisterAll(Assembly.GetExecutingAssembly());

                logger.Info("Register Commands...");
                CommandManager.RegisterAll(Assembly.GetExecutingAssembly());

                logger.Info("Start World Servers Manager");
                WorldServerManager.Instance.Initialize();

                logger.Info("Initialize Account Manager");
                AccountManager.Instance.Initialize();

                Task.Factory.StartNewDelayed(800, () => logger.Info("Initialize DDOS Firewall Manager")).Wait();

                Task.Factory.StartNewDelayed(1200, () => logger.Info("DDOS Patched !")).Wait();

                logger.Info("Initialize IPC Server..");
                IpcHost = new IPCHost(IpcAddress, IpcPort);

                if (AuthGatewayEnabled && !string.IsNullOrWhiteSpace(AuthGatewaySecret))
                {
                    AuthGateway = new AuthGatewayServer(AuthGatewayHost, AuthGatewayPort, AuthGatewaySecret, AuthGatewayUseTls);
                }
                else if (AuthGatewayEnabled)
                {
                    logger.Warn("Auth Gateway is enabled but no secret is configured. Gateway remains disabled.");
                }

                InitializationManager.InitializeAll();
                IsInitialized = true;

                if (Environment.GetCommandLineArgs().Contains("-maintenance"))
                    m_maintenanceMode = true;
            }
            catch (Exception ex)
            {
                HandleCrashException(ex);
                Shutdown();
            }
        }

        public override void Start()
        {
            base.Start();

            if (m_maintenanceMode)
                ClientManager.RejectConnections();

            logger.Info("Start Ipc Server");
            IpcHost.Start();

            if (AuthGateway != null)
            {
                logger.Info("Start Auth Gateway on {0}:{1}", AuthGatewayHost, AuthGatewayPort);
                AuthGateway.Start();
            }

            logger.Info("Starting Console Handler Interface...");
            ConsoleInterface.Start();

            logger.Info("Start listening on port : " + Port + "...");
            m_host = HostAutoDefined ? IPAddress.Loopback.ToString() : Host;

            ClientManager.Start(m_host, Port);

            IOTaskPool.Start();

            StartTime = DateTime.Now;
            IOTaskPool.CallPeriodically(1000, ProcessMaintenanceControlFile);
        }

        private void ProcessMaintenanceControlFile()
        {
            if (!File.Exists(MaintenanceControlFile))
                return;

            string command;
            try
            {
                command = File.ReadAllText(MaintenanceControlFile).Trim();
                File.Delete(MaintenanceControlFile);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Unable to consume the maintenance control file.");
                return;
            }

            if (string.IsNullOrWhiteSpace(command))
                return;

            CommandManager.HandleCommand(new AuthConsoleTrigger(command));
        }

        public byte[] GetConnectionSwfPatch()
        {
            if (m_patchBuffer != null)
                return m_patchBuffer;

            if (File.Exists(ConnectionSwfPatch))
                return m_patchBuffer = File.ReadAllBytes(ConnectionSwfPatch);

            logger.Warn("SWF Patch for connection not found ({0}", ConnectionSwfPatch);
            return null;
        }


        protected override void OnShutdown()
        {
            if (AuthGateway != null)
                AuthGateway.Dispose();
            DBAccessor.CloseConnection();
        }

        protected override BaseClient CreateClient(Socket s)
        {
            return new AuthClient(s);
        }

        public IEnumerable<AuthClient> FindClients(Predicate<AuthClient> predicate)
        {
            return ClientManager.FindAll(predicate);
        }
    }
}
