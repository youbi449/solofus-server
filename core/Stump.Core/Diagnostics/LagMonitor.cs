using System;
using System.Text;
using System.Threading;
using Stump.Core.Attributes;
using Stump.Core.Reflection;

namespace Stump.Core.Diagnostics
{
    /// <summary>
    ///   Snapshot of a single lagging update tick.
    /// </summary>
    public sealed class LagRecord
    {
        public string Source;
        public DateTime Date;
        public long DurationMs;
        public long MessageProcessMs;
        public long TimerProcessMs;
        public int MessageCount;
        public int TimerCount;
        public LagCauseEntry[] TopCauses = new LagCauseEntry[0];

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendFormat("[{0:HH:mm:ss}] {1} lagged {2}ms (msg {3}ms x{4}, timers {5}ms x{6})",
                            Date, Source, DurationMs, MessageProcessMs, MessageCount, TimerProcessMs, TimerCount);

            if (TopCauses != null)
            {
                foreach (var cause in TopCauses)
                    sb.AppendFormat("\n    - {0}", cause);
            }

            return sb.ToString();
        }
    }

    /// <summary>
    ///   Always-on, lightweight lag monitor. Task pools (<c>SelfRunningTaskPool</c>) and map zones
    ///   (<c>Area</c>) report ticks that exceed <see cref="ThresholdMs" />; recent events are kept in a
    ///   bounded ring buffer, queryable in game via the "bench lag" command.
    ///   The hot path only performs cheap integer work; allocations happen solely when a lag is recorded.
    /// </summary>
    public sealed class LagMonitor : Singleton<LagMonitor>
    {
        /// <summary>Enables/disables the monitor at runtime.</summary>
        [Variable(true)]
        public static bool Enable = true;

        /// <summary>A tick is reported as a lag when its duration exceeds this threshold (ms).</summary>
        [Variable(true)]
        public static int ThresholdMs = 60;

        /// <summary>Maximum number of lag records kept in memory.</summary>
        [Variable(true)]
        public static int MaxRecords = 100;

        /// <summary>Number of slowest messages/timers captured per lag record.</summary>
        [Variable(true)]
        public static int TopCausesPerRecord = 5;

        private readonly object m_sync = new object();
        private LagRecord[] m_buffer = new LagRecord[Math.Max(1, MaxRecords)];
        private int m_count;
        private int m_head;

        private long m_totalLags;
        private long m_worstMs;

        private LagMonitor()
        {
        }

        public long TotalLags
        {
            get { return Interlocked.Read(ref m_totalLags); }
        }

        public long WorstMs
        {
            get { return Interlocked.Read(ref m_worstMs); }
        }

        /// <summary>Records a lag. Thread-safe; only called on lagging ticks (rare), so the lock is cheap.</summary>
        public void Record(LagRecord record)
        {
            if (record == null)
                return;

            Interlocked.Increment(ref m_totalLags);

            // Interlocked max.
            long worst;
            do
            {
                worst = m_worstMs;
                if (record.DurationMs <= worst)
                    break;
            }
            while (Interlocked.CompareExchange(ref m_worstMs, record.DurationMs, worst) != worst);

            lock (m_sync)
            {
                // Honor a runtime change of MaxRecords.
                if (m_buffer.Length != Math.Max(1, MaxRecords))
                    ResizeBuffer();

                m_buffer[m_head] = record;
                m_head = (m_head + 1) % m_buffer.Length;

                if (m_count < m_buffer.Length)
                    m_count++;
            }
        }

        /// <summary>Returns up to <paramref name="count" /> most recent records, most recent last.</summary>
        public LagRecord[] GetRecent(int count)
        {
            lock (m_sync)
            {
                var all = Snapshot(m_count);

                if (count <= 0 || count >= all.Length)
                    return all;

                var result = new LagRecord[count];
                Array.Copy(all, all.Length - count, result, 0, count);
                return result;
            }
        }

        public void Clear()
        {
            lock (m_sync)
            {
                m_buffer = new LagRecord[Math.Max(1, MaxRecords)];
                m_head = 0;
                m_count = 0;
            }

            Interlocked.Exchange(ref m_totalLags, 0);
            Interlocked.Exchange(ref m_worstMs, 0);
        }

        public string GenerateReport(int count)
        {
            var sb = new StringBuilder();
            sb.AppendFormat("Lag monitor: {0}, threshold {1}ms, total lags {2}, worst {3}ms",
                            Enable ? "enabled" : "disabled", ThresholdMs, TotalLags, WorstMs);

            var recent = GetRecent(count);
            if (recent.Length == 0)
            {
                sb.Append("\nNo lag recorded.");
                return sb.ToString();
            }

            sb.AppendFormat("\nLast {0} lag(s) (most recent last):", recent.Length);

            foreach (var record in recent)
                sb.AppendFormat("\n{0}", record);

            return sb.ToString();
        }

        /// <summary>Caller must hold <see cref="m_sync" />. Returns up to <paramref name="max" /> records, oldest first.</summary>
        private LagRecord[] Snapshot(int max)
        {
            var take = Math.Min(max, m_count);
            var result = new LagRecord[take];

            for (var i = 0; i < take; i++)
            {
                var idx = (m_head - m_count + i + m_buffer.Length * 2) % m_buffer.Length;
                result[i] = m_buffer[idx];
            }

            return result;
        }

        /// <summary>Caller must hold <see cref="m_sync" />. Rebuilds the ring buffer after a MaxRecords change.</summary>
        private void ResizeBuffer()
        {
            var previous = Snapshot(m_count);
            var newLength = Math.Max(1, MaxRecords);

            m_buffer = new LagRecord[newLength];
            m_head = 0;
            m_count = 0;

            var keep = Math.Min(previous.Length, newLength);
            for (var i = 0; i < keep; i++)
            {
                m_buffer[i] = previous[previous.Length - keep + i];
                m_count++;
            }

            m_head = m_count % newLength;
        }
    }
}
