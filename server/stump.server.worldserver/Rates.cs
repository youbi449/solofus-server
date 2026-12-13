using System;

namespace Stump.Server.WorldServer
{
    [Serializable]
    public static class Rates
    {
        /// <summary>
        /// Life regen rate (default 2 => 2hp/seconds.)
        /// </summary>
        // Game rules: hardcoded on purpose, not configurable.
        public static float RegenRate = 1;

        public static float XpRate = 1;

        public static float KamasRate = 1;

        public static float DropsRate = 1;

        public static float JobXpRate = 1;
    }
}