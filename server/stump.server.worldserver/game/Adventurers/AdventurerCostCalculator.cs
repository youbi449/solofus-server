using System;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Calculateur des coûts d'embauche des adventurers avec progression
    /// </summary>
    public static class AdventurerCostCalculator
    {
        public const int StarterFreeLevelLimit = 20;
        public const int FullHiringCostLevel = 40;
        public const int PostRebootFreeMinutes = 30;

        /// <summary>
        /// Coût de base réduit : 500 kamas × niveau du adventurer
        /// </summary>
        private const int BASE_COST_MULTIPLIER = 500;

        /// <summary>
        /// Multiplicateurs selon le numéro du slot (1-based)
        /// Slot 1: x1.0, Slot 2: x1.25, Slot 3: x1.5, Slot 4: x1.75, Slot 5: x2.0, Slot 6: x2.25, Slot 7: x2.5
        /// </summary>
        private static readonly float[] SLOT_MULTIPLIERS = {
            1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.25f, 2.5f
        };

        private static bool s_useTestClock;
        private static DateTime s_serverStartUtc;
        private static Func<DateTime> s_utcNow = () => DateTime.UtcNow;

        /// <summary>
        /// Calcule le coût d'embauche pour un adventurer selon son niveau et le slot
        /// </summary>
        /// <param name="adventurerLevel">Niveau du adventurer à embaucher</param>
        /// <param name="slotNumber">Numéro du slot (1-based)</param>
        /// <returns>Coût en kamas</returns>
        public static ulong CalculateHiringCost(int adventurerLevel, int slotNumber)
        {
            if (adventurerLevel < 1) adventurerLevel = 1;
            if (adventurerLevel > 200) adventurerLevel = 200;

            if (slotNumber < 1) slotNumber = 1;
            if (slotNumber > 7) slotNumber = 7;

            // Coût de base réduit : 500 kamas × niveau du adventurer
            var baseCost = BASE_COST_MULTIPLIER * adventurerLevel;

            // Application du multiplicateur selon le slot
            var slotMultiplier = SLOT_MULTIPLIERS[slotNumber - 1];
            var finalCost = (ulong)Math.Ceiling(baseCost * slotMultiplier);

            return finalCost;
        }

        /// <summary>
        /// Calcule le coût effectif pour un personnage, avec les embauches gratuites en début de jeu.
        /// </summary>
        public static ulong CalculateHiringCost(Character character, int adventurerLevel, int slotNumber)
        {
            if (character == null)
                return CalculateHiringCost(adventurerLevel, slotNumber);

            return CalculateHiringCost(character.Level, adventurerLevel, slotNumber);
        }

        public static ulong CalculateHiringCost(int characterLevel, int adventurerLevel, int slotNumber)
        {
            if (IsPostRebootFreeHiring() || IsStarterFreeHiring(characterLevel, slotNumber))
                return 0;

            var fullCost = CalculateHiringCost(adventurerLevel, slotNumber);
            var rampProgress = Math.Min(
                1.0d,
                Math.Max(0.0d, (characterLevel - StarterFreeLevelLimit) /
                    (double)(FullHiringCostLevel - StarterFreeLevelLimit)));

            return (ulong)Math.Ceiling(fullCost * rampProgress);
        }

        public static bool IsStarterFreeHiring(Character character, int slotNumber)
        {
            return character != null && IsStarterFreeHiring(character.Level, slotNumber);
        }

        public static bool IsStarterFreeHiring(int characterLevel, int slotNumber)
        {
            return characterLevel <= StarterFreeLevelLimit &&
                   slotNumber >= 1 &&
                   slotNumber <= 7;
        }

        public static bool IsPostRebootFreeHiring()
        {
            if (s_useTestClock)
                return s_utcNow().Subtract(s_serverStartUtc).TotalMinutes < PostRebootFreeMinutes;

            var server = global::Stump.Server.WorldServer.WorldServer.Instance;
            if (server == null || !server.Running)
                return false;

            var elapsedMinutes = (DateTime.Now - server.StartTime).TotalMinutes;
            return elapsedMinutes >= 0 && elapsedMinutes < PostRebootFreeMinutes;
        }

        /// <summary>
        /// Hook de test uniquement : fixe l'instant de démarrage serveur et l'horloge UTC.
        /// </summary>
        public static void ConfigureClockForTests(DateTime serverStartUtc, Func<DateTime> utcNow)
        {
            s_useTestClock = true;
            s_serverStartUtc = serverStartUtc;
            s_utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>
        /// Hook de test uniquement : désactive l'horloge de test.
        /// </summary>
        public static void ResetClockForTests()
        {
            s_useTestClock = false;
            s_utcNow = () => DateTime.UtcNow;
        }

        /// <summary>
        /// Vérifie si le personnage peut se permettre d'embaucher un adventurer
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <param name="adventurerLevel">Niveau du adventurer à embaucher</param>
        /// <param name="slotNumber">Numéro du slot (1-based)</param>
        /// <returns>True si le personnage a suffisamment de kamas</returns>
        public static bool CanAffordAdventurer(Character character, int adventurerLevel, int slotNumber)
        {
            if (character == null) return false;

            var cost = CalculateHiringCost(character, adventurerLevel, slotNumber);
            return character.Inventory.Kamas >= cost;
        }

        /// <summary>
        /// Obtient le coût d'embauche pour le prochain adventurer d'un personnage
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <param name="adventurerLevel">Niveau du adventurer à embaucher</param>
        /// <returns>Coût en kamas, ou null si impossible</returns>
        public static ulong? GetNextAdventurerCost(Character character, int adventurerLevel)
        {
            if (character == null) return null;

            var slotNumber = AdventurerSlotManager.GetNextSlotNumber(character);
            if (slotNumber == -1) return null;

            return CalculateHiringCost(character, adventurerLevel, slotNumber);
        }

        /// <summary>
        /// Obtient un message détaillé sur le coût d'embauche
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <param name="adventurerLevel">Niveau du adventurer à embaucher</param>
        /// <returns>Message informatif sur le coût</returns>
        public static string GetCostMessage(Character character, int adventurerLevel)
        {
            if (character == null) return "Personnage invalide.";

            var slotNumber = AdventurerSlotManager.GetNextSlotNumber(character);
            if (slotNumber == -1)
            {
                return "Vous ne pouvez pas embaucher de adventurer supplémentaire.";
            }

            var cost = CalculateHiringCost(character, adventurerLevel, slotNumber);
            var slotMultiplier = SLOT_MULTIPLIERS[slotNumber - 1];

            if (cost == 0)
            {
                if (IsPostRebootFreeHiring())
                {
                    return $"Embauche gratuite pendant {PostRebootFreeMinutes} minutes après le redémarrage du serveur " +
                           $"(slot {slotNumber}).";
                }

                return $"Embauche gratuite jusqu'au niveau {StarterFreeLevelLimit} " +
                       $"(slot {slotNumber}).";
            }

            if (CanAffordAdventurer(character, adventurerLevel, slotNumber))
            {
                return $"Coût d'embauche : {cost:N0} kamas pour ce adventurer niveau {adventurerLevel} " +
                       $"(slot {slotNumber}, multiplicateur x{slotMultiplier}).";
            }
            else
            {
                var missing = cost - character.Inventory.Kamas;
                return $"Coût d'embauche : {cost:N0} kamas. Il vous manque {missing:N0} kamas " +
                       $"(slot {slotNumber}, multiplicateur x{slotMultiplier}).";
            }
        }

        /// <summary>
        /// Obtient le multiplicateur pour un slot donné
        /// </summary>
        /// <param name="slotNumber">Numéro du slot (1-based)</param>
        /// <returns>Multiplicateur de coût</returns>
        public static float GetSlotMultiplier(int slotNumber)
        {
            if (slotNumber < 1) slotNumber = 1;
            if (slotNumber > 7) slotNumber = 7;

            return SLOT_MULTIPLIERS[slotNumber - 1];
        }

        /// <summary>
        /// Tente de déduire le coût d'embauche du personnage
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <param name="adventurerLevel">Niveau du adventurer à embaucher</param>
        /// <param name="slotNumber">Numéro du slot (1-based)</param>
        /// <returns>True si le paiement a réussi</returns>
        public static bool TryPayForAdventurer(Character character, int adventurerLevel, int slotNumber)
        {
            if (character == null) return false;

            var cost = CalculateHiringCost(character, adventurerLevel, slotNumber);
            
            if (character.Inventory.Kamas >= cost)
            {
                if (cost > 0)
                    character.Inventory.SubKamas(cost);

                return true;
            }

            return false;
        }

        public static string GetFreeHiringMessage()
        {
            return "Cet aventurier vous est offert gratuitement.";
        }

        /// <summary>
        /// Obtient la liste des coûts pour tous les slots selon un niveau de adventurer
        /// </summary>
        /// <param name="adventurerLevel">Niveau du adventurer</param>
        /// <returns>Tableau des coûts pour chaque slot (1-based)</returns>
        public static ulong[] GetAllSlotCosts(int adventurerLevel)
        {
            var costs = new ulong[7];
            for (int i = 1; i <= 7; i++)
            {
                costs[i - 1] = CalculateHiringCost(adventurerLevel, i);
            }
            return costs;
        }
    }
}
