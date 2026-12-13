using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Actors.Stats
{
    /// <summary>
    /// Handles automatic characteristic point allocation for companions
    /// following official Dofus cost scaling rules
    /// </summary>
    public static class CharacteristicAllocator
    {
        private static bool IsVerboseLoggingEnabled()
        {
            if (string.Equals(Environment.GetEnvironmentVariable("SOLOFUS_VERBOSE_CHARACTER_ALLOCATOR"), "1", StringComparison.OrdinalIgnoreCase))
                return true;

            return !string.Equals(Environment.GetEnvironmentVariable("SOLOFUS_WORLD_SERVER_TEST_PROFILE"), "1", StringComparison.OrdinalIgnoreCase);
        }

        private static void Log(string message)
        {
            if (IsVerboseLoggingEnabled())
                Console.WriteLine(message);
        }

        /// <summary>
        /// Official Dofus characteristic upgrade cost scaling:
        /// 0-100: 1 point per upgrade
        /// 101-200: 2 points per upgrade  
        /// 201-300: 3 points per upgrade
        /// 301-400: 4 points per upgrade
        /// 401-500: 5 points per upgrade
        /// </summary>
        public static int GetUpgradeCost(int currentValue)
        {
            if (currentValue < 100) return 1;
            if (currentValue < 200) return 2;
            if (currentValue < 300) return 3;
            if (currentValue < 400) return 4;
            if (currentValue < 500) return 5;
            return 6; // Beyond 500, cost continues to increase
        }

        /// <summary>
        /// Calculates total cost to upgrade a characteristic from current value by specified amount
        /// </summary>
        public static int GetTotalUpgradeCost(int currentValue, int pointsToAdd)
        {
            int totalCost = 0;
            int tempValue = currentValue;

            for (int i = 0; i < pointsToAdd; i++)
            {
                totalCost += GetUpgradeCost(tempValue);
                tempValue++;
            }

            return totalCost;
        }

        /// <summary>
        /// Allocates as many points as possible to a characteristic within budget
        /// Returns the number of characteristic points actually allocated
        /// </summary>
        public static int AllocateMaxPoints(ref int characteristicValue, ref int remainingPoints, double targetRatio, int totalPointsToAllocate)
        {
            int targetPoints = (int)Math.Round(totalPointsToAllocate * targetRatio);
            int allocatedPoints = 0;
            int currentValue = characteristicValue;

            // Try to allocate up to target points, respecting cost scaling
            for (int i = 0; i < targetPoints && remainingPoints > 0; i++)
            {
                int cost = GetUpgradeCost(currentValue);
                if (remainingPoints >= cost)
                {
                    remainingPoints -= cost;
                    currentValue++;
                    allocatedPoints++;
                }
                else
                {
                    break; // Not enough points for next upgrade
                }
            }

            characteristicValue = currentValue;
            return allocatedPoints;
        }

        /// <summary>
        /// Distributes characteristic points according to allocation config
        /// </summary>
        public static void AllocatePoints(StatsFields stats, CharacteristicAllocationConfig config, int totalPoints)
        {
            if (config == null || !config.IsValid() || totalPoints <= 0)
                return;

            Log($"[CharacteristicAllocator] Starting allocation of {totalPoints} points");
            Log($"[CharacteristicAllocator] Config allocations:");
            foreach (var kvp in config.Allocation)
            {
                Log($"  {kvp.Key}: {kvp.Value:P1}");
            }

            // Calculate target points for each characteristic
            var targetPoints = new Dictionary<PlayerFields, int>();
            var actualAllocated = new Dictionary<PlayerFields, int>();
            
            foreach (var kvp in config.Allocation)
            {
                var field = kvp.Key;
                var percentage = kvp.Value;
                var target = (int)Math.Round(totalPoints * percentage);
                targetPoints[field] = target;
                actualAllocated[field] = 0;
                
                Log($"[CharacteristicAllocator] Target for {field}: {target} points ({percentage:P1})");
            }

            int remainingPoints = totalPoints;

            // Use a round-robin approach to distribute points fairly
            var characteristicsList = targetPoints.Keys.ToList();
            int currentCharIndex = 0;
            
            while (remainingPoints > 0 && characteristicsList.Count > 0)
            {
                var field = characteristicsList[currentCharIndex];
                var currentValue = stats[field].Base;
                var target = targetPoints[field];
                
                // Check if this characteristic has reached its target
                if (actualAllocated[field] >= target)
                {
                    // Remove this characteristic from the rotation
                    characteristicsList.RemoveAt(currentCharIndex);
                    if (characteristicsList.Count == 0) break;
                    if (currentCharIndex >= characteristicsList.Count) currentCharIndex = 0;
                    continue;
                }
                
                int cost = GetUpgradeCost(currentValue);
                if (remainingPoints >= cost)
                {
                    remainingPoints -= cost;
                    stats[field].Base = currentValue + 1;
                    actualAllocated[field]++;
                    
                    Log($"[CharacteristicAllocator] Allocated 1 point to {field} (cost: {cost}, new value: {stats[field].Base}, remaining: {remainingPoints})");
                }
                else
                {
                    // Not enough points for this characteristic, try the next one
                    Log($"[CharacteristicAllocator] Not enough points for {field} (need {cost}, have {remainingPoints})");
                }
                
                // Move to next characteristic in round-robin
                currentCharIndex = (currentCharIndex + 1) % characteristicsList.Count;
                
                // Safety check to avoid infinite loop
                bool canAllocateAny = false;
                foreach (var testField in characteristicsList)
                {
                    int testCost = GetUpgradeCost(stats[testField].Base);
                    if (remainingPoints >= testCost && actualAllocated[testField] < targetPoints[testField])
                    {
                        canAllocateAny = true;
                        break;
                    }
                }
                
                if (!canAllocateAny)
                {
                    Log($"[CharacteristicAllocator] Cannot allocate any more points, stopping");
                    break;
                }
            }



            // Final debug logging
            Log($"[CharacteristicAllocator] Final allocation results:");
            foreach (var kvp in actualAllocated)
            {
                if (kvp.Value > 0)
                {
                    var field = kvp.Key;
                    var allocated = kvp.Value;
                    var finalValue = stats[field].Base;
                    var percentage = (double)allocated / totalPoints * 100;
                    Log($"  {field}: +{allocated} points (final: {finalValue}, {percentage:F1}%)");
                }
            }
            
            if (remainingPoints > 0)
            {
                Log($"  Remaining unallocated: {remainingPoints} points");
            }
            else
            {
                Log($"  All {totalPoints} points successfully allocated!");
            }
        }

        /// <summary>
        /// Calculates total characteristic points a character should have at given level
        /// Standard Dofus formula: (level - 1) * 5 points
        /// </summary>
        public static int GetTotalCharacteristicPoints(int level)
        {
            return (level - 1) * 5; // Standard Dofus formula: 5 points per level starting from level 1
        }

        /// <summary>
        /// Gets the effective characteristic points available for allocation
        /// Subtracts the breed's starting values from the total
        /// </summary>
        public static int GetAvailableCharacteristicPoints(int level, int startingPointsUsed = 0)
        {
            return GetTotalCharacteristicPoints(level) - startingPointsUsed;
        }
    }
}
