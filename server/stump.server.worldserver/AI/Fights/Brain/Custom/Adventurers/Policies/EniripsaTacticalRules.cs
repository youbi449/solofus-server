using System.Collections.Generic;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    internal static class EniripsaTacticalRules
    {
        // Air Alchi-Rhétorique payoff remains centered around the caster.
        public const int AirCasterHealRadius = 2;

        public const int StimulatingWordRadius = 2;
        public const int StimulatedState = 349;
        public const int IncurableState = 76;

        public static bool CanReceiveStimulation(FightActor ally)
        {
            return ally != null
                && ally.IsAlive()
                && !ally.IsSummoned()
                && !ally.HasState(StimulatedState)
                && !ally.HasState(IncurableState);
        }

        public static int CountStimulableAllies(IEnumerable<MapPoint> allyPositions, MapPoint center)
        {
            if (allyPositions == null || center == null)
                return 0;

            var count = 0;
            foreach (var position in allyPositions)
            {
                if (position != null && center.ManhattanDistanceTo(position) <= StimulatingWordRadius)
                    count++;
            }

            return count;
        }

        public static int GetFireZoneRadius(int spellId)
        {
            switch (spellId)
            {
                case 25858: // Mot Tapageur, X2
                    return 2;
                case 25860: // Mot Turbulent, X1
                    return 1;
                case 25862: // Mot Distrayant, X3
                    return 3;
                default:
                    return 0;
            }
        }

        public static double GetEnemyCenteredHealBonus(int spellId, int missingHpInZone)
        {
            if (GetFireZoneRadius(spellId) <= 0 || missingHpInZone <= 0)
                return 0d;

            return missingHpInZone * 1.5d;
        }

        public static double GetAirCasterHealBonus(double missingHpAroundCaster)
        {
            return missingHpAroundCaster > 0d ? missingHpAroundCaster * 1.5d + 28d : 0d;
        }

        public static int GetWaterHealRadius(int spellId)
        {
            switch (spellId)
            {
                case 25871: // Lamentations, C2
                case 25872: // Sanglots, heal around damaged target C2
                case 25875: // Cryothérapie payoff C2 on state loss
                    return 2;
                default:
                    return 0;
            }
        }

        public static void ResolveMovementBand(
            AdventurerElement dominantElement,
            out int preferredMin,
            out int preferredMax,
            out double allySpacingWeight)
        {
            // Air heals around the caster: stay nearer allies and a bit closer
            // to the fight so wounded allies remain in the C2 heal zone.
            // Water heals around the hit enemy: keep the classic support band.
            if (dominantElement == AdventurerElement.Air)
            {
                preferredMin = 2;
                preferredMax = 4;
                allySpacingWeight = 0d;
                return;
            }

            preferredMin = 3;
            preferredMax = 6;
            allySpacingWeight = dominantElement == AdventurerElement.Water ? 4d : 6d;
        }
    }
}
