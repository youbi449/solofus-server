using System;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Gestionnaire des slots de adventurers basé sur le niveau du joueur
    /// </summary>
    public static class AdventurerSlotManager
    {
        private static readonly int[] SlotLevelRequirements = { 1, 5, 10, 40, 65, 90, 120 };

        /// <summary>
        /// Obtient le nombre maximum de adventurers autorisés selon le niveau
        /// </summary>
        /// <param name="level">Niveau du personnage</param>
        /// <returns>Nombre maximum de adventurers autorisés</returns>
        public static int GetMaxAdventurersForLevel(int level)
        {
            for (var slot = SlotLevelRequirements.Length; slot >= 1; slot--)
            {
                if (level >= SlotLevelRequirements[slot - 1])
                    return slot;
            }

            return 1;
        }

        /// <summary>
        /// Obtient le niveau requis pour le prochain slot de adventurer
        /// </summary>
        /// <param name="currentLevel">Niveau actuel du personnage</param>
        /// <returns>Niveau requis pour le prochain slot, ou null si tous les slots sont débloqués</returns>
        public static int? GetNextSlotLevelRequirement(int currentLevel)
        {
            var currentMax = GetMaxAdventurersForLevel(currentLevel);
            if (currentMax >= 7) return null; // Tous les slots sont déjà débloqués

            return SlotLevelRequirements[currentMax];
        }

        /// <summary>
        /// Vérifie si le personnage peut ajouter un adventurer supplémentaire
        /// </summary>
        /// <param name="character">Personnage à vérifier</param>
        /// <returns>True si le personnage peut ajouter un adventurer</returns>
        public static bool CanAddAdventurer(Character character)
        {
            if (character == null) return false;

            var currentCount = AdventurerManager.Instance.GetAdventurerCount(character);
            var maxAllowed = GetMaxAdventurersForLevel(character.Level);
            
            return currentCount < maxAllowed;
        }

        /// <summary>
        /// Obtient un message d'information sur le statut des slots de adventurers
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <returns>Message informatif sur les slots disponibles</returns>
        public static string GetSlotStatusMessage(Character character)
        {
            if (character == null) return "Personnage invalide.";

            var currentCount = AdventurerManager.Instance.GetAdventurerCount(character);
            var maxAllowed = GetMaxAdventurersForLevel(character.Level);

            if (currentCount >= maxAllowed)
            {
                return "Vous ne pouvez plus recruter d'aventurier.";
            }
            else
            {
                var remaining = maxAllowed - currentCount;
                return $"Vous avez {currentCount}/{maxAllowed} adventurer{(maxAllowed > 1 ? "s" : "")}. " +
                       $"Il vous reste {remaining} slot{(remaining > 1 ? "s" : "")} disponible{(remaining > 1 ? "s" : "")}.";
            }
        }

        /// <summary>
        /// Obtient un message sur les exigences pour le prochain slot
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <returns>Message sur les exigences pour débloquer le prochain slot</returns>
        public static string GetNextSlotRequirement(Character character)
        {
            if (character == null) return "Personnage invalide.";

            var nextLevelReq = GetNextSlotLevelRequirement(character.Level);
            if (nextLevelReq.HasValue)
            {
                var levelsNeeded = nextLevelReq.Value - character.Level;
                return $"Prochain slot de adventurer au niveau {nextLevelReq.Value} " +
                       $"(dans {levelsNeeded} niveau{(levelsNeeded > 1 ? "x" : "")}).";
            }
            else
            {
                return "Tous les slots de adventurers sont débloqués.";
            }
        }

        /// <summary>
        /// Obtient le numéro du slot qui sera utilisé pour le prochain adventurer
        /// </summary>
        /// <param name="character">Personnage concerné</param>
        /// <returns>Numéro du slot (1-based) ou -1 si impossible</returns>
        public static int GetNextSlotNumber(Character character)
        {
            if (character == null) return -1;

            var currentCount = AdventurerManager.Instance.GetAdventurerCount(character);
            var maxAllowed = GetMaxAdventurersForLevel(character.Level);

            if (currentCount >= maxAllowed) return -1;
            
            return currentCount + 1; // Les slots sont numérotés à partir de 1
        }
    }
}
