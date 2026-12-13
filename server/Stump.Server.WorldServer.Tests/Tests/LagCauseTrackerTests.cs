using System.Linq;
using Stump.Core.Diagnostics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class LagCauseTrackerTests
    {
        private sealed class ToStringCounter
        {
            public int Count;

            public override string ToString()
            {
                Count++;
                return "obj";
            }
        }

        [Fact]
        public void Consider_KeepsTopK_SortedDescending()
        {
            var tracker = new LagCauseTracker(3);

            tracker.Consider("m1", 5, false);
            tracker.Consider("m2", 1, false);
            tracker.Consider("m3", 9, false);
            tracker.Consider("m4", 3, false);
            tracker.Consider("m5", 7, true);

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Equal(3, record.TopCauses.Length);
            Assert.Equal(new[] { 9d, 7d, 5d }, record.TopCauses.Select(x => x.ElapsedMs).ToArray());
            Assert.Equal("m3", record.TopCauses[0].Name);
            Assert.True(record.TopCauses[1].IsTimer);
            Assert.False(record.TopCauses[0].IsTimer);
        }

        [Fact]
        public void Consider_EvictsSmallest_WhenFull()
        {
            var tracker = new LagCauseTracker(2);

            tracker.Consider("a", 10, false);
            tracker.Consider("b", 20, false);
            tracker.Consider("c", 15, false); // evicts "a" (10)

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Equal(new[] { 20d, 15d }, record.TopCauses.Select(x => x.ElapsedMs).ToArray());
            Assert.Equal(new[] { "b", "c" }, record.TopCauses.Select(x => x.Name).ToArray());
        }

        [Fact]
        public void Consider_IgnoresSmaller_WhenFull()
        {
            var tracker = new LagCauseTracker(2);

            tracker.Consider("a", 10, false);
            tracker.Consider("b", 20, false);
            tracker.Consider("c", 5, false); // smaller than everything -> ignored

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Equal(new[] { 20d, 10d }, record.TopCauses.Select(x => x.ElapsedMs).ToArray());
        }

        [Fact]
        public void Consider_NullSource_IsIgnored()
        {
            var tracker = new LagCauseTracker(3);

            tracker.Consider(null, 999, false);

            Assert.Equal(0, tracker.Count);
        }

        [Fact]
        public void Reset_ClearsState()
        {
            var tracker = new LagCauseTracker(3);

            tracker.Consider("a", 10, false);
            tracker.Consider("b", 20, false);
            tracker.Reset();

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Equal(0, tracker.Count);
            Assert.Empty(record.TopCauses);
        }

        [Fact]
        public void CopyTo_DefersToString_UntilLagTick()
        {
            var tracker = new LagCauseTracker(2);
            var a = new ToStringCounter();
            var b = new ToStringCounter();
            var c = new ToStringCounter();

            tracker.Consider(a, 1, false);
            tracker.Consider(b, 2, false);
            tracker.Consider(c, 3, false); // evicts a

            // No reflection/string-building happens on the hot path.
            Assert.Equal(0, a.Count + b.Count + c.Count);

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Equal(2, record.TopCauses.Length);
            Assert.Equal(0, a.Count); // evicted -> never resolved
            Assert.Equal(1, b.Count);
            Assert.Equal(1, c.Count);
        }

        [Fact]
        public void CopyTo_UnresolvableToString_DoesNotThrow()
        {
            var tracker = new LagCauseTracker(2);
            tracker.Consider(new ThrowingToString(), 42, true);

            var record = new LagRecord();
            tracker.CopyTo(record);

            Assert.Single(record.TopCauses);
            Assert.StartsWith("<unresolvable:", record.TopCauses[0].Name);
        }

        private sealed class ThrowingToString
        {
            public override string ToString()
            {
                throw new System.InvalidOperationException("boom");
            }
        }
    }
}
