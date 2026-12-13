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
    public class RestoreAdventurersCommand : InGameSubCommand
    {
        public RestoreAdventurersCommand()
        {
            Aliases = new[] { "restore" };
            RequiredRole = RoleEnum.Player;
            Description = "Restore your persisted adventurers after reconnection";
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

                if (adventurerManager == null)
                {
                    trigger.ReplyError("Adventurer system is not available.");
                    return;
                }

                // Tenter de restaurer les adventurers persistants
                bool restored = adventurerManager.TryRestorePersistentAdventurers(character);

                if (restored)
                {
                    trigger.Reply("Your adventurers have been successfully restored!");
                }
                else
                {
                    trigger.Reply("You don't have any persisted adventurers to restore. Adventurers are kept for 30 minutes after disconnection.");
                }
            }
            catch (Exception ex)
            {
                trigger.ReplyError($"Error restoring adventurers: {ex.Message}");
            }
        }
    }
}