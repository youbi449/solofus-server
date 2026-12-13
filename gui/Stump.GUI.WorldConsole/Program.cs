using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Stump.Server;
using Stump.Server.WorldServer;
using Stump.Server.WorldServer.Commands.Commands;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Npcs;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Inspection;

namespace Stump.GUI.WorldConsole
{
    static class Program
    {
        /// <summary>
        /// The launcher's working directory, captured before the config anchor
        /// moves it. Relative paths given on the command line (batch manifests,
        /// report names) must resolve against this original location, not
        /// against the anchored server directory.
        /// </summary>
        internal static string OriginalWorkingDirectory { get; private set; }

        static void Main(string[] args)
        {
            OriginalWorkingDirectory = Environment.CurrentDirectory;

            // The CLI commands (combat-runtime, inspect-spell, smoke tests) are
            // launched from arbitrary working directories — batch runners use
            // the repository root — while every server config path is relative
            // ("./world_config.xml"). Anchor the working directory to the
            // executable so a launcher's cwd can never break config resolution.
            try
            {
                var exeDirectory = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrWhiteSpace(exeDirectory) &&
                    File.Exists(Path.Combine(exeDirectory, "world_config.xml")))
                {
                    Environment.CurrentDirectory = exeDirectory;
                }
            }
            catch
            {
                // Keep the launcher cwd when anchoring is impossible; the
                // server will then fail with its usual missing-config error.
            }

            if (TryRunSimulateDecisionCli(args))
                return;

            if (TryRunAdventurerLabCli(args))
                return;

            if (TryRunSpell273AuditCli(args))
                return;

            if (TryRunSpellInspectCli(args))
                return;

            if (TryRunSpellSemanticCli(args))
                return;

            if (TryRunSpellContractCli(args))
                return;

            if (TryRunBountyGoalSmokeCli(args))
                return;

            var server = new WorldServer();
            if (!Debugger.IsAttached)
            {
                try
                {
                    server.Initialize();
                    server.Start();

                    GC.Collect();

                    while (true)
                    {
                        Thread.Sleep(5000);
                    }
                }
                catch (Exception e)
                {
                    server.HandleCrashException(e);
                }
                finally
                {
                    server.Shutdown();
                }
            }
            else
            {
                server.Initialize();
                server.Start();

                GC.Collect();

                while (true)
                {
                    Thread.Sleep(5000);
                }
            }
        }

        private static bool TryRunSimulateDecisionCli(string[] args)
        {
            return false;
        }

        private static bool TryRunAdventurerLabCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            var command = args[0];
            if (!command.Equals("inspect-adventurer", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("analyze-adventurer-run", StringComparison.OrdinalIgnoreCase))
                return false;

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();

            try
            {
                Console.SetOut(TextWriter.Null);

                server.Initialize();

                string json;
                if (command.Equals("inspect-adventurer", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length < 2)
                        throw new ArgumentException("Usage: Stump.GUI.WorldConsole.exe inspect-adventurer <breedId|breedName> --json");
                    json = AdventurerInspectionCli.RenderInspectJson(args[1]);
                }
                else
                {
                    if (args.Length < 2)
                        throw new ArgumentException("Usage: Stump.GUI.WorldConsole.exe analyze-adventurer-run <runJsonPath> --json");
                    json = AdventurerInspectionCli.RenderAnalyzeJson(args[1]);
                }

                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = 0;
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static bool TryRunSpell273AuditCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            if (!args[0].Equals("audit-spells-273", StringComparison.OrdinalIgnoreCase))
                return false;

            string idsFile = null;
            string dumpFile = null;
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i].Equals("--ids-file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    idsFile = args[++i];
                    continue;
                }

                if (args[i].Equals("--dump", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    dumpFile = args[++i];
                    continue;
                }
            }

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();
            try
            {
                Console.SetOut(TextWriter.Null);
                server.Initialize();
                var json = Spell273AuditCli.RenderJson(idsFile, dumpFile);
                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = 0;
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static bool TryRunSpellInspectCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            if (!args[0].Equals("inspect-spell", StringComparison.OrdinalIgnoreCase) &&
                !args[0].Equals("inspect-spell-artifact", StringComparison.OrdinalIgnoreCase))
                return false;

            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: Stump.GUI.WorldConsole.exe inspect-spell <spellId> [spellId...] [--live|--artifact [path]]");
                Environment.ExitCode = 2;
                return true;
            }

            var artifactMode = true;
            string artifactPath = null;
            var spellIdList = new System.Collections.Generic.List<int>();
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i].Equals("--live", StringComparison.OrdinalIgnoreCase) ||
                    args[i].Equals("--runtime", StringComparison.OrdinalIgnoreCase))
                {
                    artifactMode = false;
                    continue;
                }

                if (args[i].Equals("--artifact", StringComparison.OrdinalIgnoreCase) ||
                    args[i].Equals("--offline", StringComparison.OrdinalIgnoreCase))
                {
                    artifactMode = true;
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        int ignoredSpellId;
                        if (!int.TryParse(args[i + 1], out ignoredSpellId))
                        {
                            artifactPath = args[i + 1];
                            i++;
                        }
                    }

                    continue;
                }

                int spellId;
                if (!int.TryParse(args[i], out spellId))
                {
                    Console.Error.WriteLine("Invalid spell ID: '{0}'", args[i]);
                    Environment.ExitCode = 2;
                    return true;
                }

                spellIdList.Add(spellId);
            }

            if (spellIdList.Count == 0)
            {
                Console.Error.WriteLine("Usage: Stump.GUI.WorldConsole.exe inspect-spell <spellId> [spellId...] [--live|--artifact [path]]");
                Environment.ExitCode = 2;
                return true;
            }

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();

            try
            {
                Console.SetOut(TextWriter.Null);

                if (!artifactMode)
                    server.Initialize();

                var spellIds = spellIdList.ToArray();
                var json = artifactMode
                    ? (spellIds.Length == 1
                        ? ArtifactSpellInspectionCli.RenderJson(spellIds[0], artifactPath)
                        : ArtifactSpellInspectionCli.RenderJson(spellIds, artifactPath))
                    : (spellIds.Length == 1
                        ? SpellInspectionCli.RenderJson(spellIds[0])
                        : SpellInspectionCli.RenderJson(spellIds));

                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = 0;
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static bool TryRunSpellSemanticCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            if (!args[0].Equals("inspect-semantic", StringComparison.OrdinalIgnoreCase))
                return false;

            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: Stump.GUI.WorldConsole.exe inspect-semantic <spellId>");
                Environment.ExitCode = 2;
                return true;
            }

            int spellId;
            if (!int.TryParse(args[1], out spellId))
            {
                Console.Error.WriteLine("Invalid spell ID: '{0}'", args[1]);
                Environment.ExitCode = 2;
                return true;
            }

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();

            try
            {
                Console.SetOut(TextWriter.Null);

                server.Initialize();

                var json = SpellSemanticCli.RenderJson(spellId);

                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = 0;
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static bool TryRunSpellContractCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            var command = args[0];
            if (!command.Equals("export-adventurer-spell-contracts", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-contracts", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-mechanics", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-probe-plan", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-probe-coverage", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-spell-understanding", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-rotation-coverage", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("export-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("probe-adventurer-spell", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("understand-adventurer-spell", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("audit-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("audit-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("audit-adventurer-spell-contracts", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("diff-client-server-spells", StringComparison.OrdinalIgnoreCase))
                return false;

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();

            try
            {
                Console.SetOut(TextWriter.Null);
                server.Initialize();

                string json;
                if (command.Equals("export-adventurer-spell-contracts", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportInventory(args.Length > 1 ? args[1] : null);
                else if (command.Equals("export-adventurer-contracts", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportContracts(args.Length > 1 ? args[1] : null);
                else if (command.Equals("export-adventurer-mechanics", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportMechanicGraphs(
                        args.Length > 1 ? args[1] : null,
                        args.Length > 2 ? args[2] : null);
                else if (command.Equals("export-adventurer-probe-plan", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportProbePlan(
                        args.Length > 1 ? args[1] : null,
                        args.Length > 2 ? args[2] : null);
                else if (command.Equals("export-adventurer-probe-coverage", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportProbeCoverage(args.Length > 1 ? args[1] : null);
                else if (command.Equals("export-adventurer-spell-understanding", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportUnderstanding(args.Length > 1 ? args[1] : null);
                else if (command.Equals("export-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportBehaviorCriticalSurface(
                        args.Length > 1 ? args[1] : null,
                        args.Length > 2 ? args[2] : null);
                else if (command.Equals("export-adventurer-rotation-coverage", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportRotationCoverage(args.Length > 1 ? args[1] : null);
                else if (command.Equals("export-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportTacticalOverlays(args.Length > 1 ? args[1] : null);
                else if (command.Equals("diff-client-server-spells", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ExportClientServerDiff(
                        args.Length > 1 ? args[1] : null,
                        args.Length > 2 ? args[2] : null);
                else if (command.Equals("probe-adventurer-spell", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.ProbeAdventurerSpell(
                        args.Length > 1 ? args[1] : null,
                        args.Length > 2 ? args[2] : null);
                else if (command.Equals("understand-adventurer-spell", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.InspectSpellUnderstanding(args.Length > 1 ? args[1] : null);
                else if (command.Equals("audit-adventurer-tactical-overlays", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.AuditTacticalOverlays();
                else if (command.Equals("audit-adventurer-behavior-critical-surface", StringComparison.OrdinalIgnoreCase))
                    json = AdventurerSpellContractCli.AuditBehaviorCriticalSurface();
                else
                    json = AdventurerSpellContractCli.AuditInventory();

                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = IsTopLevelFailStatus(json) ? 1 : 0;
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static bool IsTopLevelFailStatus(string json)
        {
            var status = ReadFirstJsonStringProperty(json, "status");
            return status != null
                && (status.Equals("fail", StringComparison.OrdinalIgnoreCase)
                    || status.Equals("blocked", StringComparison.OrdinalIgnoreCase));
        }

        private static string ReadFirstJsonStringProperty(string json, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(propertyName))
                return null;

            var token = "\"" + propertyName + "\"";
            var index = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return null;

            var colon = json.IndexOf(':', index + token.Length);
            if (colon < 0)
                return null;

            var valueStart = json.IndexOf('"', colon + 1);
            if (valueStart < 0)
                return null;

            var valueEnd = json.IndexOf('"', valueStart + 1);
            return valueEnd > valueStart
                ? json.Substring(valueStart + 1, valueEnd - valueStart - 1)
                : null;
        }

        private static bool TryRunBountyGoalSmokeCli(string[] args)
        {
            if (args == null || args.Length == 0)
                return false;

            var command = args[0];
            if (!command.Equals("bounty-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-campaign-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("craft-supply-audit", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-recruiters-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-world-boards-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-achievements-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-achievement-client-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-achievement-detail-benchmark", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("achievement-detail-benchmark", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("bounty-reputation-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("menu-benchmark", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("menu-packet-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("population-smoke", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("combat-runtime", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("combat-runtime-batch", StringComparison.OrdinalIgnoreCase) &&
                !command.Equals("roublard-church-smoke", StringComparison.OrdinalIgnoreCase))
                return false;

            TextWriter originalOut = Console.Out;
            var server = new WorldServer();
            var runtimePopulationSmoke = command.Equals("population-smoke", StringComparison.OrdinalIgnoreCase) &&
                                         HasOption(args, "--runtime");

            try
            {
                Console.SetOut(TextWriter.Null);

                server.Initialize();
                if (runtimePopulationSmoke)
                    StartRuntimeSmokeTasks(server);

                string json;
                if (command.Equals("bounty-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderBountySmokeJson(ReadStringOption(args, "--zones", null));
                }
                else if (command.Equals("craft-supply-audit", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderCraftSupplyAuditJson();
                }
                else if (command.Equals("bounty-campaign-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderCampaignSmokeJson();
                }
                else if (command.Equals("bounty-recruiters-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderRecruitersJson();
                }
                else if (command.Equals("bounty-world-boards-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderWorldBoardsSmokeJson();
                }
                else if (command.Equals("bounty-achievements-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderAchievementsJson();
                }
                else if (command.Equals("bounty-achievement-client-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderAchievementClientSmokeJson();
                }
                else if (command.Equals("bounty-achievement-detail-benchmark", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderAchievementDetailBenchmarkJson(ReadIntOption(args, "--iterations", 30));
                }
                else if (command.Equals("achievement-detail-benchmark", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderAllAchievementDetailBenchmarkJson(ReadIntOption(args, "--iterations", 30));
                }
                else if (command.Equals("bounty-reputation-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    json = BountyGoalSmokeCli.RenderReputationSmokeJson();
                }
                else
                {
                    if (command.Equals("menu-benchmark", StringComparison.OrdinalIgnoreCase))
                    {
                        json = BountyGoalSmokeCli.RenderMenuBenchmarkJson(ReadIntOption(args, "--iterations", 30));
                    }
                    else if (command.Equals("menu-packet-smoke", StringComparison.OrdinalIgnoreCase))
                    {
                        json = BountyGoalSmokeCli.RenderMenuPacketSmokeJson(ReadStringOption(args, "--zone", "calanques-astrub"));
                    }
                    else if (command.Equals("population-smoke", StringComparison.OrdinalIgnoreCase))
                    {
                        json = HasOption(args, "--runtime")
                            ? BountyGoalSmokeCli.RenderPopulationRuntimeSmokeJson(ReadIntOption(args, "--wait-seconds", 75))
                            : BountyGoalSmokeCli.RenderPopulationSmokeJson(ReadIntOption(args, "--require-ambient-fights", 3));
                    }
                    else if (command.Equals("combat-runtime", StringComparison.OrdinalIgnoreCase))
                    {
                        json = CombatRuntimeCli.RenderJson(args);
                    }
                    else if (command.Equals("combat-runtime-batch", StringComparison.OrdinalIgnoreCase))
                    {
                        var manifestPath = ReadStringOption(args, "--manifest", null);
                        // The batch manifest is given relative to the
                        // launcher's cwd, but the config anchor below moved
                        // the process cwd to the server directory. Resolve
                        // the manifest against the original cwd first.
                        if (!string.IsNullOrWhiteSpace(manifestPath)
                            && !Path.IsPathRooted(manifestPath)
                            && !File.Exists(manifestPath)
                            && OriginalWorkingDirectory != null)
                        {
                            var originalPath = Path.Combine(OriginalWorkingDirectory, manifestPath);
                            if (File.Exists(originalPath))
                                manifestPath = originalPath;
                        }

                        json = CombatRuntimeCli.RenderBatchJson(manifestPath);
                    }
                    else if (command.Equals("roublard-church-smoke", StringComparison.OrdinalIgnoreCase))
                    {
                        json = RoublardChurchSmokeCli.RenderJson();
                    }
                    else
                    {
                        throw new ArgumentException("Unsupported combat runtime command: " + command);
                    }
                }

                Console.SetOut(originalOut);
                Console.WriteLine(json);
                Environment.ExitCode = 0;
                if (runtimePopulationSmoke || command.Equals("roublard-church-smoke", StringComparison.OrdinalIgnoreCase))
                {
                    var passed = json.IndexOf("\"verdict\": \"pass\"", StringComparison.OrdinalIgnoreCase) >= 0;
                    Environment.ExitCode = passed ? 0 : 1;
                    Environment.Exit(Environment.ExitCode);
                }
            }
            catch (Exception e)
            {
                Console.SetOut(originalOut);
                Console.Error.WriteLine(e);
                Environment.ExitCode = 1;
            }

            return true;
        }

        private static void StartRuntimeSmokeTasks(WorldServer server)
        {
            var method = server.GetType().GetMethod("StartRuntimeSmokeTasks");
            if (method == null)
                throw new InvalidOperationException("The WorldServer runtime smoke task hook is unavailable.");

            method.Invoke(server, null);
        }

        private static int ReadIntOption(string[] args, string name, int defaultValue)
        {
            if (args == null || args.Length == 0)
                return defaultValue;

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (!args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    continue;

                int value;
                if (int.TryParse(args[i + 1], out value) && value > 0)
                    return value;
            }

            return defaultValue;
        }

        private static string ReadStringOption(string[] args, string name, string defaultValue)
        {
            if (args == null || args.Length == 0)
                return defaultValue;

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }

            return defaultValue;
        }

        private static bool HasOption(string[] args, string name)
        {
            if (args == null)
                return false;

            foreach (var argument in args)
            {
                if (argument.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
