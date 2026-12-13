
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using Stump.Core.Attributes;
using Stump.Core.Mathematics;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.ORM;
using Stump.Server.BaseServer;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.BaseServer.Network;
using Stump.Server.BaseServer.Plugins;
using Stump.Server.WorldServer.Core.IO;
using Stump.Server.WorldServer.Core.IPC;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Headless;
using ServiceStack.Text;
using DatabaseConfiguration = Stump.ORM.DatabaseConfiguration;
using System.Threading.Tasks;
using Stump.Core.Threading;

namespace Stump.Server.WorldServer
{
    public class WorldServer : ServerBase<WorldServer>
    {
        /// <summary>
        /// Current server adress
        /// </summary>
        [Variable]
        public readonly static string Host = "127.0.0.1";

        /// <summary>
        /// Server port
        /// </summary>
        [Variable]
        public readonly static int Port = 3467;

        [Variable(true)]
        public static WorldServerData ServerInformation = new WorldServerData
        {
            Id = 1,
            Name = "Solofus",
            Address = "localhost",
            Port = 3467,
            Capacity = 2000,
            RequiredRole = RoleEnum.Player,
            RequireSubscription = false,
        };

        [Variable(Priority = 10)]
        public static DatabaseConfiguration DatabaseConfiguration = new DatabaseConfiguration
        {
            Host = "localhost",
            Port = "3306",
            DbName = "stump_world",
            User = "root",
            Password = "",
            ProviderName = "MySql.Data.MySqlClient",
            //UpdateFileDir = "./sql_update/",
        };

        [Variable(true)]
        public static int AutoSaveInterval = 30 * 60;

        [Variable(true)]
        public static bool SaveMessage = false;

        [Variable(Priority = 10)]
        public static string MaintenanceControlFile = "./maintenance.command";

        public WorldVirtualConsole VirtualConsoleInterface
        {
            get;
            protected set;
        }

        public WorldPacketHandler HandlerManager
        {
            get;
            private set;
        }
        public WorldServer()
            : base(Definitions.ConfigFilePath, Definitions.SchemaFilePath)
        {

        }

        protected override string GetSessionLogFileName()
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1)
            {
                var command = args[1];
                if (command.Equals("inspect-adventurer", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("analyze-adventurer-run", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("inspect-spell", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("inspect-spell-artifact", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("inspect-semantic", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-spell-contracts", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-contracts", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-mechanics", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-probe-plan", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-probe-coverage", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-spell-understanding", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("export-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("probe-adventurer-spell", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("understand-adventurer-spell", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("audit-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("audit-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("diff-client-server-spells", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("audit-adventurer-spell-contracts", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("combat-runtime", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("combat-runtime-batch", StringComparison.OrdinalIgnoreCase))
                    return null;
            }

            return "worldserver.log";
        }

        public override void Initialize()
        {
            base.Initialize();
            ConsoleInterface = new WorldConsole();
            VirtualConsoleInterface = new WorldVirtualConsole();
            ConsoleBase.SetTitle($"#Solofus World Server - {Version} : {ServerInformation.Name}");

            logger.Info("Initializing Database...");
            DBAccessor = new DatabaseAccessor(DatabaseConfiguration);
            DBAccessor.RegisterMappingAssembly(Assembly.GetExecutingAssembly());

            foreach (var plugin in PluginManager.Instance.GetPlugins())
                DBAccessor.RegisterMappingAssembly(plugin.PluginAssembly);

            InitializationManager.Initialize(InitializationPass.Database);
            DBAccessor.Initialize();

            logger.Info("Opening Database...");
            DBAccessor.OpenConnection();
            DataManager.DefaultDatabase = DBAccessor.Database;
            DataManagerAllocator.Assembly = Assembly.GetExecutingAssembly();
            DBAccessor.Database.ExecutingCommand += OnExecutingDBCommand;

            logger.Info("Register Messages...");
            MessageReceiver.Initialize();
            ProtocolTypeManager.Initialize();

            logger.Info("Register Packet Handlers...");
            HandlerManager = WorldPacketHandler.Instance;
            HandlerManager.RegisterAll(Assembly.GetExecutingAssembly());

            logger.Info("Register Commands...");
            CommandManager.RegisterAll(Assembly.GetExecutingAssembly());

            InitializationManager.InitializeAll();
            CommandManager.LoadOrCreateCommandsInfo(CommandsInfoFilePath);
            IsInitialized = true;
        }

        private void OnExecutingDBCommand(ORM.Database arg1, IDbCommand arg2)
        {
            if (!Initializing && !IOTaskPool.IsInContext)
            {
                logger.Warn("Execute DB command out the IO task pool : " + arg2.CommandText);
            }
        }

        protected override void OnPluginAdded(PluginContext plugincontext)
        {
            CommandManager.RegisterAll(plugincontext.PluginAssembly);

            base.OnPluginAdded(plugincontext);
        }

        public override void Start()
        {
            base.Start();

            logger.Info("Start Auto-Save Cyclic Task");
            IOTaskPool.CallPeriodically(AutoSaveInterval * 1000, World.Instance.Save);

            logger.Info("Starting Console Handler Interface...");
            ConsoleInterface.Start();

            logger.Info("Starting IPC Communications ...");
            IPCAccessor.Instance.Start();

            logger.Info("Start listening on port : " + Port + "...");
            ClientManager.Start(Host, Port);

            IOTaskPool.Start();
            StartTime = DateTime.Now;
            IOTaskPool.CallPeriodically(1000, ProcessMaintenanceControlFile);
        }

        /// <summary>
        /// Starts only the background task pool needed by isolated runtime smoke commands.
        /// It deliberately skips network listeners and IPC.
        /// </summary>
        public void StartRuntimeSmokeTasks()
        {
            if (IOTaskPool != null)
                IOTaskPool.Start();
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

            CommandManager.HandleCommand(new WorldConsoleTrigger(command));
        }

        protected override BaseClient CreateClient(Socket s)
        {
            return new WorldClient(s);
        }

        protected override void DisconnectAfkClient()
        {
            // todo : this is not an afk check but a timeout check

            var afkClients = FindClients(client =>
                DateTime.Now.Subtract(client.LastActivity).TotalSeconds >= BaseServer.Settings.InactivityDisconnectionTime);

            foreach (var client in afkClients)
            {
                client.DisconnectAfk();
            }
        }

        public bool DisconnectClient(int accountId)
        {
            IEnumerable<WorldClient> clients = FindClients(client => client.Account != null && client.Account.Id == accountId);

            foreach (var client in clients)
            {
                client.Disconnect();
            }

            var headlessDisconnected = HeadlessSessionTracker.Instance.DisconnectByAccountId(accountId);

            return clients.Any() || headlessDisconnected;
        }

        public WorldClient[] FindClients(Predicate<WorldClient> predicate)
        {
            return ClientManager.FindAll(predicate);
        }

        private DateTime m_lastAnnouncedTime;
        private readonly ShutdownAnnouncementTracker m_shutdownAnnouncementTracker = new ShutdownAnnouncementTracker();

        public override void ScheduleShutdown(TimeSpan timeBeforeShuttingDown)
        {
            base.ScheduleShutdown(timeBeforeShuttingDown);

            m_shutdownAnnouncementTracker.Reset();
            if (TimeSpan.FromMinutes(AutomaticShutdownTimer) - UpTime > timeBeforeShuttingDown)
                AnnounceScheduledShutdownCountdown();
        }

        public override void CancelScheduledShutdown()
        {
            base.CancelScheduledShutdown();

            m_shutdownAnnouncementTracker.Reset();
            World.Instance.SendAnnounce("Reboot canceled !", Color.Red);
        }

        protected override void CheckScheduledShutdown()
        {
            var automaticRemaining = TimeSpan.FromMinutes(AutomaticShutdownTimer) - UpTime;
            var scheduledRemaining = ScheduledShutdownDate - DateTime.Now;

            if (IsShutdownScheduled && automaticRemaining > scheduledRemaining)
            {
                AnnounceScheduledShutdownCountdown();
            }
            else
            {
                CheckAutomaticShutdownAnnouncement();
            }

            base.CheckScheduledShutdown();
        }

        private void CheckAutomaticShutdownAnnouncement()
        {
            var diff = TimeSpan.FromMinutes(AutomaticShutdownTimer) - UpTime;

            if (diff >= TimeSpan.FromHours(12))
                return;

            var announceDiff = DateTime.Now - m_lastAnnouncedTime;

            if (diff > TimeSpan.FromHours(1) && announceDiff >= TimeSpan.FromHours(1))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromHours(diff.TotalHours.RoundToNearest(1)), true);
            }
            else if (diff > TimeSpan.FromMinutes(30) && diff <= TimeSpan.FromHours(1) && announceDiff >= TimeSpan.FromMinutes(10))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromMinutes(diff.TotalMinutes.RoundToNearest(30)), true);
            }
            else if (diff > TimeSpan.FromMinutes(10) && diff <= TimeSpan.FromMinutes(30) && announceDiff >= TimeSpan.FromMinutes(5))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromMinutes(diff.TotalMinutes.RoundToNearest(10)), true);
            }
            else if (diff > TimeSpan.FromMinutes(5) && diff <= TimeSpan.FromMinutes(10) && announceDiff >= TimeSpan.FromMinutes(2))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromMinutes(diff.TotalMinutes), true);
            }
            else if (diff > TimeSpan.FromMinutes(1) && diff <= TimeSpan.FromMinutes(5) && announceDiff >= TimeSpan.FromMinutes(1))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromMinutes(diff.TotalMinutes.RoundToNearest(1)), true);
            }
            else if (diff > TimeSpan.FromSeconds(10) && diff <= TimeSpan.FromMinutes(1) && announceDiff >= TimeSpan.FromSeconds(10))
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromSeconds(diff.TotalSeconds.RoundToNearest(10)), true);
            }
            else if (diff <= TimeSpan.FromSeconds(10) && diff > TimeSpan.Zero)
            {
                AnnounceTimeBeforeShutdown(TimeSpan.FromSeconds(diff.Seconds), true);
            }
        }

        private void AnnounceScheduledShutdownCountdown()
        {
            var remaining = ScheduledShutdownDate - DateTime.Now;
            var minutes = m_shutdownAnnouncementTracker.GetNextAnnouncementMinute(remaining);

            if (!minutes.HasValue)
                return;

            var suffix = minutes.Value > 1 ? "s" : string.Empty;
            var message = $"Le serveur va redémarrer dans {minutes.Value} minute{suffix}. Merci de terminer vos activités.";
            World.Instance.SendAnnounce(message, Color.OrangeRed);
        }

        private void AnnounceTimeBeforeShutdown(TimeSpan time, bool automatic)
        {
            World.Instance.SendAnnounce(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 15, time.ToString(@"hh\h\ mm\m\ ss\s"));
            m_lastAnnouncedTime = DateTime.Now;
        }

        protected override void OnShutdown()
        {
            if (IsInitialized)
            {
                var wait = new AutoResetEvent(false);
                IOTaskPool.ExecuteInContext(() =>
                {
                    World.Instance.Stop(true);
                    World.Instance.Save();
                    wait.Set();
                });

                wait.WaitOne(-1);
            }

            IPCAccessor.Instance.Stop();

            if (IOTaskPool != null)
                IOTaskPool.Stop();

            if (ClientManager == null)
                return;

            ClientManager.Pause();

            foreach (var client in ClientManager.Clients.ToArray())
            {
                client.Disconnect();
            }

            ClientManager.Close();
        }
    }

    internal static class ShutdownAnnouncementPolicy
    {
        public static int? GetAnnouncementMinute(TimeSpan remaining)
        {
            var minutes = (int)Math.Ceiling(remaining.TotalMinutes);

            if (minutes == 10 || minutes >= 1 && minutes <= 5)
                return minutes;

            return null;
        }
    }

    internal sealed class ShutdownAnnouncementTracker
    {
        private int? m_lastAnnouncementMinute;

        public int? GetNextAnnouncementMinute(TimeSpan remaining)
        {
            var minute = ShutdownAnnouncementPolicy.GetAnnouncementMinute(remaining);

            if (!minute.HasValue || minute == m_lastAnnouncementMinute)
                return null;

            m_lastAnnouncementMinute = minute;
            return minute;
        }

        public void Reset()
        {
            m_lastAnnouncementMinute = null;
        }
    }
}
