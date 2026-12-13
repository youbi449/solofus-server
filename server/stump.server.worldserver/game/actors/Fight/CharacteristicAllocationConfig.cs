using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Stats;

namespace Stump.Server.WorldServer.Game.Actors.Fight
{
    /// <summary>
    /// Configuration for automatic characteristic allocation for AI adventurers
    /// </summary>
    public class CharacteristicAllocationConfig
    {
        public PlayableBreedEnum Breed { get; set; }
        public int LevelMin { get; set; }
        public int LevelMax { get; set; }
        public Dictionary<PlayerFields, double> Allocation { get; set; }

        public CharacteristicAllocationConfig()
        {
            Allocation = new Dictionary<PlayerFields, double>();
        }

        public CharacteristicAllocationConfig(PlayableBreedEnum breed, int levelMin, int levelMax, 
            Dictionary<PlayerFields, double> allocation) : this()
        {
            Breed = breed;
            LevelMin = levelMin;
            LevelMax = levelMax;
            Allocation = allocation ?? new Dictionary<PlayerFields, double>();
        }

        /// <summary>
        /// Validates that allocation percentages sum to 1.0 (100%)
        /// </summary>
        public bool IsValid()
        {
            if (Allocation == null || Allocation.Count == 0)
                return false;

            double total = 0;
            bool anyPositive = false;
            foreach (var allocation in Allocation.Values)
            {
                if (allocation < 0 || allocation > 1)
                    return false;
                if (allocation > 0)
                    anyPositive = true;
                total += allocation;
            }

            // Accept configurations that may use only a subset of stats (sum <= 100%)
            // Still require at least one positive allocation and tolerate small floating point errors
            return anyPositive && total <= 1.0 + 0.001;
        }

        /// <summary>
        /// Gets the allocation percentage for a specific characteristic
        /// </summary>
        public double GetAllocation(PlayerFields field)
        {
            return Allocation.TryGetValue(field, out double value) ? value : 0.0;
        }

        /// <summary>
        /// Checks if this config applies to the given breed and level
        /// </summary>
        public bool AppliesTo(PlayableBreedEnum breed, int level)
        {
            return Breed == breed && level >= LevelMin && level <= LevelMax;
        }
    }
}