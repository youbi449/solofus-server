using NLog;
using NLog.Config;
using NLog.Targets;

namespace Stump.Core.IO
{
    public static class NLogHelper
    {
        public static string LogFormatConsole = "[${blockcenter:length=18:inner=${callsite:className=true:methodName=false:includeSourcePath=false:nonamespace=true}}](${threadid}) ${message}";
        public static string LogFormatFile = "[${level}] <${date:format=G}> ${message}";
        public static string LogFormatSessionFile = "[${level}] <${date:format=yyyy-MM-dd HH\\:mm\\:ss.fff}> [${logger}] ${message}${onexception:inner=${newline}${exception:format=tostring}}";

        /// <summary>
        ///   Directory where logs are stored
        /// </summary>
        /// <remarks>
        ///   Don't put a dot (.) at the begin
        /// </remarks>
        public static readonly string LogFilePath = "/logs/"; //  /logs/ = ./logs/

        public static readonly string ProjectLogFilePath = "/../../../logs/"; // from Run/Debug/WorldServer to project root

        /// <summary>
        ///   Defines the log profile.
        /// </summary>
        /// <param name = "activefileLog">if set to <c>true</c> logs by file are actived.</param>
        /// <param name = "activeconsoleLog">if set to <c>true</c> logs on the console are actived.</param>
        /// <param name = "sessionLogFileName">optional single log file reset on process startup.</param>
        public static void DefineLogProfile(bool activefileLog, bool activeconsoleLog, string sessionLogFileName = null)
        {
            var config = new LoggingConfiguration();

            var consoleTarget = new ColoredConsoleTarget {Layout = LogFormatConsole};
            FileTarget sessionFileTarget = null;

            if (!string.IsNullOrEmpty(sessionLogFileName))
            {
                sessionFileTarget = new FileTarget
                {
                    FileName = "${basedir}" + ProjectLogFilePath + sessionLogFileName,
                    Layout = LogFormatSessionFile,
                    DeleteOldFileOnStartup = true,
                    CreateDirs = true,
                    KeepFileOpen = false,
                    ConcurrentWrites = true
                };
            }

            var populationTarget = new FileTarget
            {
                FileName = "${basedir}" + LogFilePath + "population_${date:format=dd-MM-yyyy}" + ".txt",
                Layout = LogFormatFile
            };

            var areaPerformanceTarget = new FileTarget
            {
                FileName = "${basedir}" + LogFilePath + "area_performance_${date:format=dd-MM-yyyy}" + ".txt",
                Layout = LogFormatFile
            };

            var fileTarget = new FileTarget
            {
                FileName = "${basedir}" + LogFilePath + "log_${date:format=dd-MM-yyyy}" + ".txt",
                Layout = LogFormatFile
            };

            var fileErrorTarget = new FileTarget
            {
                FileName = "${basedir}" + LogFilePath +
                           "error_${date:format=dd-MM-yyyy}" + ".txt",
                Layout =
                    "-------------${level} at ${date:format=G}------------- ${newline} ${callsite} -> ${newline}\t${message} ${newline}-------------${level} at ${date:format=G}------------- ${newline}"
            };

            if (activefileLog)
            {
                config.AddTarget("file", fileTarget);
                config.AddTarget("fileErrors", fileErrorTarget);
                config.AddTarget("populationFile", populationTarget);
                config.AddTarget("areaPerformanceFile", areaPerformanceTarget);

                if (sessionFileTarget != null)
                    config.AddTarget("sessionFile", sessionFileTarget);
            }

            if (activeconsoleLog)
                config.AddTarget("console", consoleTarget);

#if DEBUG
            var level = LogLevel.Debug;
#else
            var level = LogLevel.Info;
#endif

            if (activeconsoleLog)
            {
                var rule = new LoggingRule("*", level, consoleTarget);
                config.LoggingRules.Add(rule);
            }

            if (activefileLog)
            {
                if (sessionFileTarget != null)
                {
                    var sessionRule = new LoggingRule("*", level, sessionFileTarget);
                    config.LoggingRules.Add(sessionRule);
                }

                var populationRule = new LoggingRule("Stump.Server.WorldServer.Game.Population*", level, populationTarget)
                {
                    Final = true
                };
                config.LoggingRules.Add(populationRule);

                var areaPerformanceRule = new LoggingRule("AreaPerformance", level, areaPerformanceTarget)
                {
                    Final = true
                };
                config.LoggingRules.Add(areaPerformanceRule);

                var rule = new LoggingRule("*", level, fileTarget);
                rule.DisableLoggingForLevel(LogLevel.Fatal);
                rule.DisableLoggingForLevel(LogLevel.Error);
                config.LoggingRules.Add(rule);

                var errorRule = new LoggingRule("*", LogLevel.Warn, fileErrorTarget);
                config.LoggingRules.Add(errorRule);
            }

            LogManager.Configuration = config;
        }

        /// <summary>
        ///   Enable the logging.
        /// </summary>
        public static void EnableLogging()
        {
            LogManager.EnableLogging();
        }

        /// <summary>
        ///   Disable the logging.
        /// </summary>
        public static void DisableLogging()
        {
            LogManager.DisableLogging();
        }
    }
}
