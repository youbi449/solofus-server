using System;

namespace Stump.Core.Diagnostics
{
    /// <summary>
    ///   A single captured cause of a lag: the slowest message or timer of a tick.
    /// </summary>
    public struct LagCauseEntry
    {
        public string Name;
        public double ElapsedMs;
        public bool IsTimer;

        public LagCauseEntry(string name, double elapsedMs, bool isTimer)
        {
            Name = name;
            ElapsedMs = elapsedMs;
            IsTimer = isTimer;
        }

        public override string ToString()
        {
            return string.Format("{0} - {1:F1}ms{2}", Name, ElapsedMs, IsTimer ? " (timer)" : string.Empty);
        }
    }

    /// <summary>
    ///   Reusable per-tick tracker that keeps the top-K slowest messages/timers of an update tick.
    ///   The hot path (<see cref="Consider" />) is allocation-free and reflection-free: it stores object
    ///   references and only resolves their name (ToString) inside <see cref="CopyTo" />, which runs
    ///   exclusively on a lagging tick.
    ///   Not thread-safe: each owner (task pool / area) keeps its own instance and uses it only from
    ///   its single update thread.
    /// </summary>
    public sealed class LagCauseTracker
    {
        private readonly double[] m_elapsedMs;
        private readonly bool[] m_isTimer;
        private readonly object[] m_sources;
        private int m_count;

        public LagCauseTracker(int capacity)
        {
            if (capacity < 1)
                capacity = 1;

            m_sources = new object[capacity];
            m_elapsedMs = new double[capacity];
            m_isTimer = new bool[capacity];
        }

        public int Capacity
        {
            get { return m_sources.Length; }
        }

        public int Count
        {
            get { return m_count; }
        }

        /// <summary>
        ///   Resets the tracker for a new tick. References are intentionally not nulled: only the first
        ///   <see cref="Count" /> entries are ever read, and they are overwritten on the next tick, so a
        ///   referenced object lives at most one update tick (~50ms).
        /// </summary>
        public void Reset()
        {
            m_count = 0;
        }

        /// <summary>
        ///   Considers a candidate, keeping the top-K slowest sorted by descending elapsed time.
        ///   Allocation-free and reflection-free.
        /// </summary>
        public void Consider(object source, double elapsedMs, bool isTimer)
        {
            if (source == null)
                return;

            var capacity = m_sources.Length;

            // Insertion slot that keeps the array sorted descending.
            var index = m_count;
            for (var i = 0; i < m_count; i++)
            {
                if (elapsedMs > m_elapsedMs[i])
                {
                    index = i;
                    break;
                }
            }

            // Smaller than everything kept and the buffer is full -> ignore.
            if (index >= capacity)
                return;

            var last = m_count < capacity ? m_count : capacity - 1;

            // Shift entries after the insertion point down by one, dropping the smallest when full.
            for (var i = last; i > index; i--)
            {
                m_sources[i] = m_sources[i - 1];
                m_elapsedMs[i] = m_elapsedMs[i - 1];
                m_isTimer[i] = m_isTimer[i - 1];
            }

            m_sources[index] = source;
            m_elapsedMs[index] = elapsedMs;
            m_isTimer[index] = isTimer;

            if (m_count < capacity)
                m_count++;
        }

        /// <summary>
        ///   Materializes the survivors into <paramref name="record" />, resolving each name via ToString().
        ///   This is the only place string-building/reflection happens, and it runs only on a lag tick.
        /// </summary>
        public void CopyTo(LagRecord record)
        {
            var causes = new LagCauseEntry[m_count];

            for (var i = 0; i < m_count; i++)
            {
                string name;
                try
                {
                    name = m_sources[i] != null ? m_sources[i].ToString() : "<null>";
                }
                catch (Exception ex)
                {
                    name = "<unresolvable: " + ex.GetType().Name + ">";
                }

                causes[i] = new LagCauseEntry(name, m_elapsedMs[i], m_isTimer[i]);
            }

            record.TopCauses = causes;
        }
    }
}
