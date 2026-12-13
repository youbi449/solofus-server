using Stump.Core.Attributes;

namespace Stump.Server.WorldServer.AI.Adventurers
{
    /// <summary>
    /// XML path: Stump/Server/WorldServer/AI/Adventurers/AdventurerAISettings
    /// </summary>
    public static class AdventurerAISettings
    {
        [Variable(true)]
        public static bool EnableDecisionLogging = false;

        [Variable(true)]
        public static string DecisionLogDirectory = "AIDecisionLogs";

        // Hard cap of recorded companion turns per fight file.
        [Variable(true)]
        public static int DecisionLogMaxTurnsPerFight = 1500;

        // Keeps the newest N fight files; older ones are deleted when a new fight starts.
        [Variable(true)]
        public static int DecisionLogRetentionFiles = 50;

        [Variable(true)]
        public static bool EnablePrepPlacement = true;
    }
}
