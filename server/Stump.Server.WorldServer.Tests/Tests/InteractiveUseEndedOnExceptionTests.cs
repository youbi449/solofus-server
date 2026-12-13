using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// Prod stuck after harvest: EndExecute threw MySqlException inside ShortcutBar.Save,
    /// InteractiveUsedCallback never reached ResetCurrentSkill / InteractiveUseEndedMessage,
    /// and the client stopped sending GameMapMovementRequestMessage.
    /// </summary>
    public sealed class InteractiveUseEndedOnExceptionTests
    {
        [Fact]
        public void InteractiveUsedCallback_ResetsSkillAndSendsEndedInFinally()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Maps/Map.cs");
            var method = ExtractMethod(source, "private void InteractiveUsedCallback", "public void Refresh(InteractiveObject");

            Assert.Contains("try", method);
            Assert.Contains("finally", method);

            var finallyBlock = Regex.Match(method, @"finally\s*\{(?<body>.*)\}", RegexOptions.Singleline);
            Assert.True(finallyBlock.Success, "InteractiveUsedCallback must use a finally block.");
            Assert.Contains("ResetCurrentSkill()", finallyBlock.Groups["body"].Value);
            Assert.Contains("OnInteractiveUseEnded(", finallyBlock.Groups["body"].Value);
        }

        [Fact]
        public void RebindUnavailableItemShortcut_DoesNotSaveOnCallerThread()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Shortcuts/ShortcutBar.cs");
            var method = ExtractMethod(source, "public void RebindUnavailableItemShortcut", "internal static DofusProtocol.Types.Shortcut[] CreateNetworkSnapshot");

            Assert.Contains("IOTaskPool.AddMessage", method);
            Assert.DoesNotContain("\n            Save();\n", method);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }

        private static string ExtractMethod(string source, string startMarker, params string[] endMarkers)
        {
            var start = source.IndexOf(startMarker, System.StringComparison.Ordinal);
            Assert.True(start >= 0, $"Missing method marker '{startMarker}'.");
            var endCandidates = endMarkers
                .Select(marker => source.IndexOf(marker, start + startMarker.Length, System.StringComparison.Ordinal))
                .Where(index => index > start)
                .ToArray();
            var end = endCandidates.Length == 0 ? -1 : endCandidates.Min();
            Assert.True(end > start, $"Missing end marker after '{startMarker}'.");
            return source.Substring(start, end - start);
        }
    }
}
