using System;
using System.Collections.Generic;

namespace Stump.Server.BaseServer.Alerts
{
    public static class DiscordOpsAlertThrottle
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, DateTime> LastSentUtc = new Dictionary<string, DateTime>();

        public static bool ShouldNotify(string key, TimeSpan window, DateTime utcNow)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            lock (Sync)
            {
                DateTime lastSent;
                if (LastSentUtc.TryGetValue(key, out lastSent) && utcNow - lastSent < window)
                    return false;

                LastSentUtc[key] = utcNow;
                return true;
            }
        }

        internal static void ResetForTests()
        {
            lock (Sync)
                LastSentUtc.Clear();
        }
    }
}
