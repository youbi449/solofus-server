using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.DofusProtocol.Enums;
using NLog;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Représente les informations d'un adventurer persistant
    /// </summary>
    public class PersistentAdventurer
    {
        public int OwnerId { get; set; }
        public string OwnerName { get; set; }
        public PlayableBreedEnum Breed { get; set; }
        public ushort Level { get; set; }
        public string Name { get; set; }
        public long Experience { get; set; }
        public DateTime DisconnectionTime { get; set; }
        public int BotId { get; set; }
        public SexTypeEnum Sex { get; set; }
        public bool AdventurerManualMode { get; set; }
        public ElementType? ForcedElement { get; set; }

        public bool IsExpired()
        {
            return DateTime.Now.Subtract(DisconnectionTime).TotalMinutes > 30;
        }
    }

    /// <summary>
    /// Gère la persistance des adventurers lors des déconnexions
    /// </summary>
    public class AdventurerPersistenceManager
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static AdventurerPersistenceManager s_instance;

        // ownerId -> liste des adventurers persistants
        private readonly Dictionary<int, List<PersistentAdventurer>> m_persistentAdventurers = new Dictionary<int, List<PersistentAdventurer>>();
        private readonly object m_lock = new object();

        public static AdventurerPersistenceManager Instance => s_instance ?? (s_instance = new AdventurerPersistenceManager());

        private AdventurerPersistenceManager()
        {
            logger.Info("Initializing AdventurerPersistenceManager...");

            // Démarrer une tâche de fond pour nettoyer les adventurers expirés
            System.Threading.Tasks.Task.Run(CleanupExpiredAdventurersLoop);
        }

        /// <summary>
        /// Sauvegarde les adventurers d'un propriétaire avant déconnexion
        /// </summary>
        public void PersistAdventurers(Character owner)
        {
            try
            {
                if (owner == null)
                {
                    logger.Error("PersistAdventurers called with null owner!");
                    return;
                }

                logger.Info($"Persisting adventurers for {owner.Name} (ID: {owner.Id})");

                var adventurerManager = AdventurerManager.Instance;
                var adventurers = adventurerManager.GetAdventurers(owner);

                if (!adventurers.Any())
                {
                    logger.Debug($"No adventurers to persist for {owner.Name}");
                    return;
                }

                lock (m_lock)
                {
                    // Supprimer d'abord les anciens adventurers persistants pour ce propriétaire
                    if (m_persistentAdventurers.ContainsKey(owner.Id))
                    {
                        m_persistentAdventurers.Remove(owner.Id);
                    }

                    var persistentAdventurers = new List<PersistentAdventurer>();

                    foreach (var adventurer in adventurers)
                    {
                        if (adventurer != null && !adventurer.IsDisposed)
                        {
                            var persistentAdventurer = new PersistentAdventurer
                            {
                                OwnerId = owner.Id,
                                OwnerName = owner.Name,
                                Breed = adventurer.BreedId,
                                Level = adventurer.Level,
                                Name = adventurer.Name,
                                Experience = adventurer.Experience,
                                DisconnectionTime = DateTime.Now,
                                BotId = adventurer.Id,
                                Sex = adventurer.Sex,
                                AdventurerManualMode = adventurer.AdventurerManualMode,
                                ForcedElement = adventurer.ForcedElement
                            };

                            persistentAdventurers.Add(persistentAdventurer);
                            logger.Debug($"Persisted adventurer: {adventurer.Name} (Breed: {adventurer.BreedId}, Level: {adventurer.Level})");
                        }
                    }

                    if (persistentAdventurers.Any())
                    {
                        m_persistentAdventurers[owner.Id] = persistentAdventurers;
                        logger.Info($"Persisted {persistentAdventurers.Count} adventurers for {owner.Name}");
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in PersistAdventurers for {owner?.Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Vérifie si un propriétaire a des adventurers persistants valides
        /// </summary>
        public bool HasPersistentAdventurers(Character owner)
        {
            if (owner == null) return false;

            lock (m_lock)
            {
                if (!m_persistentAdventurers.TryGetValue(owner.Id, out var adventurers))
                    return false;

                // Vérifier qu'il y a des adventurers non expirés
                return adventurers.Any(c => !c.IsExpired());
            }
        }

        /// <summary>
        /// Restaure les adventurers persistants pour un propriétaire
        /// </summary>
        public List<BotCharacter> RestoreAdventurers(Character owner)
        {
            try
            {
                if (owner == null)
                {
                    logger.Error("RestoreAdventurers called with null owner!");
                    return new List<BotCharacter>();
                }

                logger.Info($"Restoring adventurers for {owner.Name} (ID: {owner.Id})");

                List<PersistentAdventurer> persistentAdventurers;
                lock (m_lock)
                {
                    if (!m_persistentAdventurers.TryGetValue(owner.Id, out persistentAdventurers))
                    {
                        logger.Debug($"No persistent adventurers found for {owner.Name}");
                        return new List<BotCharacter>();
                    }

                    // Filtrer les adventurers expirés
                    var validAdventurers = persistentAdventurers.Where(c => !c.IsExpired()).ToList();

                    if (!validAdventurers.Any())
                    {
                        logger.Info($"No valid persistent adventurers for {owner.Name} (all expired)");
                        m_persistentAdventurers.Remove(owner.Id);
                        return new List<BotCharacter>();
                    }

                    persistentAdventurers = validAdventurers;
                }

                var restoredAdventurers = new List<BotCharacter>();
                var adventurerManager = AdventurerManager.Instance;

                foreach (var persistentAdventurer in persistentAdventurers)
                {
                    try
                    {
                        logger.Debug($"Restoring adventurer: {persistentAdventurer.Name} (Breed: {persistentAdventurer.Breed}, Level: {persistentAdventurer.Level})");

                        // Créer le adventurer avec ses caractéristiques originales
                        // (sans re-débiter les kamas : le recrutement a déjà été payé)
                        var adventurer = adventurerManager.SummonAdventurer(owner, persistentAdventurer.Breed, persistentAdventurer.Level, persistentAdventurer.ForcedElement, chargeCost: false);

                        if (adventurer != null)
                        {
                            // Restaurer les propriétés supplémentaires
                            adventurer.AdventurerManualMode = persistentAdventurer.AdventurerManualMode;
                            adventurer.ForcedElement = persistentAdventurer.ForcedElement ?? adventurer.ForcedElement;

                            // Si nécessaire, restaurer l'expérience exacte
                            if (adventurer.Experience != persistentAdventurer.Experience)
                            {
                                adventurer.Experience = persistentAdventurer.Experience;
                            }

                            restoredAdventurers.Add(adventurer);
                            logger.Info($"Successfully restored adventurer: {adventurer.Name}");
                        }
                        else
                        {
                            logger.Error($"Failed to restore adventurer: {persistentAdventurer.Name}");
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Error restoring adventurer {persistentAdventurer.Name}: {ex.Message}");
                    }
                }

                // Nettoyer les adventurers persistants après restauration
                lock (m_lock)
                {
                    m_persistentAdventurers.Remove(owner.Id);
                }

                logger.Info($"Restored {restoredAdventurers.Count} adventurers for {owner.Name}");
                return restoredAdventurers;
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in RestoreAdventurers for {owner?.Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return new List<BotCharacter>();
            }
        }

        /// <summary>
        /// Nettoie les adventurers persistants expirés
        /// </summary>
        private void CleanupExpiredAdventurers()
        {
            try
            {
                var expiredOwners = new List<int>();
                var ownersToRefresh = new Dictionary<int, List<PersistentAdventurer>>();

                lock (m_lock)
                {
                    foreach (var kvp in m_persistentAdventurers.ToArray())
                    {
                        var ownerId = kvp.Key;
                        var adventurers = kvp.Value;

                        // Filtrer les adventurers non expirés
                        var validAdventurers = adventurers.Where(c => !c.IsExpired()).ToList();

                        if (validAdventurers.Any())
                        {
                            // Mettre à jour la liste avec seulement les adventurers valides
                            ownersToRefresh[ownerId] = validAdventurers;
                        }
                        else
                        {
                            // Tous les adventurers sont expirés, marquer le propriétaire pour suppression
                            expiredOwners.Add(ownerId);
                        }
                    }

                    foreach (var kvp in ownersToRefresh)
                    {
                        m_persistentAdventurers[kvp.Key] = kvp.Value;
                    }

                    // Supprimer les propriétaires dont tous les adventurers sont expirés
                    foreach (var ownerId in expiredOwners)
                    {
                        m_persistentAdventurers.Remove(ownerId);
                        logger.Debug($"Removed all expired persistent adventurers for owner ID: {ownerId}");
                    }
                }

                if (expiredOwners.Any())
                {
                    logger.Debug($"Cleaned up expired persistent adventurers for {expiredOwners.Count} owners");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in CleanupExpiredAdventurers: {ex.Message}");
            }
        }

        /// <summary>
        /// Boucle de nettoyage automatique des adventurers expirés
        /// </summary>
        private async void CleanupExpiredAdventurersLoop()
        {
            while (true)
            {
                try
                {
                    // Attendre 5 minutes avant chaque nettoyage
                    await System.Threading.Tasks.Task.Delay(TimeSpan.FromMinutes(5));

                    CleanupExpiredAdventurers();
                }
                catch (Exception ex)
                {
                    logger.Error($"Exception in CleanupExpiredAdventurersLoop: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Supprime manuellement les adventurers persistants d'un propriétaire
        /// </summary>
        public void ClearPersistentAdventurers(Character owner)
        {
            if (owner == null) return;

            lock (m_lock)
            {
                if (m_persistentAdventurers.ContainsKey(owner.Id))
                {
                    m_persistentAdventurers.Remove(owner.Id);
                    logger.Info($"Cleared persistent adventurers for {owner.Name}");
                }
            }
        }

        /// <summary>
        /// Obtient des statistiques sur les adventurers persistants
        /// </summary>
        public string GetStatistics()
        {
            lock (m_lock)
            {
                var totalOwners = m_persistentAdventurers.Count;
                var totalAdventurers = m_persistentAdventurers.Values.SelectMany(c => c).Count();
                var expiredCount = m_persistentAdventurers.Values.SelectMany(c => c).Count(c => c.IsExpired());

                return $"Persistent adventurers: {totalAdventurers} total for {totalOwners} owners ({expiredCount} expired)";
            }
        }
    }
}
