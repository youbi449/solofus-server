using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Enums.Custom;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Breeds;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Core.Mathematics;
using NLog;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Game.Population;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Characters
{
    public class BotCharacter : Character
    {
        private new static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private Character m_owner;
        private bool m_progressionEquipmentRefreshPending;
        private DirectionsEnum? m_pendingFormationFacing;
        private static int s_botIdCounter = 100000;
        
        public Character Owner => m_owner;

        public bool IsArenaGeneratedAdventurer
        {
            get;
            set;
        }

        // Manual control preference for this companion (applies during fights)
        public bool AdventurerManualMode { get; set; }
        public bool AdventurerDebugMode { get; set; }
        public bool AdventurerStepMode { get; set; }
        public ElementType? ForcedElement { get; set; }
        public bool IsPopulationCombatant { get; private set; }
        
        // Override Account property to handle null client
        public new AccountData Account
        {
            get 
            {
                if (Client != null)
                    return Client.Account;
                
                // For bot characters, return a dummy account or owner's account
                return m_owner?.Account;
            }
        }
        
        // Override WorldAccount property to handle null client
        public new WorldAccount WorldAccount
        {
            get 
            {
                if (Client != null)
                    return Client.WorldAccount;
                
                // For bot characters, return owner's world account
                return m_owner?.WorldAccount;
            }
        }
        
        // Override UserGroup property to handle null client
        public new UserGroup UserGroup
        {
            get 
            {
                if (Client != null)
                    return Client.UserGroup;
                
                // For bot characters, return owner's user group
                return m_owner?.UserGroup;
            }
        }
        
        // Override Name property to handle null client
        public override string Name
        {
            get
            {
                return Record.Name;
            }
            protected set
            {
                Record.Name = value;
                base.Name = value;
            }
        }
        
        // Pass owner's client to the base Character constructor so the bot shares the same WorldClient.
        public BotCharacter(Character owner, PlayableBreedEnum? forcedBreed = null) : base(CreateBotRecord(owner, forcedBreed), owner?.Client)
        {
            try
            {
                logger.Info($"=== CREATING BOT CHARACTER for {owner?.Name ?? "NULL"} ===");
                
                if (owner == null)
                {
                    logger.Error("BotCharacter constructor called with null owner!");
                    throw new ArgumentNullException(nameof(owner));
                }
                
                m_owner = owner;
                logger.Info($"Owner set successfully: {m_owner.Name} (ID: {m_owner.Id})");
                
                // Check initial state after base constructor
                logger.Info($"After base constructor - Breed: {(Breed != null ? Breed.Id.ToString() : "NULL")}, Status: {(Status != null ? Status.StatusId.ToString() : "NULL")}");
                
                logger.Info("Initializing bot character...");
                InitializeBotCharacter();

                // Check state after initialization
                logger.Info($"After InitializeBotCharacter - Breed: {(Breed != null ? Breed.Id.ToString() : "NULL")}, Status: {(Status != null ? Status.StatusId.ToString() : "NULL")}");

                // subscribe to owner's movement & position events so the bot can follow
                RegisterOwnerEvents();
                
                logger.Info($"=== BOT CHARACTER CREATED SUCCESSFULLY: {Name} (ID: {Id}) ===");
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in BotCharacter constructor: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }

        // New constructor with level parameter for NPC AdventurerReply system
        public BotCharacter(Character owner, PlayableBreedEnum breed, ushort level) : base(CreateBotRecord(owner, breed, level), owner?.Client)
        {
            try
            {
                logger.Info($"=== CREATING BOT CHARACTER WITH LEVEL for {owner?.Name ?? "NULL"} ===");

                if (owner == null)
                {
                    logger.Error("BotCharacter constructor with level called with null owner!");
                    throw new ArgumentNullException(nameof(owner));
                }

                m_owner = owner;
                logger.Info($"Owner set successfully: {m_owner.Name} (ID: {m_owner.Id})");
                logger.Info($"Forced breed: {breed}, Level: {level}");

                // Check initial state after base constructor
                logger.Info($"After base constructor - Breed: {(Breed != null ? Breed.Id.ToString() : "NULL")}, Status: {(Status != null ? Status.StatusId.ToString() : "NULL")}");

                logger.Info("Initializing bot character...");
                InitializeBotCharacter();

                // Check state after initialization
                logger.Info($"After InitializeBotCharacter - Breed: {(Breed != null ? Breed.Id.ToString() : "NULL")}, Status: {(Status != null ? Status.StatusId.ToString() : "NULL")}");

                // subscribe to owner's movement & position events so the bot can follow
                RegisterOwnerEvents();

                logger.Info($"=== BOT CHARACTER WITH LEVEL CREATED SUCCESSFULLY: {Name} (ID: {Id}) ===");
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in BotCharacter constructor with level: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }

        private BotCharacter(PopulationCharacter source)
            : base(CreatePopulationBotRecord(source), null)
        {
            m_owner = null;
            ForcedElement = source.PreferredElement;
            IsPopulationCombatant = true;

            InitializeBotCharacter();

            // Keep the exact roleplay identity while equipping real combat stats.
            DefaultLook = source.Look.Clone();
            AdventurerEquipmentSelector.EnsureEquipped(this, ForcedElement);
        }

        public static BotCharacter CreatePopulationCombatant(PopulationCharacter source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (source.Map == null || source.Cell == null)
                throw new InvalidOperationException("Population combatant needs a valid map position.");

            return new BotCharacter(source);
        }

        // Registers listeners on the owner to keep the companion in sync (movement & map changes)
        private void RegisterOwnerEvents()
        {
            try
            {
                if (m_owner == null)
                    return;

                // ensure we are not double-subscribing
                UnregisterOwnerEvents();

                m_owner.StartMoving += OnOwnerStartMoving;
                m_owner.StopMoving += OnOwnerStopMoving;
                m_owner.PositionChanged += OnOwnerPositionChanged;
                m_owner.LevelChanged += OnOwnerLevelChanged;
                StopMoving += OnSelfStopMoving;
                logger.Debug("BotCharacter: Registered owner follow events");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in RegisterOwnerEvents: {ex.Message}");
            }
        }

        // Public method to re-register owner events (used after combat)
        public void ReregisterOwnerEvents()
        {
            try
            {
                logger.Debug($"ReregisterOwnerEvents called for {Name}");
                RegisterOwnerEvents();
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in ReregisterOwnerEvents: {ex.Message}");
            }
        }

        // Unregister listeners when disposing / re-assigning owner
        protected void UnregisterOwnerEvents()
        {
            try
            {
                if (m_owner == null)
                    return;

                m_owner.StartMoving -= OnOwnerStartMoving;
                m_owner.StopMoving -= OnOwnerStopMoving;
                m_owner.PositionChanged -= OnOwnerPositionChanged;
                m_owner.LevelChanged -= OnOwnerLevelChanged;
                StopMoving -= OnSelfStopMoving;
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in UnregisterOwnerEvents: {ex.Message}");
            }
        }

        public override void OnEnterMap(Map map)
        {
            // BotCharacter shares its owner's WorldClient. Do not run Character.OnEnterMap here:
            // it sends CurrentMapMessage and movement replay packets, which would switch the
            // owner's client context to the companion's map during teleports.
            if (LastMap == null || LastMap.SubArea != map.SubArea)
                OnChangeSubArea(map.SubArea);
        }

        // Handler: replicate the owner movement using pathfinding so companion moves simultaneously
        private void OnOwnerStartMoving(ContextActor actor, Path path)
        {
            try
            {
                if (actor != m_owner || path == null || path.EndCell == null)
                    return;

                // Cancel idle formation if the owner starts moving again.
                m_pendingFormationFacing = null;

                var manager = AdventurerManager.Instance;
                int index = manager?.GetAdventurerIndex(m_owner, this) ?? 0;
                if (index < 0)
                    index = 0;
                int delayMs = (index + 1) * 350;

                var destinationCellId = path.EndCell.Id;

                System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(delayMs);

                        if (IsDisposed || m_owner == null)
                            return;

                        if (Map != m_owner.Map)
                        {
                            TeleportToOwner();
                            return;
                        }

                        if (IsMoving())
                            StopMove();

                        var targetCellId = ResolveOwnFollowCell(destinationCellId, crown: true);
                        if (!targetCellId.HasValue)
                            return;

                        if (Cell != null && Cell.Id == targetCellId.Value)
                            return;

                        var pathfinder = new Pathfinder(Map.CellsInfoProvider);
                        var newPath = pathfinder.FindPath(Cell.Id, targetCellId.Value, true);

                        if (newPath == null || newPath.IsEmpty())
                            return;

                        StartMove(newPath);
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Exception in OnOwnerStartMoving async task: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in OnOwnerStartMoving: {ex.Message}");
            }
        }

        private void OnOwnerStopMoving(ContextActor actor, Path path, bool canceled)
        {
            try
            {
                if (actor != m_owner || canceled)
                    return;

                if (IsDisposed || m_owner == null || Map != m_owner.Map || IsFighting())
                    return;

                var manager = AdventurerManager.Instance;
                int index = manager?.GetAdventurerIndex(m_owner, this) ?? 0;
                if (index < 0)
                    index = 0;
                int delayMs = (index + 1) * 350;

                System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(delayMs);

                        if (IsDisposed || m_owner == null || Map != m_owner.Map || IsFighting())
                            return;

                        // Owner moved again while we were waiting.
                        if (m_owner.IsMoving())
                            return;

                        ApplyBattalionFormation(walk: true);
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Exception in OnOwnerStopMoving async task: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in OnOwnerStopMoving: {ex.Message}");
            }
        }

        private void OnSelfStopMoving(ContextActor actor, Path path, bool canceled)
        {
            if (actor != this || !m_pendingFormationFacing.HasValue)
                return;

            var facing = m_pendingFormationFacing.Value;
            m_pendingFormationFacing = null;
            if (!canceled)
                Direction = facing;
        }

        // Handler: if owner was teleported / changed map, instantly bring the companion too
        private void OnOwnerPositionChanged(ContextActor actor, ObjectPosition position)
        {
            try
            {
                if (actor != m_owner)
                    return;

                // If maps differ, simply teleport companion to owner
                if (Map != position.Map)
                {
                    TeleportToOwner();
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in OnOwnerPositionChanged: {ex.Message}");
            }
        }
        
        private static CharacterRecord CreateBotRecord(Character owner, PlayableBreedEnum? forcedBreed = null)
        {
            try
            {
                logger.Info($"=== CREATING BOT RECORD for {owner?.Name ?? "NULL"} ===");
                
                if (owner == null)
                {
                    logger.Error("CreateBotRecord called with null owner!");
                    throw new ArgumentNullException(nameof(owner));
                }
                
                logger.Info($"Owner details - Name: {owner.Name}, ID: {owner.Id}, Level: {owner.Level}");
                logger.Info($"Owner Map: {owner.Map?.Id ?? -1}, Cell: {owner.Cell?.Id ?? -1}");
                logger.Info($"Owner Account: {owner.Account?.Id ?? -1}");
                
                // Choose the forced breed if provided and valid, otherwise pick a random one
                // var selectedBreed = forcedBreed.HasValue && BreedManager.Instance?.GetBreed(forcedBreed.Value) != null
                //     ? forcedBreed.Value
                //     : GetRandomBreed();
                PlayableBreedEnum selectedBreed;
                if (forcedBreed.HasValue && BreedManager.Instance?.GetBreed(forcedBreed.Value) != null)
                {
                    selectedBreed = forcedBreed.Value;
                }
                else
                {
                    var availableBreeds = BreedManager.AvailableBreeds
                        .Where(b => BreedManager.Instance?.GetBreed(b) != null)
                        .ToList();

                    if (availableBreeds.Count == 0)
                    {
                        logger.Error("No available breeds found. Fallback to Feca");
                        selectedBreed = PlayableBreedEnum.Feca;
                    }
                    else
                    {
                        var random = new Random();
                        selectedBreed = availableBreeds[random.Next(0, availableBreeds.Count)];
                    }
                }
                logger.Info($"Breed selected: {selectedBreed}");
                
                var botId = s_botIdCounter++;
                logger.Info($"Bot ID assigned: {botId}");

                string elementSuffix = null;
                var baseName = GenerateUniqueAdventurerName();
                var finalName = string.IsNullOrWhiteSpace(elementSuffix) ? baseName : $"{baseName} {elementSuffix}";
                // S'assurer que le nom final (avec suffixe) est unique
                while (World.Instance.GetCharacters(c => string.Equals(c.Name, finalName, StringComparison.OrdinalIgnoreCase)).Any())
                {
                    baseName = GenerateUniqueAdventurerName();
                    finalName = string.IsNullOrWhiteSpace(elementSuffix) ? baseName : $"{baseName} {elementSuffix}";
                }

                var breedInfo = BreedManager.Instance?.GetBreed(selectedBreed);
                
                var record = new CharacterRecord
                {
                    Id = botId,
                    Name = finalName,
                    Breed = selectedBreed,
                    Sex = new Random().Next(0, 2) == 1 ? SexTypeEnum.SEX_MALE : SexTypeEnum.SEX_FEMALE,
                    Experience = owner.Experience,
                    StatsPoints = 0,
                    SpellsPoints = 0,
                    Energy = 10000,
                    MapId = owner.Map?.Id ?? 0,
                    CellId = owner.Cell?.Id ?? 0,
                    Direction = owner.Direction,
                    // Ensure the bot starts with a realistic prospecting value so it can properly generate loot
                    Prospection = breedInfo?.StartProspection ?? 100,
                    Head = 1, // Default head

                    AccountId = owner.Account?.Id ?? 0,
                    Kamas = 0,

                    Emotes = new List<EmotesEnum>(),
                    Titles = new List<short>(),
                    Ornaments = new List<short>(),
                    SmileyPacks = new List<SmileyPacksEnum>(),
                    FinishMoves = new List<FinishMove>(),
                    CreationDate = DateTime.Now,
                    LastUsage = DateTime.Now,
                    VipB = false,
                    VipS = false,
                    VipG = false,
                    VipD = false
                };
                
                logger.Info($"Bot record created successfully: {record.Name} (ID: {record.Id}, Breed: {record.Breed})");
                return record;
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in CreateBotRecord: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }

        private void OnOwnerLevelChanged(Character character, ushort currentLevel, int difference)
        {
            if (character != m_owner || IsDisposed)
                return;

            try
            {
                SyncProgressionWithOwner();
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in OnOwnerLevelChanged for {Name}: {ex.Message}");
            }
        }

        private void SyncProgressionWithOwner()
        {
            if (m_owner == null || Record == null)
                return;

            var previousLevel = Level;
            Record.Experience = Math.Max(0, m_owner.Experience);
            SyncLevelBoundsFromRecordExperience();

            InitializeBotStats(ForcedElement);
            InitializeBotSpells();

            if (IsInFight())
            {
                // Inventory changes are unsafe while the fight actor still exists.
                m_progressionEquipmentRefreshPending = true;
            }
            else
            {
                AdventurerEquipmentSelector.EnsureEquipped(this, ForcedElement);
                m_progressionEquipmentRefreshPending = false;
            }

            RefreshStats();
            RefreshPartyMemberAfterLevelSync(previousLevel);

            if (!IsInFight())
                RefreshActor();

            logger.Debug($"BotCharacter {Name} synced to owner level {Level} ({Experience} XP)");
        }

        private static CharacterRecord CreatePopulationBotRecord(PopulationCharacter source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var breed = (PlayableBreedEnum)source.BreedId;
            var breedInfo = BreedManager.Instance.GetBreed(breed);
            var botId = s_botIdCounter++;

            return new CharacterRecord
            {
                Id = botId,
                Name = source.Name,
                Breed = breed,
                Sex = source.Sex,
                Experience = ExperienceManager.Instance.GetCharacterLevelExperience(source.Level),
                StatsPoints = 0,
                SpellsPoints = 0,
                Energy = 10000,
                MapId = source.Map.Id,
                CellId = source.Cell.Id,
                Direction = source.Direction,
                Prospection = breedInfo?.StartProspection ?? 100,
                Head = 1,
                AccountId = 0,
                Kamas = 0,
                Emotes = new List<EmotesEnum>(),
                Titles = new List<short>(),
                Ornaments = new List<short>(),
                SmileyPacks = new List<SmileyPacksEnum>(),
                FinishMoves = new List<FinishMove>(),
                CreationDate = DateTime.Now,
                LastUsage = DateTime.Now,
                VipB = false,
                VipS = false,
                VipG = false,
                VipD = false
            };
        }

        // New CreateBotRecord overload with specific level for NPC AdventurerReply system
        private static CharacterRecord CreateBotRecord(Character owner, PlayableBreedEnum forcedBreed, ushort level)
        {
            try
            {
                logger.Info($"=== CREATING BOT RECORD WITH LEVEL for {owner?.Name ?? "NULL"} ===");

                if (owner == null)
                {
                    logger.Error("CreateBotRecord with level called with null owner!");
                    throw new ArgumentNullException(nameof(owner));
                }

                logger.Info($"Owner details - Name: {owner.Name}, ID: {owner.Id}");
                logger.Info($"Forced breed: {forcedBreed}, Level: {level}");
                logger.Info($"Owner Map: {owner.Map?.Id ?? -1}, Cell: {owner.Cell?.Id ?? -1}");
                logger.Info($"Owner Account: {owner.Account?.Id ?? -1}");

                // Use the forced breed directly since it's specified
                var selectedBreed = forcedBreed;
                logger.Info($"Breed selected: {selectedBreed}");

                var botId = s_botIdCounter++;
                logger.Info($"Bot ID assigned: {botId}");

                string elementSuffix = null;

                // Build the final companion name using the same system as original constructor
                var baseName = GenerateUniqueAdventurerName();
                var finalName = string.IsNullOrWhiteSpace(elementSuffix) ? baseName : $"{baseName} {elementSuffix}";

                // Get breed info
                var breedInfo = BreedManager.Instance.GetBreed(selectedBreed);

                var record = new CharacterRecord
                {
                    Id = botId,
                    Name = finalName,
                    Breed = selectedBreed,
                    Sex = new Random().Next(0, 2) == 1 ? SexTypeEnum.SEX_MALE : SexTypeEnum.SEX_FEMALE,
                    Experience = ExperienceManager.Instance.GetCharacterLevelExperience(level),
                    StatsPoints = 0,
                    SpellsPoints = 0,
                    Energy = 10000,
                    MapId = owner.Map?.Id ?? 0,
                    CellId = owner.Cell?.Id ?? 0,
                    Direction = owner.Direction,
                    // Ensure the bot starts with a realistic prospecting value so it can properly generate loot
                    Prospection = breedInfo?.StartProspection ?? 100,
                    Head = 1, // Default head

                    AccountId = owner.Account?.Id ?? 0,
                    Kamas = 0,

                    Emotes = new List<EmotesEnum>(),
                    Titles = new List<short>(),
                    Ornaments = new List<short>(),
                    SmileyPacks = new List<SmileyPacksEnum>(),
                    FinishMoves = new List<FinishMove>(),
                    CreationDate = DateTime.Now,
                    LastUsage = DateTime.Now,
                    VipB = false,
                    VipS = false,
                    VipG = false,
                    VipD = false
                };

                logger.Info($"Bot record with level created successfully: {record.Name} (ID: {record.Id}, Breed: {record.Breed}, Level: {level})");
                return record;
            }
            catch (Exception ex)
            {
                logger.Error($"EXCEPTION in CreateBotRecord with level: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }

        private static PlayableBreedEnum GetRandomBreed()
        {
            try
            {
                logger.Debug("Getting random breed...");

                // Keep only breeds that are actually loaded in BreedManager to avoid null references later.
                var availableBreeds = BreedManager.AvailableBreeds
                    .Where(b => BreedManager.Instance?.GetBreed(b) != null)
                    .ToList();

                if (availableBreeds == null || availableBreeds.Count == 0)
                {
                    logger.Error("No valid breeds found in BreedManager. Fallback to Feca");
                    return PlayableBreedEnum.Feca; // Safe fallback
                }

                var random = new Random();
                var selectedBreed = availableBreeds[random.Next(0, availableBreeds.Count)];
                logger.Debug($"Selected breed: {selectedBreed}");
                return selectedBreed;
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in GetRandomBreed: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                return PlayableBreedEnum.Feca; // Default fallback
            }
        }

        // NEW METHOD: generate a random, unique companion name
        private static string GenerateUniqueAdventurerName()
        {
            var characterManager = CharacterManager.Instance;
            string name;
            do
            {
                name = characterManager.GenerateName();
            } while (World.Instance.GetCharacters(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)).Any());
            return name;
        }
        
        private void InitializeBotCharacter()
        {
            try
            {
                logger.Info($"InitializeBotCharacter for {m_owner?.Name ?? "NULL"}");
                
                // Initialize core properties that are normally done in LoadRecord
                logger.Info("Initializing core character properties...");
                InitializeCoreProperties();
                
                // Directly sync level via reflection (avoid shortcut/events dependencies not yet initialized).
                // Use the bot record experience so the (owner, breed, level) constructor keeps its requested level.
                try
                {
                    var botLevel = ExperienceManager.Instance.GetCharacterLevel(Record.Experience);
                    var levelProp = typeof(Character).GetProperty("Level", BindingFlags.Public | BindingFlags.Instance);
                    levelProp?.SetValue(this, botLevel, null);

                    var lowerProp = typeof(Character).GetProperty("LowerBoundExperience", BindingFlags.Public | BindingFlags.Instance);
                    lowerProp?.SetValue(this, ExperienceManager.Instance.GetCharacterLevelExperience(botLevel), null);

                    var upperProp = typeof(Character).GetProperty("UpperBoundExperience", BindingFlags.Public | BindingFlags.Instance);
                    upperProp?.SetValue(this, ExperienceManager.Instance.GetCharacterNextLevelExperience(botLevel), null);
                }
                catch { /* ignore */ }
  
                // Set up appearance similar to breed defaults
                logger.Info("Setting up bot appearance...");
                SetupBotAppearance();
                
                // Initialize stats based on owner's level
                logger.Info("Initializing bot stats...");
                InitializeBotStats(ForcedElement);
                
                // Initialize spells based on breed
                logger.Info("Initializing bot spells...");
                InitializeBotSpells();
                
                logger.Info("Bot character initialization completed successfully");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in InitializeBotCharacter: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }
        
        private void InitializeCoreProperties()
        {
            try
            {
                logger.Debug("InitializeCoreProperties starting...");
                
                // Initialize basic properties that don't require setter access
                // The constructor already sets up most things via the CharacterRecord
                
                // CRITICAL: Initialize the Breed property from BreedManager 
                // This is normally done in LoadRecord() but we need to do it manually for bots
                var breedManager = BreedManager.Instance;
                if (breedManager != null)
                {
                    var breed = breedManager.GetBreed(Record.Breed);
                    if (breed != null)
                    {
                        // Use reflection to set the Breed property
                        var breedProperty = typeof(Character).GetProperty("Breed", BindingFlags.Public | BindingFlags.Instance);
                        if (breedProperty != null && breedProperty.CanWrite)
                        {
                            breedProperty.SetValue(this, breed, null);
                            logger.Debug($"Breed property set to: {breed.Id}");
                        }
                    }
                    else
                    {
                        logger.Error($"Failed to get breed from BreedManager for breed: {Record.Breed}");
                    }
                }
                else
                {
                    logger.Error("BreedManager.Instance is null!");
                }
                
                // Initialize Head property as well (also normally done in LoadRecord)
                var head = breedManager?.GetHead(Record.Head);
                if (head != null)
                {
                    var headProperty = typeof(Character).GetProperty("Head", BindingFlags.Public | BindingFlags.Instance);
                    if (headProperty != null && headProperty.CanWrite)
                    {
                        headProperty.SetValue(this, head, null);
                        logger.Debug($"Head property set to: {head.Id}");
                    }
                }
                
                // Initialize Status property (normally done in Character constructor)
                var statusProperty = typeof(Character).GetProperty("Status", BindingFlags.Public | BindingFlags.Instance);
                if (statusProperty != null && statusProperty.CanWrite)
                {
                    var defaultStatus = new Stump.DofusProtocol.Types.PlayerStatus((sbyte)Stump.DofusProtocol.Enums.PlayerStatusEnum.PLAYER_STATUS_AVAILABLE);
                    statusProperty.SetValue(this, defaultStatus, null);
                    logger.Debug($"Status property set to: {defaultStatus.StatusId}");
                }
                else
                {
                    logger.Error("Failed to set Status property via reflection");
                }
                
                // Set Position if we have a valid map
                var map = World.Instance.GetMap(Record.MapId);
                if (map != null && map.Cells != null && Record.CellId < map.Cells.Length)
                {
                    Position = new ObjectPosition(map, map.Cells[Record.CellId], Record.Direction);
                }
                
                // Initialize Stats (this one we can set because we're the owner)
                Stats = new StatsFields(this);
                Stats.Initialize(Record);
                
                // Note: Spells and Inventory properties have private setters
                // They will need to be initialized through other means or use reflection if needed
                
                // Initialize properties with private setters using reflection
                InitializePrivateProperties();
                
                logger.Debug("InitializeCoreProperties completed successfully");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in InitializeCoreProperties: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }
        
        private void InitializePrivateProperties()
        {
            try
            {
                logger.Debug("InitializePrivateProperties starting...");
                
                // Initialize Spells using reflection
                var spellsProperty = typeof(Character).GetProperty("Spells", BindingFlags.Public | BindingFlags.Instance);
                if (spellsProperty != null && spellsProperty.CanWrite)
                {
                    var spellInventory = new SpellInventory(this);
                    spellsProperty.SetValue(this, spellInventory, null);
                    logger.Debug("Spells property initialized via reflection");
                }
                else
                {
                    logger.Warn("Could not initialize Spells property via reflection");
                }
                
                // Initialize Inventory using reflection
                var inventoryProperty = typeof(Character).GetProperty("Inventory", BindingFlags.Public | BindingFlags.Instance);
                if (inventoryProperty != null && inventoryProperty.CanWrite)
                {
                    var inventory = new Inventory(this);
                    inventoryProperty.SetValue(this, inventory, null);
                    logger.Debug("Inventory property initialized via reflection");
                }
                else
                {
                    logger.Warn("Could not initialize Inventory property via reflection");
                }

                // Keep Jobs non-null for inherited cleanup paths, but do not load
                // character jobs for companions. Loading jobs opens DB work on the
                // summon hot path even though BotCharacter.OnEnterMap never needs it.
                var jobsProperty = typeof(Character).GetProperty("Jobs", BindingFlags.Public | BindingFlags.Instance);
                if (jobsProperty != null && jobsProperty.CanWrite)
                {
                    var jobsCollection = new JobsCollection(this);
                    jobsProperty.SetValue(this, jobsCollection, null);
                    logger.Debug("Jobs property initialized via reflection without DB load");
                }
                else
                {
                    logger.Warn("Could not initialize Jobs property via reflection");
                }

                // Initialize FriendsBook via reflection to avoid null reference during chat interactions
                var friendsBookProperty = typeof(Character).GetProperty("FriendsBook", BindingFlags.Public | BindingFlags.Instance);
                if (friendsBookProperty != null && friendsBookProperty.CanWrite)
                {
                    var fb = new Stump.Server.WorldServer.Game.Social.FriendsBook(this);
                    friendsBookProperty.SetValue(this, fb, null);
                    logger.Debug("FriendsBook property initialized via reflection");
                }
                else
                {
                    logger.Warn("Could not initialize FriendsBook property via reflection");
                }

                logger.Debug("InitializePrivateProperties completed successfully");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in InitializePrivateProperties: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }
        
        private void SetupBotAppearance()
        {
            try
            {
                logger.Debug($"SetupBotAppearance for breed {BreedId}");
                logger.Debug($"BreedId type: {BreedId.GetType()}, value: {BreedId}, int cast: {(int)BreedId}");
                logger.Debug($"BreedManager.Instance null? {BreedManager.Instance == null}");
                
                var breed = BreedManager.Instance?.GetBreed((int)BreedId);
                if (breed == null)
                {
                    logger.Error($"Breed not found for ID: {BreedId} (int: {(int)BreedId})");
                    logger.Debug($"Available breeds in BreedManager:");
                    if (BreedManager.Instance != null)
                    {
                        // Log all available breeds
                        var allBreeds = typeof(BreedManager).GetField("m_breeds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(BreedManager.Instance) as System.Collections.Generic.Dictionary<int, Breed>;
                        if (allBreeds != null)
                        {
                            foreach (var kvp in allBreeds)
                            {
                                logger.Debug($"  Breed ID: {kvp.Key}, Name: {kvp.Value?.ShortName ?? "NULL"}");
                            }
                        }
                    }
                    return;
                }
                
                logger.Debug($"Breed found: {breed.ShortName}");
                
                // Clone the breed default look based on the bot sex so we keep bones, skins, colors and scales intact
                var look = breed.GetLook(Sex, true);
                if (look == null)
                {
                    logger.Error("Breed default look is null!");
                    return;
                }
                
                // Apply default breed colors if none are already present
                if (look.Colors == null || look.Colors.Count == 0)
                {
                    var breedColors = breed.GetColors(Sex);
                    for (var i = 0; i < breedColors.Length; i++)
                    {
                        look.AddColor(i + 1, System.Drawing.Color.FromArgb((int)breedColors[i]));
                    }
                }

                // Add head skins (face) – replicate owner's head if possible, otherwise use default
                var head = BreedManager.Instance.GetHead(h => h.Breed == (uint)(int)BreedId && h.Gender == (uint)(Sex == SexTypeEnum.SEX_FEMALE ? 1 : 0));
                if (head != null && head.Skins != null)
                {
                    foreach (var skin in head.Skins)
                    {
                        look.AddSkin(skin);
                    }
                    // store head reference for the bot
                    Head = head;
                    Record.Head = head.Id;
                }
                else
                {
                    logger.Warn("No head found to apply for bot appearance");
                }

                DefaultLook = look;
                logger.Debug("Bot appearance setup completed (using breed default look)");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in SetupBotAppearance: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }
        
        public void RebuildAdventurerCombatStats(ElementType? preferredElement = null)
        {
            InitializeBotStats(preferredElement ?? ForcedElement);
        }

        private void InitializeBotStats(ElementType? preferredElement = null)
        {
            try
            {
                logger.Debug($"InitializeBotStats for breed {BreedId}, level {Level}");
                logger.Debug($"BreedId type: {BreedId.GetType()}, value: {BreedId}, int cast: {(int)BreedId}");
                
                var breed = BreedManager.Instance?.GetBreed((int)BreedId);
                if (breed == null)
                {
                    logger.Error($"Breed not found for ID: {BreedId} (int: {(int)BreedId})");
                    return;
                }
                
                logger.Debug($"Breed found: {breed.ShortName}");
                
                if (Stats == null)
                {
                    logger.Error("Stats object is null!");
                    return;
                }
                
                // Set base breed stats
                Stats.Health.Base = breed.StartHealthPoint;
                Stats.Strength.Base = breed.StartStrength;
                Stats.Vitality.Base = breed.StartVitality;
                Stats.Intelligence.Base = breed.StartIntelligence;
                Stats.Chance.Base = breed.StartChance;
                Stats.Agility.Base = breed.StartAgility;
                Stats.Wisdom.Base = breed.StartWisdom;
                Stats[PlayerFields.Prospecting].Base = breed.StartProspection;
                
                // Official Dofus PA/MP progression: 6 PA base, +1 at level 100
                Stats.AP.Base = 6; // All breeds start with 6 PA
                if (Level >= 100)
                {
                    Stats.AP.Base = 7; // Level 100 bonus
                }
                
                Stats.MP.Base = 3; // All breeds have 3 MP (no level scaling)
                Stats[PlayerFields.SummonLimit].Base = 1; // All characters get 1 base summon slot

                // OBLIGATOIRE: utiliser l'allocation IA - pas de fallback
                CharacteristicAllocationConfig allocationConfig = GetCharacteristicAllocationConfig(preferredElement);
                
                if (allocationConfig != null && allocationConfig.IsValid())
                {
                    logger.Debug($"Applying characteristic allocation for {breed.ShortName} level {Level}");
                    
                    // Calculate total characteristic points for this level
                    int totalPoints = CharacteristicAllocator.GetTotalCharacteristicPoints(Level);
                    
                    // Apply the allocation using the new system
                    CharacteristicAllocator.AllocatePoints(Stats, allocationConfig, totalPoints);
                    
                    logger.Debug($"Applied {totalPoints} characteristic points using allocation config");
                    
                    // Log the allocation details for debugging
                    foreach (var allocation in allocationConfig.Allocation)
                    {
                        logger.Debug($"Allocation: {allocation.Key} = {allocation.Value * 100}%");
                    }
                }
                else
                {
                    logger.Error($"FAILED to get AI allocation config for breed {breed.ShortName} level {Level}");
                    throw new InvalidOperationException($"Bot allocation REQUIRES AI config - breed {breed.ShortName} not supported");
                }
                
                logger.Debug("Bot stats initialization completed");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in InitializeBotStats: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }
        
        private CharacteristicAllocationConfig GetCharacteristicAllocationConfig(ElementType? preferredElement = null)
        {
            var allocation = new Dictionary<PlayerFields, double>();

            if (preferredElement.HasValue)
            {
                allocation[PlayerFields.Vitality] = 0.20;
                allocation[GetPrimaryField(preferredElement.Value)] = 0.80;
            }
            else
            {
                // Allocation statique équilibrée quand aucun élément n'a encore été choisi.
                allocation[PlayerFields.Vitality] = 0.40;
                allocation[PlayerFields.Wisdom] = 0.00;
                allocation[PlayerFields.Strength] = 0.20;
                allocation[PlayerFields.Intelligence] = 0.20;
                allocation[PlayerFields.Chance] = 0.10;
                allocation[PlayerFields.Agility] = 0.10;
            }

            return new CharacteristicAllocationConfig
            {
                Breed = (PlayableBreedEnum)BreedId,
                LevelMin = 1,
                LevelMax = 200,
                Allocation = allocation
            };
        }

        private static PlayerFields GetPrimaryField(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return PlayerFields.Intelligence;
                case ElementType.Water:
                    return PlayerFields.Chance;
                case ElementType.Air:
                    return PlayerFields.Agility;
                case ElementType.Earth:
                case ElementType.Neutral:
                default:
                    return PlayerFields.Strength;
            }
        }
        
        private void InitializeBotSpells()
        {
            try
            {
                logger.Debug($"InitializeBotSpells for breed {BreedId}, level {Level}");
                logger.Debug($"BreedId type: {BreedId.GetType()}, value: {BreedId}, int cast: {(int)BreedId}");
                
                var breed = BreedManager.Instance?.GetBreed((int)BreedId);
                if (breed == null)
                {
                    logger.Error($"Breed not found for ID: {BreedId} (int: {(int)BreedId})");
                    return;
                }
                
                logger.Debug($"Breed found: {breed.ShortName}");
                
                if (breed.Spells == null)
                {
                    logger.Error("Breed.Spells is null!");
                    return;
                }
                
                if (Spells == null)
                {
                    logger.Error("Character.Spells is null! Trying to initialize it first...");
                    
                    // Try to initialize Spells using reflection if it's null
                    var spellsProperty = typeof(Character).GetProperty("Spells", BindingFlags.Public | BindingFlags.Instance);
                    if (spellsProperty != null && spellsProperty.CanWrite)
                    {
                        var spellInventory = new SpellInventory(this);
                        spellsProperty.SetValue(this, spellInventory, null);
                        logger.Debug("Spells property initialized successfully");
                    }
                    else
                    {
                        logger.Error("Could not initialize Spells property");
                        return;
                    }
                }
                
                // Adventurers always use the base side of each breed spell pair.
                // Variants are a player loadout choice and must never be learned by BotCharacter.
                var availableSpellIds = ResolveAdventurerBaseBreedSpellIds(breed.Spells, Level).ToList();
                logger.Debug($"Available base spells for level {Level}: {availableSpellIds.Count}");
                
                foreach (var spellId in availableSpellIds)
                {
                    var template = SpellManager.Instance.GetSpellTemplate(spellId);
                    if (template == null)
                    {
                        logger.Warn($"Template not found for spell id {spellId}, skipping");
                        continue;
                    }

                    if (Spells.HasSpell(template.Id, true))
                        continue;

                    Spells.LearnSpell(template);
                }

                // Remove any variant that may already be present from a previous progression path.
                // This keeps re-initialization and level synchronization on the same invariant.
                foreach (var variantId in breed.Spells
                    .Where(spell => spell != null && spell.VariantId != 0)
                    .Select(spell => spell.VariantId)
                    .Distinct()
                    .ToList())
                {
                    if (Spells.HasSpell(variantId, true))
                        Spells.UnLearnSpell(variantId);
                }

                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Sram, 9800);
                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Sram, 9803);
                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Ouginak, 8311);
                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Ouginak, 8331);
                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Ouginak, 8333);
                LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Roublard, 13429);

                // Upgrade spells level according to bot level
                foreach (var charSpell in Spells.GetSpells())
                {
                    var levels = SpellManager.Instance.GetSpellLevels(charSpell.Template.Id).OrderBy(sl => sl.MinPlayerLevel).ToList();
                    var target = (ushort)levels.Count(sl => sl.MinPlayerLevel <= Level);
                    if (target > charSpell.CurrentLevel)
                    {
                        // set via reflection to bypass point checks
                        var lvlProp = typeof(CharacterSpell).GetProperty("CurrentLevel");
                        lvlProp?.SetValue(charSpell, (short)target, null);
                    }
                }
                
                foreach (var cs in Spells.GetSpells())
                {
                    logger.Debug($"Bot learned spell: id={cs.Template?.Id} name={cs.Template?.Name ?? "NULL"} level={cs.CurrentLevel}");
                }
                
                logger.Debug("Bot spells initialization completed");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in InitializeBotSpells: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        internal static IEnumerable<int> ResolveAdventurerBaseBreedSpellIds(IEnumerable<BreedSpell> breedSpells, int level)
        {
            return ResolveAdventurerBreedSpellIds(breedSpells, level, false);
        }

        internal static IEnumerable<int> ResolveAdventurerBreedSpellIds(
            IEnumerable<BreedSpell> breedSpells,
            int level,
            bool useVariants)
        {
            if (breedSpells == null)
                return Enumerable.Empty<int>();

            return breedSpells
                .Where(spell => spell != null && spell.Spell != 0 && spell.ObtainLevel <= level)
                .Select(spell => useVariants
                    && spell.VariantId != 0
                    && spell.VariantLevel <= level
                        ? spell.VariantId
                        : spell.Spell)
                .Distinct()
                .ToArray();
        }

        private void LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum breed, int spellId)
        {
            if (BreedId != breed || Spells == null || Spells.HasSpell(spellId, true))
                return;

            var template = SpellManager.Instance.GetSpellTemplate(spellId);
            if (template == null)
                return;

            var levels = SpellManager.Instance.GetSpellLevels(spellId).OrderBy(level => level.MinPlayerLevel).ToList();
            if (levels.Count > 0
                && levels.First().MinPlayerLevel > Level
                && !CompanionActor.RequiresEarlyDocumentedUtilitySpell(breed, spellId))
                return;

            Spells.LearnSpell(template);
            logger.Debug($"Bot learned documented companion spell: id={spellId} breed={breed}");
        }

        private void SyncLevelBoundsFromRecordExperience()
        {
            var level = ExperienceManager.Instance.GetCharacterLevel(Record.Experience);

            var levelProp = typeof(Character).GetProperty("Level", BindingFlags.Public | BindingFlags.Instance);
            levelProp?.SetValue(this, level, null);

            var lowerProp = typeof(Character).GetProperty("LowerBoundExperience", BindingFlags.Public | BindingFlags.Instance);
            lowerProp?.SetValue(this, ExperienceManager.Instance.GetCharacterLevelExperience(level), null);

            var upperProp = typeof(Character).GetProperty("UpperBoundExperience", BindingFlags.Public | BindingFlags.Instance);
            upperProp?.SetValue(this, ExperienceManager.Instance.GetCharacterNextLevelExperience(level), null);
        }
        
        public override bool CanBeSee(WorldObject byObj)
        {
            var character = byObj as Character;
            if (character == null)
                return false;

            // Adventurers are normal roleplay actors: every player on the map
            // must receive them, except when the usual visibility rules hide them.
            return base.CanBeSee(byObj) && !Invisible;
        }
        
        public new bool CanMove()
        {
            return base.CanMove() && !IsInFight();
        }
        
        public void FollowOwner()
        {
            if (m_owner == null || m_owner.Map != Map || IsFighting())
                return;

            try
            {
                ApplyBattalionFormation(walk: true);
            }
            catch (Exception ex)
            {
                logger.Error($"Error in FollowOwner for {Name}: {ex.Message}");
            }
        }

        public void TeleportToOwner(bool instantTeleport = false)
        {
            try
            {
                if (m_owner == null || m_owner.Map == null || m_owner.Cell == null)
                    return;

                if (IsFighting())
                    return;

                var ownerMap = m_owner.Map;
                var ownerCell = m_owner.Cell;
                var ownerDirection = m_owner.Direction;
                var changedMap = Map != ownerMap;

                var targetCellId = ResolveOwnFollowCell(ownerCell.Id, crown: false);
                var targetCell = targetCellId.HasValue
                    ? ownerMap.GetCell(targetCellId.Value)
                    : null;

                if (targetCell == null)
                {
                    // Never fall back to the owner's cell — that recreates the stacking bug.
                    targetCellId = ResolveOwnFollowCell(ownerCell.Id, crown: true);
                    targetCell = targetCellId.HasValue ? ownerMap.GetCell(targetCellId.Value) : null;
                }

                if (targetCell == null)
                    return;

                // Skip if already on the correct formation cell on the same map.
                if (!changedMap && Cell != null && Cell.Id == targetCell.Id)
                {
                    Direction = ownerDirection;
                    return;
                }

                if (changedMap)
                    instantTeleport = true;

                if (instantTeleport)
                {
                    Teleport(new ObjectPosition(ownerMap, targetCell, ownerDirection));

                    if (!IsInWorld)
                        World.Instance.Enter(this);

                    if (!changedMap && m_owner?.Client != null)
                        RefreshActor();

                    logger.Debug($"Companion {Name} instantly teleported near owner on map {ownerMap.Id} cell {targetCell.Id}");
                }
                else
                {
                    if (Map != ownerMap)
                    {
                        TeleportToOwner(true);
                        return;
                    }

                    ApplyBattalionFormation(walk: true);
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in TeleportToOwner for {Name}: {ex.Message}");
            }
        }

        private void ApplyBattalionFormation(bool walk)
        {
            if (m_owner == null || Map == null || m_owner.Map != Map || m_owner.Cell == null)
                return;

            var targetCellId = ResolveOwnFollowCell(m_owner.Cell.Id, crown: false);
            if (!targetCellId.HasValue)
                return;

            var targetCell = Map.GetCell(targetCellId.Value);
            if (targetCell == null)
                return;

            var facing = m_owner.Direction;

            if (Cell != null && Cell.Id == targetCell.Id)
            {
                Direction = facing;
                return;
            }

            if (!walk)
            {
                Teleport(new ObjectPosition(Map, targetCell, facing));
                return;
            }

            if (IsMoving())
                StopMove();

            var pathfinder = new Pathfinder(Map.CellsInfoProvider);
            var newPath = pathfinder.FindPath(Cell.Id, targetCell.Id, true);
            if (newPath == null || newPath.IsEmpty())
            {
                Teleport(new ObjectPosition(Map, targetCell, facing));
                return;
            }

            m_pendingFormationFacing = facing;
            StartMove(newPath);
        }

        private short? ResolveOwnFollowCell(short ownerReferenceCellId, bool crown)
        {
            if (m_owner == null || Map == null)
                return null;

            var manager = AdventurerManager.Instance;
            var companions = manager?.GetAdventurers(m_owner);
            if (companions == null || companions.Count == 0)
                companions = new List<BotCharacter> { this };

            var reserved = new HashSet<short>();
            short? mine = null;
            var ownerCellId = m_owner.Cell?.Id ?? ownerReferenceCellId;
            var facing = m_owner.Direction;

            for (var i = 0; i < companions.Count; i++)
            {
                Func<short, bool> available = cellId => IsFollowCellAvailable(cellId, ownerReferenceCellId, ownerCellId);

                short? cell = crown
                    ? AdventurerMapFollowPlacement.ResolveCrownCell(ownerReferenceCellId, i, available, reserved)
                    : AdventurerMapFollowPlacement.ResolveBattalionCell(ownerReferenceCellId, facing, i, available, reserved);

                if (companions[i] == this)
                    mine = cell;
            }

            return mine;
        }

        private bool IsFollowCellAvailable(short cellId, short ownerReferenceCellId, short ownerCurrentCellId)
        {
            if (cellId == ownerReferenceCellId || cellId == ownerCurrentCellId)
                return false;

            if (Map == null)
                return false;

            var cell = Map.GetCell(cellId);
            if (cell == null || !cell.Walkable || cell.NonWalkableDuringRP)
                return false;

            return Map.IsCellFree(cellId, this);
        }
        
        /// <summary>
        /// Override RejoinMap for BotCharacter to properly reset Fighter property and handle post-fight cleanup
        /// WITHOUT sending client messages (which cause duplicates)
        /// </summary>
        public new void RejoinMap()
        {
            try
            {

                // Even if the BotCharacter is no longer flagged as fighting,
                // perform the cleanup to avoid leaving the owner's client in an
                // inconsistent state.

                
                var fighterProperty = typeof(Character).GetProperty("Fighter", BindingFlags.Public | BindingFlags.Instance);
                if (fighterProperty != null && fighterProperty.CanWrite)
                {
                    fighterProperty.SetValue(this, null, null);
                }

                // Also clear Companion property for BotCharacters
                Companion = null;
                
                var spectatorProperty = typeof(Character).GetProperty("Spectator", BindingFlags.Public | BindingFlags.Instance);
                if (spectatorProperty != null && spectatorProperty.CanWrite)
                {
                    spectatorProperty.SetValue(this, null, null);
                }

                if (m_progressionEquipmentRefreshPending)
                {
                    AdventurerEquipmentSelector.EnsureEquipped(this, ForcedElement);
                    m_progressionEquipmentRefreshPending = false;
                }

                // Refresh stats (this is safe for BotCharacters)
                RefreshStats();

            }
            catch (Exception ex)
            {
                logger.Error($"RejoinMap error for {Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }
        
        public new void SendServerMessage(string message)
        {
            // Bots don't send messages to clients
        }
        
        public new void SendServerMessage(string message, System.Drawing.Color color)
        {
            // Bots don't send messages to clients
        }
        
        public new void SendInformationMessage(TextInformationTypeEnum msgType, short msgId, params object[] parameters)
        {
            // Bots don't send messages to clients
        }
        
        public new void SendSystemMessage(short msgId, bool hangUp, params object[] parameters)
        {
            // Bots don't send messages to clients
        }
        
        public new void OpenPopup(string message)
        {
            // Bots don't open popups
        }
        
        public new void OpenPopup(string message, string sender, sbyte lockDuration)
        {
            // Bots don't open popups
        }
        
        public new void RefreshActor()
        {
            // Always refresh the actor to ensure visibility
            // Companions should be visible regardless of owner's map
            base.RefreshActor();
        }
        
        // Allow companions to gain experience and level up
        public new void AddExperience(long amount)
        {
            try
            {
                if (amount <= 0) return;
                
                logger.Debug($"BotCharacter {Name} gaining {amount} XP");

                var previousLevel = Level;
                Record.Experience = Math.Max(0, Record.Experience + amount);
                SyncLevelBoundsFromRecordExperience();
                
                // Refresh combat stats, spells, and equipment after potential level up.
                InitializeBotStats(ForcedElement);
                InitializeBotSpells();

                if (!IsInFight())
                {
                    AdventurerEquipmentSelector.EnsureEquipped(this, ForcedElement);
                }
                else
                {
                    logger.Debug($"BotCharacter {Name} skipped equipment refresh during fight cleanup");
                }

                RefreshStats();
                RefreshPartyMemberAfterLevelSync(previousLevel);
                
                logger.Debug($"BotCharacter {Name} now has {Experience} XP (Level {Level})");
            }
            catch (Exception ex)
            {
                logger.Error($"Error adding experience to companion {Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }

        private void RefreshPartyMemberAfterLevelSync(ushort previousLevel)
        {
            if (previousLevel == Level)
                return;

            Party?.UpdateMember(this);
        }
        
        // Allow companions to have their experience set
        public new long Experience
        {
            get { return Record.Experience; }
            set
            {
                if (Record != null)
                {
                    Record.Experience = value;
                    logger.Debug($"BotCharacter {Name} experience set to {value}");
                }
            }
        }
        
        // Override SaveNow to prevent companions from being saved to database
        internal new void SaveNow()
        {
            // BotCharacters are temporary and should never be saved to database
            logger.Debug($"BotCharacter {Name} blocked from saving to database");
        }
        
        // Override SaveLater to prevent companions from being saved to database
        public new void SaveLater()
        {
            // BotCharacters are temporary and should never be saved to database
            logger.Debug($"BotCharacter {Name} blocked from SaveLater call");
        }
        
        public new void Dispose()
        {
            // detach events before disposing
            UnregisterOwnerEvents();
            m_owner = null;
            base.Dispose();
        }

        /// <summary>
        /// ActiveAdventurer exposes the adventurer's CompanionActor (fight instance).
        /// This is distinct from base.Fighter (CharacterFighter) and should be used
        /// for all companion fight-related checks.
        /// </summary>
        public CompanionActor ActiveAdventurer => base.Companion;

        public override bool IsFighting()
        {
            return base.IsFighting() || base.Companion != null;
        }
    }
}
