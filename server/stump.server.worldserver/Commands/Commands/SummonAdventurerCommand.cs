using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.Drawing;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using NLog;
using System.Linq;
using Stump.Server.WorldServer.Game.Parties;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class SummonAdventurerCommand : SubCommandContainer
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public SummonAdventurerCommand()
        {
            Aliases = new[] { "adventurer", "adv" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Summon or dismiss your bot adventurer";
        }
    }

    public class SummonAdventurerSubCommand : InGameSubCommand
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public SummonAdventurerSubCommand()
        {
            Aliases = new[] { "summon" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Summon your bot adventurer";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;
            
            if (character.IsFighting())
            {
                character.SendServerMessage("You cannot summon a adventurer while in combat!", Color.Red);
                return;
            }

            if (character.IsMoving())
            {
                character.SendServerMessage("You cannot summon a adventurer while moving. Stop first, then try again.", Color.Orange);
                return;
            }

            if (!AdventurerSlotManager.CanAddAdventurer(character))
            {
                var statusMessage = AdventurerSlotManager.GetSlotStatusMessage(character);
                character.SendServerMessage(statusMessage, Color.Orange);
                return;
            }

            try
            {
                logger.Info("=== SUMMON ADVENTURER START ===");
                logger.Info($"Player: {character.Name} (ID: {character.Id})");

                PlayableBreedEnum? chosenBreed = null;
                var breedArg = trigger.Args.NextWord();
                if (!string.IsNullOrEmpty(breedArg))
                {
                    var breedName = breedArg.ToLower();
                    logger.Info($"Trying to parse breed: {breedName}");

                    PlayableBreedEnum parsedBreed;
                    if (Enum.TryParse(breedName, true, out parsedBreed) && BreedManager.AvailableBreeds.Contains(parsedBreed))
                    {
                        chosenBreed = parsedBreed;
                        logger.Info($"Breed selected: {chosenBreed}");
                    }
                    else
                    {
                        var available = string.Join(", ", BreedManager.AvailableBreeds.Select(b => b.ToString().ToLowerInvariant()));
                        character.SendServerMessage($"Unknown breed '{breedName}'. Available breeds: {available}", Color.Orange);
                        return;
                    }
                }
                else
                {
                    logger.Info("No breed specified, will use random");
                }

                ushort adventurerLevel = character.Level;
                var levelArg = trigger.Args.NextWord();
                if (!string.IsNullOrEmpty(levelArg))
                {
                    int parsedLevel;
                    if (!int.TryParse(levelArg, out parsedLevel) || parsedLevel < 1 || parsedLevel > 200)
                    {
                        character.SendServerMessage($"Invalid adventurer level '{levelArg}'. Use a value between 1 and 200.", Color.Orange);
                        return;
                    }

                    adventurerLevel = (ushort)parsedLevel;
                }

                // Vérifier les kamas avant d'invoquer
                var slotNumber = AdventurerSlotManager.GetNextSlotNumber(character);
                var billedLevel = chosenBreed.HasValue ? adventurerLevel : character.Level;
                
                if (!AdventurerCostCalculator.CanAffordAdventurer(character, billedLevel, slotNumber))
                {
                    var costMessage = AdventurerCostCalculator.GetCostMessage(character, billedLevel);
                    character.SendServerMessage(costMessage, Color.Red);
                    return;
                }

                var adventurer = chosenBreed.HasValue
                    ? manager.SummonAdventurer(character, chosenBreed.Value, adventurerLevel)
                    : manager.SummonAdventurer(character, chosenBreed);
                if (adventurer != null)
                {
                    // Ensure a classical party exists and the owner is in it (owner becomes leader if newly created)
                    Party party;
                    if (!character.IsInParty(PartyTypeEnum.PARTY_TYPE_CLASSICAL))
                    {
                        party = PartyManager.Instance.Create(PartyTypeEnum.PARTY_TYPE_CLASSICAL);
                        character.EnterParty(party);
                    }
                    else
                    {
                        party = character.Party;
                    }

                    // Add all current adventurers to the owner's party using proper invitation flow
                    var allAdventurers = manager.GetAdventurers(character);
                    foreach (var bot in allAdventurers)
                    {
                        if (!bot.IsInParty(PartyTypeEnum.PARTY_TYPE_CLASSICAL) || bot.Party != party)
                        {
                            character.Invite(bot, PartyTypeEnum.PARTY_TYPE_CLASSICAL, force: true);
                        }
                    }

                    // Information sur les slots restants
                    var slotStatus = AdventurerSlotManager.GetSlotStatusMessage(character);
                    character.SendServerMessage(slotStatus, Color.Yellow);
                }
                else
                {
                    logger.Error($"Failed to summon adventurer for {character.Name}");
                    character.SendServerMessage("Failed to summon adventurer. Please try again.", Color.Red);
                }
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in SummonAdventurer: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
                character.SendServerMessage("An error occurred while summoning your adventurer.", Color.Red);
            }
        }
    }

    public class DismissAdventurerSubCommand : InGameSubCommand
    {
        public DismissAdventurerSubCommand()
        {
            Aliases = new[] { "dismiss" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Dismiss your bot adventurer";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;

            if (!manager.HasAdventurer(character))
            {
                character.SendServerMessage("Vous n'avez aucun aventurier à renvoyer.", Color.Orange);
                return;
            }

            var dismissed = manager.DismissAdventurer(character);
            if (!dismissed)
            {
                character.SendServerMessage("Impossible de renvoyer cet aventurier.", Color.Red);
            }
        }
    }

    public class ShowAdventurerStatusSubCommand : InGameSubCommand
    {
        public ShowAdventurerStatusSubCommand()
        {
            Aliases = new[] { "status" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Show status of your adventurers";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;

            if (!manager.HasAdventurer(character))
            {
                character.SendServerMessage("You don't have any adventurers.", Color.Orange);
                return;
            }

            var adventurers = manager.GetAdventurers(character);
            character.SendServerMessage($"You have {adventurers.Count} adventurer(s):", Color.LightBlue);
            
            foreach (var adventurer in adventurers)
            {
                character.SendServerMessage($"- {adventurer.Name} (Level {adventurer.Level}, {adventurer.BreedId})", Color.White);
            }
        }
    }

    public class AdventurerSlotsSubCommand : InGameSubCommand
    {
        public AdventurerSlotsSubCommand()
        {
            Aliases = new[] { "slots" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Show information about your adventurer slots";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            
            // Afficher le statut actuel des slots
            var statusMessage = AdventurerSlotManager.GetSlotStatusMessage(character);
            character.SendServerMessage(statusMessage, Color.LightBlue);
            
            // Afficher les exigences pour le prochain slot
            var nextSlotMessage = AdventurerSlotManager.GetNextSlotRequirement(character);
            character.SendServerMessage(nextSlotMessage, Color.Cyan);
            
            // Afficher les coûts pour chaque slot disponible
            var maxSlots = AdventurerSlotManager.GetMaxAdventurersForLevel(character.Level);
            var currentCount = AdventurerManager.Instance.GetAdventurerCount(character);
            
            var currentLevel = character.Level;
            character.SendServerMessage($"Coûts d'embauche pour un adventurer niveau {currentLevel} en kamas:", Color.Yellow);
            
            for (int i = 1; i <= maxSlots; i++)
            {
                var cost = AdventurerCostCalculator.CalculateHiringCost(character, currentLevel, i);
                var multiplier = AdventurerCostCalculator.GetSlotMultiplier(i);
                var status = i <= currentCount ? "✓ Utilisé" : "○ Disponible";
                
                character.SendServerMessage($"  Slot {i}: {cost:N0} kamas (x{multiplier}) {status}", Color.White);
            }
        }
    }

    public class AdventurerManualModeSubCommand : InGameSubCommand
    {
        public AdventurerManualModeSubCommand()
        {
            Aliases = new[] { "manual" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Toggle adventurer manual mode: /adventurer manual [on|off|toggle]";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;

            if (!manager.HasAdventurer(character))
            {
                character.SendServerMessage("You don't have any adventurers.", Color.Orange);
                return;
            }

            var arg = trigger.Args.NextWord()?.ToLowerInvariant();
            bool? setTo = null;
            if (arg == "on" || arg == "true") setTo = true;
            else if (arg == "off" || arg == "false") setTo = false;

            var adventurers = manager.GetAdventurers(character);

            // Determine new state when toggle/not specified: flip based on first adventurer
            bool newState = setTo ?? !(adventurers.First().AdventurerManualMode);

            foreach (var bot in adventurers)
            {
                bot.AdventurerManualMode = newState;

                // If already in fight, propagate to the in-fight fighter
                if (bot.IsFighting() && bot.Companion != null)
                {
                    bot.Companion.IsInManualMode = newState;
                }
            }

            var modeText = newState ? "MANUAL" : "AUTO";
            character.SendServerMessage($"Adventurer control mode set to {modeText}.", newState ? Color.LightGreen : Color.LightBlue);

            // Small hint when switching to manual
            if (newState)
            {
                character.SendServerMessage("During your adventurer's turn, you will control it like a summon.", Color.White);
            }
        }
    }

    public class AdventurerDebugSubCommand : InGameSubCommand
    {
        public AdventurerDebugSubCommand()
        {
            Aliases = new[] { "debug" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Toggle adventurer debug mode: /adventurer debug [on|off]";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;

            if (!manager.HasAdventurer(character))
            {
                character.SendServerMessage("You don't have any adventurers.", System.Drawing.Color.Orange);
                return;
            }

            var arg = trigger.Args.NextWord()?.ToLowerInvariant();
            bool? setTo = null;
            if (arg == "on" || arg == "true") setTo = true;
            else if (arg == "off" || arg == "false") setTo = false;

            var adventurers = manager.GetAdventurers(character);
            bool newState = setTo ?? !(adventurers.First().AdventurerDebugMode);

            foreach (var bot in adventurers)
            {
                bot.AdventurerDebugMode = newState;
                if (bot.IsFighting() && bot.Companion != null)
                {
                    bot.Companion.DebugMode = newState;
                }
            }

            var modeText = newState ? "ON" : "OFF";
            character.SendServerMessage($"Adventurer debug mode set to {modeText}.", newState ? System.Drawing.Color.Cyan : System.Drawing.Color.LightBlue);

            if (newState)
            {
                character.SendServerMessage("You will see detailed decision logs during your adventurer's turn.", System.Drawing.Color.White);
            }
        }
    }

    public class AdventurerStepSubCommand : InGameSubCommand
    {
        public AdventurerStepSubCommand()
        {
            Aliases = new[] { "step" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(SummonAdventurerCommand);
            Description = "Toggle adventurer step-by-step mode: /adventurer step [on|off]";
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var manager = AdventurerManager.Instance;

            if (!manager.HasAdventurer(character))
            {
                character.SendServerMessage("You don't have any adventurers.", System.Drawing.Color.Orange);
                return;
            }

            var arg = trigger.Args.NextWord()?.ToLowerInvariant();
            if (arg == "continue" || arg == "next")
            {
                var adventurers = manager.GetAdventurers(character);
                foreach (var bot in adventurers)
                {
                    if (bot.IsFighting() && bot.Companion != null && bot.Companion.StepWaiting)
                    {
                        bot.Companion.StepWaiting = false;
                        character.SendServerMessage("Continuing adventurer execution.", System.Drawing.Color.Yellow);
                        return;
                    }
                }
                character.SendServerMessage("No adventurer is waiting for step.", System.Drawing.Color.Orange);
                return;
            }

            bool? setTo = null;
            if (arg == "on" || arg == "true") setTo = true;
            else if (arg == "off" || arg == "false") setTo = false;

            var adventurers2 = manager.GetAdventurers(character);
            bool newState = setTo ?? !(adventurers2.First().AdventurerStepMode);

            foreach (var bot in adventurers2)
            {
                bot.AdventurerStepMode = newState;
                if (bot.IsFighting() && bot.Companion != null)
                {
                    bot.Companion.StepMode = newState;
                }
            }

            var modeText = newState ? "ON" : "OFF";
            character.SendServerMessage($"Adventurer step-by-step mode set to {modeText}.", newState ? System.Drawing.Color.Yellow : System.Drawing.Color.LightBlue);

            if (newState)
            {
                character.SendServerMessage("The adventurer will pause after each action. Use /adventurer step continue to resume.", System.Drawing.Color.White);
            }
        }
    }
}
