using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerFightTraceRecorderTests
    {
        [Fact]
        public void BuildFileName_IsDeterministicAndJsonl()
        {
            var uniqueId = new Guid("0123456789abcdef0123456789abcdef");
            var utc = new DateTime(2026, 9, 5, 12, 34, 56, DateTimeKind.Utc);

            var name = AdventurerFightTraceRecorder.BuildFileName(42, uniqueId, utc);

            Assert.Equal("fight-42-01234567-20260905-123456.jsonl", name);
        }

        [Fact]
        public void BuildFileName_HandlesEmptyUniqueId()
        {
            var name = AdventurerFightTraceRecorder.BuildFileName(7, Guid.Empty, DateTime.UtcNow);

            Assert.StartsWith("fight-7-no-uid-", name);
            Assert.EndsWith(".jsonl", name);
        }

        [Fact]
        public void ResolveDecisionLogRoot_MakesRelativePathsAbsolute()
        {
            var previous = Stump.Server.WorldServer.AI.Adventurers.AdventurerAISettings.DecisionLogDirectory;
            try
            {
                Stump.Server.WorldServer.AI.Adventurers.AdventurerAISettings.DecisionLogDirectory = @"some\relative\dir";
                var root = AdventurerFightTraceRecorder.ResolveDecisionLogRoot();

                Assert.True(Path.IsPathRooted(root));
            }
            finally
            {
                Stump.Server.WorldServer.AI.Adventurers.AdventurerAISettings.DecisionLogDirectory = previous;
            }
        }

        [Fact]
        public void PruneFightTraceFiles_KeepsNewestFilesOnly()
        {
            var directory = Path.Combine(Path.GetTempPath(), "adventurer-trace-prune-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var paths = new List<string>();
                for (var index = 0; index < 5; index++)
                {
                    var path = Path.Combine(directory, string.Format("fight-{0}-uid-2026090{1}-00000{1}.jsonl", index, index));
                    File.WriteAllText(path, "{}");
                    File.SetLastWriteTimeUtc(path, new DateTime(2026, 9, 1, 0, index, 0, DateTimeKind.Utc));
                    paths.Add(path);
                }

                var deleted = AdventurerFightTraceRecorder.PruneFightTraceFiles(directory, 2);

                Assert.Equal(3, deleted);
                Assert.Equal(2, Directory.GetFiles(directory, "fight-*.jsonl").Length);
                Assert.True(File.Exists(paths[4]));
                Assert.True(File.Exists(paths[3]));
                Assert.False(File.Exists(paths[0]));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void PruneFightTraceFiles_IgnoresUnknownFilesAndMissingDirectory()
        {
            Assert.Equal(0, AdventurerFightTraceRecorder.PruneFightTraceFiles(
                Path.Combine(Path.GetTempPath(), "adventurer-trace-missing-" + Guid.NewGuid().ToString("N")), 5));
        }

        [Fact]
        public void TurnRecord_SerializesDecisionEvidenceAsOneJsonLine()
        {
            var trace = new AdventurerDecisionTrace("Ecaflip", AdventurerElement.Air);
            trace.CastSucceeded(8322, "Cubitus", "enemy#12", "damage");
            trace.Move(395, "reposition", safe: true);
            trace.RecordSpellRejections(new AdventurerCandidate[0]);

            var record = new TurnRecord
            {
                Utc = new DateTime(2026, 9, 5, 12, 0, 0, DateTimeKind.Utc),
                FightId = 11,
                MapId = 177475586,
                Round = 3,
                Breed = "Ecaflip",
                Element = trace.Element.ToString(),
                Status = "ai_completed",
                ApSpent = 6,
                MpSpent = 3,
                Moves = 1,
                Trace = trace.Entries.ToList(),
                Markers = Enum
                    .GetValues(typeof(AdventurerDecisionMarker))
                    .Cast<AdventurerDecisionMarker>()
                    .Where(trace.HasMarker)
                    .Select(marker => marker.ToString())
                    .ToList(),
                Casts =
                {
                    new CastRecord
                    {
                        Order = 0,
                        SpellId = 8322,
                        SpellName = "Cubitus",
                        TargetId = 12,
                        TargetCell = 300,
                        ApSpent = 4,
                        DamageDone = 45,
                        Completed = true
                    }
                },
                Start = new List<FighterSnapshot>
                {
                    new FighterSnapshot { Id = 12, Type = "CompanionActor", Name = "comp", Alive = true, Cell = 395, Hp = 800, MaxHp = 900 }
                }
            };

            var json = JsonConvert.SerializeObject(record, Formatting.None);

            Assert.DoesNotContain("\n", json);
            Assert.Contains("\"Type\":\"turn\"", json, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"breed\":\"Ecaflip\"", json, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Cubitus", json);
            Assert.Contains("EndTurn: moved cell=395", json);
            Assert.Contains("\"Markers\"", json);
            Assert.Contains("EndTurnMove", json);
            Assert.Contains("395", json);
        }
    }
}
