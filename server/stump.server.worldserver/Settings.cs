
using System.Drawing;
using Stump.Core.Attributes;

namespace Stump.Server.WorldServer
{
    /// <summary>
    ///   Global settings defined by the config file
    /// </summary>
    public class Settings
    {
        [Variable(true)]
        public static string MOTD = "Bienvenue sur <b>Solofus</b> ! Amusez-vous bien !";

        [Variable(true)]
        public static bool EnableWorldServerBehaviorMonitor = false;

        [Variable(true)]
        public static string WorldServerBehaviorMonitorDirectory = @".workflow\behavior-feedback\live";

        [Variable(true)]
        public static int WorldServerBehaviorMonitorMaxReprosPerFight = 3;

        [Variable(true)]
        public static bool EnableAdventurerDecisionWorldLog = false;

        // Soft wall so a stuck planner cannot monopolize the fight thread.
        // Prefer a few seconds of correct play over a 150/750 ms Fossile fallback.
        // Hard CPU bound remains AdventurerTurnPlanner.MaximumSearchNodes.
        [Variable(true)]
        public static int AdventurerPlannerBudgetMilliseconds = 5000;

        // Game rules: hardcoded on purpose, not configurable.
        public static int BountyGlobalActiveContractLimit = 4;

        // SOLOFUS: sub-areas whose bounty boards dispatch world-scope destination
        // contracts (city militias) instead of the local zone pool.
        public static string BountyWorldScopeBoardSubAreaIds = "513,511";

        public static int BountyRefreshCostPerZoneLevel = 1000;

        public static bool BountyPassiveHarvestCraftProgress = true;

        private static string m_htmlMOTDColor = ColorTranslator.ToHtml(Color.OrangeRed);
        private static Color m_MOTDColor = Color.OrangeRed;

        [Variable(true)]
        public static string HtmlMOTDColor
        {
            get { return m_htmlMOTDColor; }
            set
            {
                m_htmlMOTDColor = value;
                m_MOTDColor = ColorTranslator.FromHtml(value);
            }
        }

        public static Color MOTDColor
        {
            get { return m_MOTDColor; }
            set
            {
                m_htmlMOTDColor = ColorTranslator.ToHtml(value);
                m_MOTDColor = value;
            }
        }
    }
}
