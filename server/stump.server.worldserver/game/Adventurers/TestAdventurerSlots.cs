using System;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Classe de test pour le système de slots progressifs de adventurers
    /// </summary>
    public static class TestAdventurerSlots
    {
        /// <summary>
        /// Exécute une série de tests pour vérifier le fonctionnement du système
        /// </summary>
        public static void RunTests()
        {
            Console.WriteLine("=== TESTS DU SYSTÈME DE SLOTS PROGRESSIFS ===");
            Console.WriteLine();

            // Test 1: Vérification des paliers de niveaux
            TestLevelTiers();

            // Test 2: Vérification des coûts d'embauche
            TestHiringCosts();

            // Test 3: Vérification des multiplicateurs
            TestSlotMultipliers();

            // Test 4: Vérification des messages
            TestMessages();

            Console.WriteLine("=== TESTS TERMINÉS ===");
        }

        private static void TestLevelTiers()
        {
            Console.WriteLine("--- Test 1: Paliers de niveaux ---");
            
            // Test des paliers définis
            var testCases = new[]
            {
                (1, 1), (4, 1),
                (5, 2), (9, 2),
                (10, 3), (39, 3),
                (40, 4), (64, 4),
                (65, 5), (89, 5),
                (90, 6), (119, 6),
                (120, 7), (150, 7), (200, 7)
            };

            foreach (var (level, expected) in testCases)
            {
                var actual = AdventurerSlotManager.GetMaxAdventurersForLevel(level);
                var status = actual == expected ? "✓" : "✗";
                Console.WriteLine($"{status} Niveau {level}: {actual} slots (attendu: {expected})");
            }
            Console.WriteLine();
        }

        private static void TestHiringCosts()
        {
            Console.WriteLine("--- Test 2: Coûts d'embauche ---");
            
            // Test des coûts pour différents niveaux et slots
            var testCases = new[]
            {
                (10, 1, 10000),    // 1000 × 10 × 1.0
                (10, 2, 12500),    // 1000 × 10 × 1.25
                (50, 3, 75000),    // 1000 × 50 × 1.5
                (100, 5, 200000),  // 1000 × 100 × 2.0
                (150, 7, 375000)   // 1000 × 150 × 2.5
            };

            foreach (var (level, slot, expected) in testCases)
            {
                var actual = AdventurerCostCalculator.CalculateHiringCost(level, slot);
                var status = actual == (ulong)expected ? "✓" : "✗";
                Console.WriteLine($"{status} Niveau {level}, Slot {slot}: {actual:N0} kamas (attendu: {expected:N0})");
            }
            Console.WriteLine();
        }

        private static void TestSlotMultipliers()
        {
            Console.WriteLine("--- Test 3: Multiplicateurs de slots ---");
            
            var expectedMultipliers = new[] { 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.25f, 2.5f };

            for (int i = 1; i <= 7; i++)
            {
                var actual = AdventurerCostCalculator.GetSlotMultiplier(i);
                var expected = expectedMultipliers[i - 1];
                var status = Math.Abs(actual - expected) < 0.001f ? "✓" : "✗";
                Console.WriteLine($"{status} Slot {i}: x{actual} (attendu: x{expected})");
            }
            Console.WriteLine();
        }

        private static void TestMessages()
        {
            Console.WriteLine("--- Test 4: Messages (simulation) ---");
            
            // Simulation des messages pour différents niveaux
            var testLevels = new[] { 4, 5, 10, 40, 65, 90, 120 };
            
            foreach (var level in testLevels)
            {
                var maxSlots = AdventurerSlotManager.GetMaxAdventurersForLevel(level);
                var nextLevel = AdventurerSlotManager.GetNextSlotLevelRequirement(level);
                
                Console.WriteLine($"Niveau {level}:");
                Console.WriteLine($"  - Slots max: {maxSlots}");
                Console.WriteLine($"  - Prochain slot: {(nextLevel.HasValue ? $"Niveau {nextLevel.Value}" : "Tous débloqués")}");
                
                // Afficher les coûts pour chaque slot
                for (int slot = 1; slot <= maxSlots; slot++)
                {
                    var cost = AdventurerCostCalculator.CalculateHiringCost(level, slot);
                    var multiplier = AdventurerCostCalculator.GetSlotMultiplier(slot);
                    Console.WriteLine($"  - Slot {slot}: {cost:N0} kamas (x{multiplier})");
                }
                Console.WriteLine();
            }
        }

        /// <summary>
        /// Test spécifique pour un personnage (à utiliser avec un personnage réel en jeu)
        /// </summary>
        /// <param name="character">Personnage à tester</param>
        public static void TestCharacter(Character character)
        {
            if (character == null)
            {
                Console.WriteLine("Personnage null!");
                return;
            }

            Console.WriteLine($"=== TEST POUR {character.Name} (Niveau {character.Level}) ===");
            
            // Informations sur les slots
            var maxSlots = AdventurerSlotManager.GetMaxAdventurersForLevel(character.Level);
            var currentCount = AdventurerManager.Instance.GetAdventurerCount(character);
            var canAdd = AdventurerSlotManager.CanAddAdventurer(character);
            var nextSlot = AdventurerSlotManager.GetNextSlotNumber(character);
            
            Console.WriteLine($"Slots: {currentCount}/{maxSlots}");
            Console.WriteLine($"Peut ajouter un adventurer: {(canAdd ? "Oui" : "Non")}");
            if (nextSlot > 0)
            {
                var cost = AdventurerCostCalculator.CalculateHiringCost(character, character.Level, nextSlot);
                Console.WriteLine($"Prochain slot: {nextSlot} pour {cost:N0} kamas");
            }
            
            // Kamas du personnage
            Console.WriteLine($"Kamas: {character.Inventory.Kamas:N0}");
            
            // Test d'abordabilité
            if (nextSlot > 0)
            {
                var canAfford = AdventurerCostCalculator.CanAffordAdventurer(character, character.Level, nextSlot);
                Console.WriteLine($"Peut se permettre le prochain adventurer: {(canAfford ? "Oui" : "Non")}");
            }
            
            Console.WriteLine($"=== FIN DU TEST POUR {character.Name} ===");
        }
    }
}
