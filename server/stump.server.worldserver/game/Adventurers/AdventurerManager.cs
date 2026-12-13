using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Core.Threading;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Database.World;
using NLog;
using Stump.Server.WorldServer.Game; // Added to access World.Instance
using System.Reflection; // added
using Stump.Server.WorldServer.Game.Spells; // Added for Spell class
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Game.Items; // Added for ItemManager
using Stump.Server.WorldServer.Handlers.Chat;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Parties; // Added for Party management
using Stump.Server.WorldServer.Handlers.Context.RolePlay.Party; // Added for PartyHandler

namespace Stump.Server.WorldServer.Game.Adventurers
{
    public class AdventurerManager
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static AdventurerManager s_instance;
        // Map ownerId -> list of adventurers, allows multiple adventurers per owner
        private readonly Dictionary<int, List<BotCharacter>> m_adventurers = new Dictionary<int, List<BotCharacter>>();
        public const int MaxAdventurersPerOwner = 7;
        private readonly object m_lock = new object();
        private SelfRunningTaskPool m_taskPool;

        public static AdventurerManager Instance => s_instance ?? (s_instance = new AdventurerManager());

        private AdventurerManager()
        {
            logger.Info("Initializing AdventurerManager...");
            m_taskPool = new SelfRunningTaskPool(100, "AdventurerManager");
            logger.Info("AdventurerManager initialized successfully");
        }

        public bool HasAdventurer(Character owner)
        {
            try
            {
                if (owner == null)
                {
                    logger.Error("HasAdventurer called with null owner!");
                    return false;
                }

                lock (m_lock)
                {
                    var hasAdventurer = m_adventurers.TryGetValue(owner.Id, out var list) && list.Count > 0;
                    logger.Debug($"HasAdventurer({owner.Name}): {hasAdventurer}");
                    return hasAdventurer;
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in HasAdventurer: {ex.Message}");
                return false;
            }
        }

        // Returns the first adventurer found (kept for backward compatibility)
        public BotCharacter GetAdventurer(Character owner)
        {
            try
            {
                if (owner == null)
                {
                    logger.Error("GetAdventurer called with null owner!");
                    return null;
                }
                lock (m_lock)
                {
                    if (m_adventurers.TryGetValue(owner.Id, out var list) && list.Count > 0)
                    {
                        return list[0];
                    }
                    return null;
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in GetAdventurer: {ex.Message}");
                return null;
            }
        }

        // Returns a copy of the adventurer list for the owner (safe for external enumeration)
        public List<BotCharacter> GetAdventurers(Character owner)
        {
            lock (m_lock)
            {
                return m_adventurers.TryGetValue(owner.Id, out var list) ? new List<BotCharacter>(list) : new List<BotCharacter>();
            }
        }

        public int GetAdventurerCount(Character owner)
        {
            lock (m_lock)
            {
                return m_adventurers.TryGetValue(owner.Id, out var list) ? list.Count : 0;
            }
        }

        /// <summary>
        /// Forces all adventurers of an owner to leave fight and teleport back to owner
        /// </summary>
        public void ForceAdventurersLeaveFight(Character owner)
        {
            try
            {
                logger.Info($"ForceAdventurersLeaveFight for owner {owner?.Name ?? "NULL"}");

                if (owner == null) return;

                lock (m_lock)
                {
                    if (!m_adventurers.TryGetValue(owner.Id, out var adventurers)) return;

                    foreach (var adventurer in adventurers.ToList()) // ToList to avoid modification during iteration
                    {
                        if (adventurer != null && !adventurer.IsDisposed)
                        {
                            m_taskPool.AddMessage(() =>
                            {
                                try
                                {
                                    logger.Info($"Forcing adventurer {adventurer.Name} to leave fight");

                                    // Force leave fight if still in combat
                                    if (adventurer.IsFighting() && adventurer.Companion != null)
                                    {
                                        logger.Info($"[ADVENTURER] Adventurer {adventurer.Name} (ID: {adventurer.Id}) is in fight. Forcing leave.");
                                        adventurer.Companion.LeaveFight();
                                        adventurer.RejoinMap(); // Force cleanup of fight state
                                    }

                                    // Wait a bit for cleanup
                                    System.Threading.Thread.Sleep(500);

                                    // Teleport back to owner
                                    adventurer.TeleportToOwner();

                                    logger.Info($"Adventurer {adventurer.Name} forced out of fight and teleported");
                                }
                                catch (Exception ex)
                                {
                                    logger.Error($"Error forcing adventurer {adventurer.Name} to leave fight: {ex.Message}");
                                }
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in ForceAdventurersLeaveFight: {ex.Message}");
            }
        }

        /// <summary>
        /// Kills and removes all adventurers of an owner (used when player abandons or dies)
        /// </summary>
        public void KillAllAdventurers(Character owner)
        {
            try
            {
                logger.Info($"KillAllAdventurers for owner {owner?.Name ?? "NULL"}");

                if (owner == null) return;

                lock (m_lock)
                {
                    if (!m_adventurers.TryGetValue(owner.Id, out var adventurers)) return;

                    foreach (var adventurer in adventurers.ToList())
                    {
                        if (adventurer != null && !adventurer.IsDisposed)
                        {
                            logger.Info($"Killing adventurer {adventurer.Name}");

                            // Force die if in combat
                            if (adventurer.IsFighting() && adventurer.Companion != null)
                            {
                                adventurer.Companion.Die();
                            }

                            // Remove from map
                            RemoveAdventurerFromMap(adventurer);

                            // Dispose adventurer
                            adventurer.Dispose();
                        }
                    }

                    // Clear the list
                    m_adventurers.Remove(owner.Id);

                    logger.Info($"All adventurers killed for owner {owner.Name}");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in KillAllAdventurers: {ex.Message}");
            }
        }

        /// <summary>
        /// Respawns all adventurers of an owner after a fight ends (used when player wins or survives)
        /// </summary>
        public void RespawnAdventurersAfterFight(Character owner)
        {
            try
            {

                if (owner == null)
                {
                    return;
                }

                lock (m_lock)
                {
                    if (!m_adventurers.TryGetValue(owner.Id, out var adventurers))
                    {
                        return;
                    }


                    foreach (var adventurer in adventurers.ToList())
                    {
                        if (adventurer != null && !adventurer.IsDisposed)
                        {

                            // Ensure adventurer is no longer in fight
                            if (adventurer.IsFighting())
                            {

                                // Force adventurer to leave fight properly
                                if (adventurer.Companion != null)
                                {
                                    adventurer.Companion.LeaveFight();
                                }

                                // Reset Adventurer property
                                adventurer.Companion = null;

                                // Reset Spectator property using reflection
                                var spectatorProperty = typeof(Character).GetProperty("Spectator", BindingFlags.Public | BindingFlags.Instance);
                                if (spectatorProperty != null && spectatorProperty.CanWrite)
                                {
                                    spectatorProperty.SetValue(adventurer, null, null);
                                }
                            }

                            // Force RejoinMap to properly reset Fighter property and exit combat state
                            adventurer.RejoinMap();

                            // Wait a moment for fight cleanup
                            System.Threading.Thread.Sleep(500);

                            // Ensure adventurer is in world before teleporting
                            if (!adventurer.IsInWorld)
                            {
                                World.Instance.Enter(adventurer);
                                // Set the private field m_inWorld to true using reflection
                                var inWorldField = typeof(Character).GetField("m_inWorld", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (inWorldField != null)
                                {
                                    inWorldField.SetValue(adventurer, true);
                                }
                            }

                            // Now teleport adventurer back to owner after fight

                            adventurer.TeleportToOwner();

                            // Double-check that adventurer is properly added to map after teleportation
                            if (adventurer.Map != null && !adventurer.Map.IsActor(adventurer))
                            {
                                adventurer.Map.Enter(adventurer);
                            }

                            // Force refresh adventurer visibility on the map
                            if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
                            {
                                adventurer.Map.Refresh(adventurer);
                            }


                            // Re-register owner events to ensure following behavior works after fight

                            adventurer.ReregisterOwnerEvents();

                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error($"[RESPAWN] Exception in RespawnAdventurersAfterFight: {ex.Message}");
                logger.Error($"[RESPAWN] Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Returns the zero-based index of the adventurer in the owner's adventurer list or -1 if not found.
        /// </summary>
        public int GetAdventurerIndex(Character owner, BotCharacter adventurer)
        {
            lock (m_lock)
            {
                if (owner == null || adventurer == null)
                    return -1;

                if (!m_adventurers.TryGetValue(owner.Id, out var list))
                    return -1;

                return list.IndexOf(adventurer);
            }
        }

        public BotCharacter SummonAdventurer(Character owner, PlayableBreedEnum? breed = null, bool chargeCost = true)
        {
            try
            {
                logger.Info($"=== SUMMON ADVENTURER START in Manager for {owner?.Name ?? "NULL"} ===");

                if (owner == null)
                {
                    logger.Error("SummonAdventurer called with null owner!");
                    return null;
                }

                logger.Info($"Owner details - Name: {owner.Name}, ID: {owner.Id}, Map: {owner.Map?.Id ?? -1}, Cell: {owner.Cell?.Id ?? -1}");

                if (owner.IsMoving())
                {
                    owner.SendServerMessage("Vous ne pouvez pas invoquer un adventurer pendant un déplacement. Arrêtez-vous puis réessayez.", System.Drawing.Color.Orange);
                    logger.Warn($"SummonAdventurer rejected for {owner.Name}: owner is moving.");
                    return null;
                }

                lock (m_lock)
                {
                    // Vérifier les limitations basées sur le niveau
                    if (!AdventurerSlotManager.CanAddAdventurer(owner))
                    {
                        var statusMessage = AdventurerSlotManager.GetSlotStatusMessage(owner);
                        owner.SendServerMessage(statusMessage, System.Drawing.Color.Orange);
                        logger.Info($"Owner {owner.Name} cannot add more adventurers: {statusMessage}");
                        return null;
                    }

                    // Vérifier les kamas pour l'embauche
                    var slotNumber = AdventurerSlotManager.GetNextSlotNumber(owner);
                    var adventurerLevel = owner.Level;
                    var cost = AdventurerCostCalculator.CalculateHiringCost(owner, adventurerLevel, slotNumber);

                    if (chargeCost && !AdventurerCostCalculator.TryPayForAdventurer(owner, adventurerLevel, slotNumber))
                    {
                        var costMessage = AdventurerCostCalculator.GetCostMessage(owner, adventurerLevel);
                        owner.SendServerMessage(costMessage, System.Drawing.Color.Red);
                        logger.Info($"Owner {owner.Name} cannot afford adventurer: {costMessage}");
                        return null;
                    }

                    if (chargeCost)
                    {
                        if (cost == 0)
                            owner.SendServerMessage(AdventurerCostCalculator.GetFreeHiringMessage(), System.Drawing.Color.Green);
                        else
                            logger.Info($"Owner {owner.Name} paid {cost} kamas for adventurer slot {slotNumber}");
                    }

                    logger.Info($"Creating new BotCharacter for {owner.Name} with breed {(breed?.ToString() ?? "Random")}...");
                    var adventurer = new BotCharacter(owner, breed);

                    if (adventurer == null)
                    {
                        logger.Error("BotCharacter constructor returned null!");
                        return null;
                    }

                    logger.Info($"BotCharacter created successfully: {adventurer.Name} (ID: {adventurer.Id})");

                    AdventurerEquipmentSelector.EnsureEquipped(adventurer);

                    // Store adventurer in owner list
                    if (!m_adventurers.TryGetValue(owner.Id, out var list))
                    {
                        list = new List<BotCharacter>();
                        m_adventurers[owner.Id] = list;
                    }
                    list.Add(adventurer);

                    logger.Info($"Adding adventurer to owner's map...");
                    // Add adventurer to owner's map
                    AddAdventurerToMap(adventurer, owner.Map);

                    logger.Info($"Setting up event handlers...");
                    // Set up event handlers for owner
                    SetupOwnerEventHandlers(owner, adventurer);

                    // Add adventurer to owner's party
                    AddAdventurerToOwnerParty(owner, adventurer);

                    // Success message with cost information
                    var costInfo = $"Coût d'embauche : {cost:N0} kamas.";
                    logger.Info($"Adventurer '{adventurer.Name}' summoned successfully. {costInfo}");

                    logger.Info($"=== SUMMON ADVENTURER SUCCESS in Manager ===");
                    return adventurer;
                }
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in SummonAdventurer: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// Invoke a adventurer with a specific breed and level
        /// </summary>
        public BotCharacter SummonAdventurer(Character owner, PlayableBreedEnum breed, ushort level, ElementType? forcedElement = null, bool chargeCost = true)
        {
            try
            {
                logger.Info($"=== SUMMON ADVENTURER WITH BREED & LEVEL START in Manager for {owner?.Name ?? "NULL"} ===");
                logger.Info($"Requested breed: {breed}, level: {level}");

                if (owner == null)
                {
                    logger.Error("SummonAdventurer with breed called with null owner!");
                    return null;
                }

                if (owner.IsMoving())
                {
                    owner.SendServerMessage("Vous ne pouvez pas invoquer un adventurer pendant un déplacement. Arrêtez-vous puis réessayez.", System.Drawing.Color.Orange);
                    logger.Warn($"SummonAdventurer with breed rejected for {owner.Name}: owner is moving.");
                    return null;
                }

                lock (m_lock)
                {
                    // Vérifier les limitations basées sur le niveau
                    if (!AdventurerSlotManager.CanAddAdventurer(owner))
                    {
                        var statusMessage = AdventurerSlotManager.GetSlotStatusMessage(owner);
                        owner.SendServerMessage(statusMessage, System.Drawing.Color.Orange);
                        logger.Info($"Owner {owner.Name} cannot add more adventurers: {statusMessage}");
                        return null;
                    }

                    // Vérifier les kamas pour l'embauche
                    var slotNumber = AdventurerSlotManager.GetNextSlotNumber(owner);
                    var adventurerLevel = level;
                    var cost = AdventurerCostCalculator.CalculateHiringCost(owner, adventurerLevel, slotNumber);

                    if (chargeCost && !AdventurerCostCalculator.TryPayForAdventurer(owner, adventurerLevel, slotNumber))
                    {
                        var costMessage = AdventurerCostCalculator.GetCostMessage(owner, adventurerLevel);
                        owner.SendServerMessage(costMessage, System.Drawing.Color.Red);
                        logger.Info($"Owner {owner.Name} cannot afford adventurer: {costMessage}");
                        return null;
                    }

                    if (chargeCost)
                    {
                        if (cost == 0)
                            owner.SendServerMessage(AdventurerCostCalculator.GetFreeHiringMessage(), System.Drawing.Color.Green);
                        else
                            logger.Info($"Owner {owner.Name} paid {cost} kamas for adventurer slot {slotNumber}");
                    }

                    logger.Info($"Creating new BotCharacter for {owner.Name} with specific breed {breed} and level {level}...");
                    var adventurer = new BotCharacter(owner, breed, level);

                    if (adventurer == null)
                    {
                        logger.Error("BotCharacter constructor returned null!");
                        return null;
                    }

                    logger.Info($"BotCharacter created successfully: {adventurer.Name} (ID: {adventurer.Id})");

                    AdventurerEquipmentSelector.EnsureEquipped(adventurer, forcedElement);


                    // Store adventurer in owner list
                    if (!m_adventurers.TryGetValue(owner.Id, out var list))
                    {
                        list = new List<BotCharacter>();
                        m_adventurers[owner.Id] = list;
                    }
                    list.Add(adventurer);

                    logger.Info($"Adding adventurer to owner's map...");
                    // Add adventurer to owner's map
                    AddAdventurerToMap(adventurer, owner.Map);

                    logger.Info($"Setting up event handlers...");
                    // Set up event handlers for owner
                    SetupOwnerEventHandlers(owner, adventurer);

                    // Add adventurer to owner's party
                    AddAdventurerToOwnerParty(owner, adventurer);

                    // Success message with cost information
                    var costInfo = $"Coût d'embauche : {cost:N0} kamas.";
                    logger.Info($"Adventurer '{adventurer.Name}' summoned successfully. {costInfo}");

                    logger.Info($"=== SUMMON ADVENTURER WITH BREED & LEVEL SUCCESS in Manager ===");
                    return adventurer;
                }
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in SummonAdventurer with breed: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return null;
            }
        }

        public CompanionActor CreateArenaAdventurerFighter(BotCharacter adventurer, FightTeam team)
        {
            if (adventurer == null)
                throw new ArgumentNullException(nameof(adventurer));

            if (team == null)
                throw new ArgumentNullException(nameof(team));

            AdventurerEquipmentSelector.EnsureEquipped(adventurer, adventurer.ForcedElement);

            var adventurerSpells = adventurer.Spells.GetSpells()
                .Select(cs => new Spell(cs.Template, (byte)cs.CurrentLevel))
                .ToList();
            var id = team.Fight.GetNextContextualId();
            var adventurerFighter = new CompanionActor(adventurer, team, adventurer.Look, adventurerSpells, (byte)adventurer.Id, id)
            {
                ForcedElement = adventurer.ForcedElement,
                IsInManualMode = false
            };

            team.AddFighter(adventurerFighter);
            adventurer.Companion = adventurerFighter;

            logger.Info("[ArenaAdventurer] Added generated adventurer {0} (breed {1}, level {2}) to arena team {3}",
                adventurer.Name, adventurer.BreedId, adventurer.Level, team.Id);

            return adventurerFighter;
        }

        public bool DismissAdventurer(Character owner)
        {
            lock (m_lock)
            {
                if (!m_adventurers.TryGetValue(owner.Id, out var adventurers))
                {
                    return false;
                }

                // Remove adventurers from party first
                foreach (var adventurer in adventurers)
                {
                    RemoveAdventurerFromOwnerParty(adventurer);
                }

                // Remove from map
                foreach (var adventurer in adventurers)
                {
                    RemoveAdventurerFromMap(adventurer);
                }

                // Clean up event handlers (not implemented yet)
                if (adventurers.Count > 0)
                {
                    CleanupOwnerEventHandlers(owner, adventurers[0]);
                }

                // Remove from manager
                m_adventurers.Remove(owner.Id);

                // Dispose adventurers
                foreach (var adventurer in adventurers)
                {
                    adventurer.Dispose();
                }

                owner.SendServerMessage("Vos aventuriers ont été renvoyés.");

                return true;
            }
        }

        /// <summary>
        /// Clears all adventurers for a character during logout (no message sent)
        /// </summary>
        public void ClearAdventurers(Character owner)
        {
            try
            {
                logger.Info($"ClearAdventurers for owner {owner?.Name ?? "NULL"} during logout");

                if (owner == null) return;

                lock (m_lock)
                {
                    if (!m_adventurers.TryGetValue(owner.Id, out var adventurers))
                    {
                        logger.Debug($"No adventurers found for {owner.Name}");
                        return;
                    }

                    logger.Info($"Clearing {adventurers.Count} adventurers for {owner.Name}");

                    // Remove from map and dispose adventurers
                    foreach (var adventurer in adventurers.ToList())
                    {
                        if (adventurer != null && !adventurer.IsDisposed)
                        {
                            logger.Debug($"Clearing adventurer {adventurer.Name}");

                            // Force leave fight if still in combat
                            if (adventurer.IsFighting() && adventurer.Companion != null)
                            {
                                adventurer.Companion.LeaveFight();
                            }

                            // Remove from map
                            RemoveAdventurerFromMap(adventurer);

                            // Dispose adventurer
                            adventurer.Dispose();
                        }
                    }

                    // Remove from manager
                    m_adventurers.Remove(owner.Id);

                    logger.Info($"All adventurers cleared for {owner.Name}");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in ClearAdventurers: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Gère les adventurers après une défaite au combat (respawn au lieu de dismiss)
        /// </summary>
        public void HandleAdventurerDefeat(Character owner)
        {
            try
            {
                logger.Info($"HandleAdventurerDefeat for owner {owner?.Name ?? "NULL"}");

                if (owner == null) return;

                // Utiliser RespawnAdventurersAfterFight pour garder les adventurers en vie
                // mais les faire respawn près du propriétaire
                RespawnAdventurersAfterFight(owner);

                logger.Info($"Adventurers respawned after defeat for {owner.Name}");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in HandleAdventurerDefeat: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Vérifie et restaure les adventurers persistants lors de la reconnexion
        /// </summary>
        public bool TryRestorePersistentAdventurers(Character owner)
        {
            try
            {
                if (owner == null)
                {
                    logger.Error("TryRestorePersistentAdventurers called with null owner!");
                    return false;
                }

                logger.Info($"TryRestorePersistentAdventurers for {owner.Name}");

                var persistenceManager = AdventurerPersistenceManager.Instance;

                if (!persistenceManager.HasPersistentAdventurers(owner))
                {
                    logger.Debug($"No persistent adventurers to restore for {owner.Name}");
                    return false;
                }

                // Restaurer les adventurers
                var restoredAdventurers = persistenceManager.RestoreAdventurers(owner);

                if (restoredAdventurers.Any())
                {
                    owner.SendServerMessage($"Vos {restoredAdventurers.Count} aventuriers ont attendu votre retour !", System.Drawing.Color.Green);
                    logger.Info($"Successfully restored {restoredAdventurers.Count} adventurers for {owner.Name}");
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in TryRestorePersistentAdventurers for {owner?.Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        private void AddAdventurerToMap(BotCharacter adventurer, Map map)
        {
            try
            {
                logger.Info($"AddAdventurerToMap: adventurer={adventurer?.Name ?? "NULL"}, map={map?.Id ?? -1}");

                if (adventurer == null)
                {
                    logger.Error("AddAdventurerToMap called with null adventurer!");
                    return;
                }

                if (map == null)
                {
                    logger.Error("AddAdventurerToMap called with null map!");
                    return;
                }

                if (adventurer.Owner == null)
                {
                    logger.Error("Adventurer has null owner!");
                    return;
                }

                // Find a suitable formation cell near the owner
                var ownerCell = adventurer.Owner.Cell;
                logger.Info($"Owner cell: {ownerCell?.Id ?? -1}");

                var index = GetAdventurerIndex(adventurer.Owner, adventurer);
                if (index < 0)
                    index = 0;

                var targetCell = FindSuitableCell(map, ownerCell, adventurer.Owner.Direction, index);
                logger.Info($"Target cell found: {targetCell?.Id ?? -1}");

                if (targetCell != null)
                {
                    logger.Info($"Teleporting adventurer to map {map.Id}, cell {targetCell.Id}");

                    // A cross-map Teleport registers the actor asynchronously in
                    // the destination map context: entering synchronously here
                    // would add the actor twice ("Map already contains actor").
                    // Only a same-map Teleport (MoveInstant, no Enter) with a
                    // dangling registration needs an explicit Enter.
                    var wasOnSameMap = adventurer.Map == map;
                    var wasRegistered = wasOnSameMap && map.IsActor(adventurer);
                    adventurer.Teleport(new ObjectPosition(map, targetCell, adventurer.Owner.Direction));

                    if (wasOnSameMap && !wasRegistered && !map.IsActor(adventurer))
                    {
                        map.Enter(adventurer);
                    }

                    // Ensure adventurer is registered globally for chat/lookup
                    if (!adventurer.IsInWorld)
                    {
                        World.Instance.Enter(adventurer);
                    }

                    logger.Info($"Adventurer successfully added to map");
                }
                else
                {
                    logger.Error("No suitable cell found for adventurer!");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in AddAdventurerToMap: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        private void RemoveAdventurerFromMap(BotCharacter adventurer)
        {
            if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
            {
                adventurer.Map.Leave(adventurer);
            }
            // Ensure adventurer is removed from the global registry as well,
            // but only when it is actually registered (Leave throws otherwise).
            if (adventurer.IsInWorld)
            {
                World.Instance.Leave(adventurer);
            }

            logger.Debug($"[ADVENTURER] Adventurer {adventurer.Id} ({adventurer.Name}) removed from map");
        }

        private Cell FindSuitableCell(Map map, Cell ownerCell, DirectionsEnum ownerDirection, int adventurerIndex)
        {
            try
            {
                logger.Debug($"FindSuitableCell: map={map?.Id ?? -1}, ownerCell={ownerCell?.Id ?? -1}, index={adventurerIndex}");

                if (map == null)
                {
                    logger.Error("FindSuitableCell called with null map!");
                    return null;
                }

                if (ownerCell == null)
                {
                    logger.Error("FindSuitableCell called with null ownerCell!");
                    return null;
                }

                var reserved = new HashSet<short>();
                Func<short, bool> available = cellId =>
                {
                    if (cellId == ownerCell.Id)
                        return false;
                    var cell = map.GetCell(cellId);
                    return cell != null && cell.Walkable && !cell.NonWalkableDuringRP && map.IsCellFree(cellId);
                };

                var targetId = AdventurerMapFollowPlacement.ResolveBattalionCell(
                    ownerCell.Id, ownerDirection, adventurerIndex, available, reserved);

                if (!targetId.HasValue)
                {
                    targetId = AdventurerMapFollowPlacement.ResolveCrownCell(
                        ownerCell.Id, adventurerIndex, available, reserved);
                }

                if (targetId.HasValue)
                {
                    var result = map.GetCell(targetId.Value);
                    logger.Debug($"Final target cell: {result?.Id ?? -1}");
                    return result;
                }

                logger.Debug("No formation cell available, falling back to adjacent walkable cell");
                var ownerPoint = MapPoint.GetPoint(ownerCell);
                if (ownerPoint == null)
                    return null;

                return ownerPoint.GetAdjacentCells()
                    .Select(pt => map.GetCell(pt.CellId))
                    .FirstOrDefault(c => c != null && c.Walkable && !c.NonWalkableDuringRP && map.IsCellFree(c.Id));
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in FindSuitableCell: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return null;
            }
        }

        private void SetupOwnerEventHandlers(Character owner, BotCharacter adventurer)
        {
            owner.EnterMap += (actor, map) => OnOwnerEnterMap(adventurer, map);
            owner.StartMoving += (actor, path) => OnOwnerStartMoving(adventurer, path);
            owner.StopMoving += (actor, path, canceled) => OnOwnerStopMoving(adventurer, path, canceled);
            owner.EnterFight += (fighter) => OnOwnerEnterFight(adventurer, fighter);
            // NOTE: FightEnded event is handled by CharacterFighter.OnLeft() to avoid duplicate processing
            // owner.FightEnded += (character, fighter) => OnOwnerFightEnded(adventurer, fighter);
            // Character.PerformLoggout owns adventurer persistence and cleanup. Doing it again from
            // LoggedOut races the logout path and can persist/clear the same adventurer twice.
        }

        private void CleanupOwnerEventHandlers(Character owner, BotCharacter adventurer)
        {
            // Note: In a real implementation, we would need to properly unsubscribe from events
            // For now, the adventurer disposal will handle cleanup
        }

        private void OnOwnerEnterMap(BotCharacter adventurer, Map map)
        {
            if (adventurer != null && !adventurer.IsDisposed)
            {
                // Execute adventurer teleportation asynchronously to avoid blocking owner's map change
                System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        // Wait for owner to fully complete map change
                        await System.Threading.Tasks.Task.Delay(100);

                        // Ensure owner has changed map and adventurer is still valid
                        if (adventurer.IsDisposed || adventurer.Owner?.Map != map)
                            return;

                        // Skip if adventurer is already on the correct map
                        if (adventurer.Map == map)
                        {
                            logger.Debug($"Adventurer {adventurer.Name} already on target map {map.Id}, skipping teleportation");
                            return;
                        }

                        // Skip if adventurer is in fight (will be handled after fight ends)
                        if (adventurer.IsFighting())
                        {
                            logger.Debug($"Adventurer {adventurer.Name} is in fight, skipping map change");
                            return;
                        }

                        // Remove adventurer from old map
                        RemoveAdventurerFromMap(adventurer);

                        // Add adventurer to new map
                        AddAdventurerToMap(adventurer, map);

                        // Teleport adventurer to owner
                        adventurer.TeleportToOwner();

                        logger.Debug($"Adventurer {adventurer.Name} successfully moved to map {map.Id}");
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Error moving adventurer {adventurer.Name} to owner's map: {ex.Message}");
                    }
                });
            }
        }

        private void OnOwnerStartMoving(BotCharacter adventurer, Path path)
        {
            // Désactiver le suivi automatique pendant le mouvement pour éviter le spam
            // Les adventurers se repositionneront automatiquement quand le propriétaire s'arrêtera
        }

        private void OnOwnerStopMoving(BotCharacter adventurer, Path path, bool canceled)
        {
            if (adventurer == null || adventurer.IsDisposed || adventurer.Map != adventurer.Owner?.Map)
                return;

            try
            {
                // Disable automatic repositioning to prevent message spam
                // Adventurers will stay in place until map change
                logger.Debug($"Owner stopped moving, adventurer {adventurer.Name} staying in place to prevent spam");
                // adventurer.FollowOwner(); // Commented out to prevent spam
            }
            catch (Exception ex)
            {
                logger.Error($"Error in OnOwnerStopMoving for adventurer {adventurer.Name}: {ex.Message}");
            }
        }

        private void OnOwnerEnterFight(BotCharacter adventurer, CharacterFighter ownerFighter)
        {
            if (adventurer == null || adventurer.IsDisposed)
                return;

            if (ownerFighter?.Team != null && !ownerFighter.Team.AllowAutomaticCompanion)
                return;

            // In adventurer duel mode, other adventurers must NOT auto-join
            if (ownerFighter?.Fight is FightDuel duel && duel.IsAdventurerDuel)
                return;

            // Kolizeum adventurer matches generate their own temporary team adventurers.
            // Persistent roleplay adventurers must not stack on top of that arena roster.
            if (ownerFighter?.Fight?.FightType == FightTypeEnum.FIGHT_TYPE_PVP_ARENA)
                return;

            // PVP bounty fights are 1v1 - adventurers must not auto-join.
            if (ownerFighter?.Fight is FightAgression agression &&
                agression.DefendersTeam.Fighters.Any(f =>
                    f is CharacterFighter cf &&
                    cf.Character is Game.Bounties.BountyPvpTargetBot &&
                    ((Game.Bounties.BountyPvpTargetBot)cf.Character).BountyOwnerId == adventurer.Owner?.Id))
                return;

            try
            {
                logger.Info($"[AdventurerFight] OwnerEnterFight for adventurer {adventurer.Name} (ID:{adventurer.Id}) | IsFighting:{adventurer.IsFighting()} | AdventurerNull:{(adventurer.Companion == null)}");

                // If the adventurer is already in a fight, just ensure it's the same fight and set ready
                if (adventurer.IsFighting())
                {
                    if (adventurer.Companion?.Fight == ownerFighter?.Fight)
                    {
                        logger.Info("[AdventurerFight] Adventurer already present in the same fight, toggling ready state");
                        adventurer.Companion.ToggleReady(true);
                    }
                    else
                    {
                        logger.Warn("[AdventurerFight] Adventurer is flagged as fighting in another fight, skipping join");
                    }
                    return;
                }

                var team = ownerFighter?.Team;
                if (team == null)
                    return;

                // Avoid overflow – stop if team cannot accept more fighters
                if (team.IsFull())
                    return;

                // Remove adventurer from world/map before entering fight
                // Preserve map reference for fighter positioning
                var previousMap = adventurer.Map;

                // Stop movement before entering fight
                if (adventurer.IsInMovement)
                    adventurer.StopMove();

                // Create CompanionActor fighter FIRST (needs Map reference intact) - Uses AI system
                AdventurerEquipmentSelector.EnsureEquipped(adventurer, adventurer.ForcedElement);
                var adventurerSpells = adventurer.Spells.GetSpells().Select(cs => new Spell(cs.Template, (byte)cs.CurrentLevel)).ToList();
                var id = team.Fight.GetNextContextualId();
                var adventurerFighter = new CompanionActor(adventurer, team, adventurer.Look, adventurerSpells, (byte)adventurer.Id, id);
                adventurerFighter.ForcedElement = adventurer.ForcedElement;
                // Apply manual mode preference from the BotCharacter
                adventurerFighter.IsInManualMode = adventurer.AdventurerManualMode;
                team.AddFighter(adventurerFighter);

                // Now safely leave the world/map so the role-play actor disappears
                adventurer.NextMap = previousMap;
                previousMap?.Leave(adventurer);

                // Link fighter back to adventurer via the Adventurer property
                adventurer.Companion = adventurerFighter;
                // Note: CompanionActor handles its own lifecycle, no need to call OnEnterFight like CharacterFighter

                // Mark adventurer ready immediately (CompanionActor extends NamedFighter which has ready state handling)
                // CompanionActor handles its own readiness through the AI system
                logger.Info("[AdventurerFight] Adventurer fighter created and ready");
            }
            catch (Exception ex)
            {
                logger.Error($"Error while adding adventurer to fight: {ex.Message}");
                logger.Error($"[AdventurerFight] Post-error status for {adventurer.Name} | AdventurerNull:{(adventurer.Companion == null)} | IsFighting:{adventurer.IsFighting()}");
            }
        }

        private void OnOwnerFightEnded(BotCharacter adventurer, CharacterFighter ownerFighter)
        {
            if (adventurer != null && !adventurer.IsDisposed)
            {
                // Avoid duplicate calls - only handle if the adventurer is actually still in fight
                if (!adventurer.IsFighting())
                {
                    logger.Debug($"[AdventurerFight] OnOwnerFightEnded for adventurer {adventurer.Name} - already out of fight, skipping");
                    return;
                }

                // Use Task.Run to execute adventurer post-fight handling asynchronously
                // This prevents blocking the owner's post-fight actions
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        logger.Info($"[AdventurerFight] OnOwnerFightEnded for adventurer {adventurer.Name} (ID:{adventurer.Id})");

                        // Ensure adventurer leaves fight if still in combat
                        if (adventurer.IsFighting() && adventurer.Companion != null)
                        {
                            logger.Info($"[AdventurerFight] Adventurer still in fight, forcing leave");
                            adventurer.Companion.LeaveFight();
                        }

                        // Force RejoinMap to properly reset Adventurer property and exit combat state
                        adventurer.RejoinMap();

                        // Wait a moment for fight cleanup
                        System.Threading.Thread.Sleep(500);

                        // Now teleport adventurer back to owner after fight
                        adventurer.TeleportToOwner();

                        // Force refresh adventurer visibility on the map
                        if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
                        {
                            adventurer.Map.Refresh(adventurer);
                            logger.Info($"Adventurer {adventurer.Name} visibility refreshed after fight");
                        }

                        // Re-register owner events to ensure following behavior works after fight
                        adventurer.ReregisterOwnerEvents();

                        logger.Info($"[AdventurerFight] Adventurer {adventurer.Name} teleported back to owner and following reactivated");
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Error handling adventurer post-fight: {ex.Message}");
                        logger.Error($"Stack trace: {ex.StackTrace}");
                    }
                });
            }
        }

        /// <summary>
        /// Adds a adventurer to the owner's party, creating a new party if needed
        /// </summary>
        private void AddAdventurerToOwnerParty(Character owner, BotCharacter adventurer)
        {
            try
            {
                logger.Info($"[PARTY] Adding adventurer {adventurer.Name} to owner {owner.Name}'s party");

                if (owner == null || adventurer == null)
                {
                    logger.Error("[PARTY] Owner or adventurer is null");
                    return;
                }

                var partyManager = PartyManager.Instance;
                if (partyManager == null)
                {
                    logger.Error("[PARTY] PartyManager.Instance is null");
                    return;
                }

                var ownerParty = owner.Party;

                if (ownerParty != null)
                {
                    if (ownerParty.IsMember(adventurer))
                    {
                        logger.Info($"[PARTY] Adventurer {adventurer.Name} already in party {ownerParty.Id}");
                        return;
                    }

                    if (adventurer.EnterParty(ownerParty))
                    {
                        logger.Info($"[PARTY] Adventurer {adventurer.Name} added to existing party {ownerParty.Id}");
                        logger.Info($"[PARTY] Existing party {ownerParty.Id} members: {string.Join(",", ownerParty.Members.Select(x => x.Id))}");

                        if (owner.Client != null)
                            PartyHandler.SendPartyJoinMessage(owner.Client, ownerParty);

                        SendAdventurerElementMessage(adventurer);
                    }
                    else
                    {
                        logger.Warn($"[PARTY] Failed to add adventurer {adventurer.Name} to existing party {ownerParty.Id}");
                    }

                    return;
                }

                var newParty = partyManager.CreateClassical();
                if (newParty == null)
                {
                    logger.Error("[PARTY] Failed to create new party");
                    return;
                }

                if (!owner.EnterParty(newParty))
                {
                    logger.Warn($"[PARTY] Failed to register owner {owner.Name} into new party {newParty.Id}");
                    return;
                }

                logger.Info($"[PARTY] Owner {owner.Name} added as leader to new party {newParty.Id}");

                if (adventurer.EnterParty(newParty))
                {
                    logger.Info($"[PARTY] Adventurer {adventurer.Name} added to new party {newParty.Id}");
                    logger.Info($"[PARTY] New party {newParty.Id} members: {string.Join(",", newParty.Members.Select(x => x.Id))}");

                    if (owner.Client != null)
                        PartyHandler.SendPartyJoinMessage(owner.Client, newParty);

                    SendAdventurerElementMessage(adventurer);
                }
                else
                {
                    logger.Warn($"[PARTY] Failed to add adventurer {adventurer.Name} to new party {newParty.Id}");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"[PARTY] Exception in AddAdventurerToOwnerParty: {ex.Message}");
                logger.Error($"[PARTY] Stack trace: {ex.StackTrace}");
            }
        }

        private void SendAdventurerElementMessage(BotCharacter adventurer)
        {
            try
            {
                if (adventurer?.Party == null)
                    return;

                var element = adventurer.ForcedElement ?? GetDominantElementFromStats(adventurer);
                var breedName = adventurer.BreedId.ToString();
                var elementName = GetElementFrenchName(element);
                var message = $"Yo, j'suis un {breedName} {elementName} !";

                var sent = new HashSet<WorldClient>();
                adventurer.Party.ForEach(member =>
                {
                    if (!sent.Add(member.Client))
                        return;
                    ChatHandler.SendChatServerMessage(member.Client, adventurer,
                        ChatActivableChannelsEnum.CHANNEL_PARTY, message);
                });
            }
            catch (Exception ex)
            {
                logger.Error($"[PARTY] Exception in SendAdventurerElementMessage: {ex.Message}");
            }
        }

        private static ElementType GetDominantElementFromStats(BotCharacter adventurer)
        {
            var stats = new Dictionary<ElementType, int>
            {
                { ElementType.Fire, adventurer.Stats[PlayerFields.Intelligence].TotalSafe },
                { ElementType.Water, adventurer.Stats[PlayerFields.Chance].TotalSafe },
                { ElementType.Earth, adventurer.Stats[PlayerFields.Strength].TotalSafe },
                { ElementType.Air, adventurer.Stats[PlayerFields.Agility].TotalSafe },
            };

            var best = stats.OrderByDescending(kv => kv.Value)
                           .ThenBy(kv => kv.Key)
                           .First();
            return best.Key;
        }

        private static string GetElementFrenchName(ElementType element)
        {
            if (element == ElementType.Fire)
                return "Feu";
            if (element == ElementType.Water)
                return "Eau";
            if (element == ElementType.Earth)
                return "Terre";
            if (element == ElementType.Air)
                return "Air";
            if (element == ElementType.Neutral)
                return "Neutre";
            return element.ToString();
        }

        /// <summary>
        /// Removes a adventurer from the owner's party
        /// </summary>
        private void RemoveAdventurerFromOwnerParty(BotCharacter adventurer)
        {
            try
            {
                logger.Info($"[PARTY] Removing adventurer {adventurer.Name} from party");

                if (adventurer == null)
                {
                    logger.Error("[PARTY] Adventurer is null");
                    return;
                }

                if (adventurer.IsInParty())
                {
                    var party = adventurer.GetParty(PartyTypeEnum.PARTY_TYPE_CLASSICAL);
                    if (party != null)
                    {
                        party.RemoveMember(adventurer);
                        logger.Info($"[PARTY] Adventurer {adventurer.Name} removed from party {party.Id}");
                    }
                    else
                    {
                        logger.Warn($"[PARTY] Adventurer {adventurer.Name} is in party but GetParty returned null");
                    }
                }
                else
                {
                    logger.Debug($"[PARTY] Adventurer {adventurer.Name} is not in a party");
                }
            }
            catch (Exception ex)
            {
                logger.Error($"[PARTY] Exception in RemoveAdventurerFromOwnerParty: {ex.Message}");
                logger.Error($"[PARTY] Stack trace: {ex.StackTrace}");
            }
        }

        public void Dispose()
        {
            lock (m_lock)
            {
                foreach (var adventurers in m_adventurers.Values)
                {
                    foreach (var adventurer in adventurers)
                    {
                        RemoveAdventurerFromMap(adventurer);
                        adventurer.Dispose();
                    }
                }
                m_adventurers.Clear();
            }

            m_taskPool?.Stop();
        }
    }
}
