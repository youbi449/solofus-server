using Stump.Server.WorldServer.Game.Adventurers;
using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class AdventurerStatusCommand : InGameSubCommand
    {
        public AdventurerStatusCommand()
        {
            Aliases = new[] { "status" };
            RequiredRole = RoleEnum.Player;
            Description = "Check the status of your persisted adventurers";
            ParentCommandType = typeof(SummonAdventurerCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;

            if (character == null)
            {
                trigger.ReplyError("You must be in-game to use this command.");
                return;
            }

            try
            {
                var adventurerManager = AdventurerManager.Instance;
                var persistenceManager = AdventurerPersistenceManager.Instance;

                if (adventurerManager == null || persistenceManager == null)
                {
                    trigger.ReplyError("Adventurer system is not available.");
                    return;
                }

                // Vérifier les adventurers actifs
                var currentAdventurers = adventurerManager.GetAdventurers(character);
                trigger.Reply($"Current active adventurers: {currentAdventurers.Count}");

                foreach (var adventurer in currentAdventurers)
                {
                    trigger.Reply($"  - {adventurer.Name} (Level {adventurer.Level}, {adventurer.BreedId})");
                }

                // Vérifier les adventurers persistants
                if (persistenceManager.HasPersistentAdventurers(character))
                {
                    trigger.Reply("You have persisted adventurers available for restoration (will expire after 30 minutes).");
                    trigger.Reply("Use '/adventurer restore' to restore them.");
                }
                else
                {
                    trigger.Reply("No persisted adventurers available.");
                }

                // Statistiques générales (pour les admins)
                if (character.UserGroup != null && character.UserGroup.Role >= RoleEnum.Moderator)
                {
                    trigger.Reply($"System statistics: {persistenceManager.GetStatistics()}");
                }
            }
            catch (Exception ex)
            {
                trigger.ReplyError($"Error checking adventurer status: {ex.Message}");
            }
        }
    }
}