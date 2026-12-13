using System;
using System.Linq;
using System.Threading.Tasks;
using Stump.Core.Diagnostics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    // Tests share the LagMonitor singleton; xunit runs the tests of a single class sequentially,
    // and each test resets the state it depends on.
    public class LagMonitorTests
    {
        private static LagRecord MakeRecord(string source, long durationMs)
        {
            return new LagRecord
            {
                Source = source,
                Date = new DateTime(2026, 7, 27, 12, 0, 0),
                DurationMs = durationMs,
            };
        }

        private static void Reset(int maxRecords)
        {
            LagMonitor.MaxRecords = maxRecords;
            LagMonitor.Instance.Clear();
        }

        [Fact]
        public void Record_BoundsRingBuffer_ToMaxRecords()
        {
            Reset(5);

            for (long i = 1; i <= 8; i++)
                LagMonitor.Instance.Record(MakeRecord("src", i));

            var recent = LagMonitor.Instance.GetRecent(100);

            Assert.Equal(5, recent.Length);
            // Kept the 5 most recent, oldest first.
            Assert.Equal(new long[] { 4, 5, 6, 7, 8 }, recent.Select(x => x.DurationMs).ToArray());
        }

        [Fact]
        public void Record_TracksTotalAndWorst()
        {
            Reset(10);

            LagMonitor.Instance.Record(MakeRecord("a", 10));
            LagMonitor.Instance.Record(MakeRecord("b", 50));
            LagMonitor.Instance.Record(MakeRecord("c", 30));

            Assert.Equal(3, LagMonitor.Instance.TotalLags);
            Assert.Equal(50, LagMonitor.Instance.WorstMs);
        }

        [Fact]
        public void GetRecent_ReturnsMostRecentLast_AndRespectsCount()
        {
            Reset(10);

            LagMonitor.Instance.Record(MakeRecord("a", 10));
            LagMonitor.Instance.Record(MakeRecord("b", 20));
            LagMonitor.Instance.Record(MakeRecord("c", 30));

            var all = LagMonitor.Instance.GetRecent(10);
            Assert.Equal(new long[] { 10, 20, 30 }, all.Select(x => x.DurationMs).ToArray());

            var lastTwo = LagMonitor.Instance.GetRecent(2);
            Assert.Equal(new long[] { 20, 30 }, lastTwo.Select(x => x.DurationMs).ToArray());
        }

        [Fact]
        public void Clear_ResetsState()
        {
            Reset(10);

            LagMonitor.Instance.Record(MakeRecord("a", 100));
            LagMonitor.Instance.Clear();

            Assert.Equal(0, LagMonitor.Instance.TotalLags);
            Assert.Equal(0, LagMonitor.Instance.WorstMs);
            Assert.Empty(LagMonitor.Instance.GetRecent(10));
        }

        [Fact]
        public void Record_IsThreadSafe()
        {
            Reset(50);

            const int threads = 8;
            const int perThread = 100;

            Parallel.For(0, threads, t =>
            {
                for (int i = 0; i < perThread; i++)
                    LagMonitor.Instance.Record(MakeRecord("t" + t, i));
            });

            Assert.Equal(threads * perThread, LagMonitor.Instance.TotalLags);
            Assert.True(LagMonitor.Instance.GetRecent(1000).Length <= 50);
        }

        [Fact]
        public void GenerateReport_ContainsSourceAndDuration()
        {
            Reset(10);

            LagMonitor.Instance.Record(new LagRecord
            {
                Source = "Area 42",
                Date = new DateTime(2026, 7, 27, 12, 0, 0),
                DurationMs = 123,
                TopCauses = new[] { new LagCauseEntry("Some.Handler()", 80, false) },
            });

            var report = LagMonitor.Instance.GenerateReport(10);

            Assert.Contains("Area 42", report);
            Assert.Contains("123ms", report);
            Assert.Contains("Some.Handler()", report);
        }
    }
}
