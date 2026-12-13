using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class RestartCommand : CommandBase
    {
        private const string LaunchLoopEnvironmentVariable = "SOLOFUS_WORLD_LOOP";

        public RestartCommand()
        {
            Aliases = new[] { "restart" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Redemarre le serveur en declenchant un arret propre";
        }

        public override void Execute(TriggerBase trigger)
        {
            trigger.ReplyBold("[RESTART] Arret du serveur en cours. Relance automatique en preparation.");

            var launchedByLoopScript = string.Equals(
                Environment.GetEnvironmentVariable(LaunchLoopEnvironmentVariable),
                "1",
                StringComparison.OrdinalIgnoreCase);

            if (!launchedByLoopScript)
            {
                if (!TryStartReplacementProcess(trigger))
                {
                    trigger.ReplyError("[RESTART] Impossible de relancer automatiquement le serveur. Il sera uniquement arrete.");
                }
            }

            WorldServer.Instance.IsNoExitShutdown = false;

            Task.Run(() =>
            {
                // Allow console output to flush before the process exits.
                Thread.Sleep(250);
                WorldServer.Instance.Shutdown();
            });
        }

        private static bool TryStartReplacementProcess(TriggerBase trigger)
        {
            try
            {
                using (var currentProcess = Process.GetCurrentProcess())
                {
                    var executablePath = currentProcess.MainModule?.FileName;

                    if (string.IsNullOrWhiteSpace(executablePath))
                    {
                        return false;
                    }

                    var arguments = BuildArgumentString(Environment.GetCommandLineArgs().Skip(1));

                    var startInfo = new ProcessStartInfo
                    {
                        FileName = executablePath,
                        Arguments = arguments,
                        UseShellExecute = false,
                        WorkingDirectory = Environment.CurrentDirectory
                    };

                    Process.Start(startInfo);
                    return true;
                }
            }
            catch (Exception ex)
            {
                trigger?.ReplyError("[RESTART] Erreur lors du lancement du nouveau processus : {0}", ex.Message);
            }

            return false;
        }

        private static string BuildArgumentString(IEnumerable<string> arguments)
        {
            return string.Join(" ", arguments.Select(QuoteArgument));
        }

        private static string QuoteArgument(string argument)
        {
            if (string.IsNullOrEmpty(argument))
            {
                return "\"\"";
            }

            if (argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }

            var escaped = argument
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");

            return $"\"{escaped}\"";
        }
    }
}
