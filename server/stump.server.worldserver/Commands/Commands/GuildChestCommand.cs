using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Guilds.Chest;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class GuildChestCommand : SubCommandContainer
    {
        public GuildChestCommand()
        {
            Aliases = new[] { "guildchest" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Guild chest tools";
        }
    }

    public class GuildChestResetCommand : SubCommand
    {
        public GuildChestResetCommand()
        {
            Aliases = new[] { "reset" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Empties the guild chest of a connected character and relocks every tab but the first";
            ParentCommandType = typeof(GuildChestCommand);

            AddParameter<string>("character", "c", "Connected character name");
        }

        public override void Execute(TriggerBase trigger)
        {
            var character = World.Instance.GetCharacter(trigger.Get<string>("character"));
            if (character == null || character.Guild == null)
            {
                trigger.ReplyError("Character not connected or without guild");
                return;
            }

            character.Guild.Chest.Reset();
            trigger.Reply("Guild chest reset");
        }
    }

    public class GuildChestOpenCommand : SubCommand
    {
        public GuildChestOpenCommand()
        {
            Aliases = new[] { "open" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Opens the guild chest for a connected character (the 2.73 data has no map element for it)";
            ParentCommandType = typeof(GuildChestCommand);

            AddParameter<string>("character", "c", "Connected character name");
        }

        public override void Execute(TriggerBase trigger)
        {
            var character = World.Instance.GetCharacter(trigger.Get<string>("character"));
            if (character == null || character.Guild == null)
            {
                trigger.ReplyError("Character not connected or without guild");
                return;
            }

            if (character.IsBusy())
            {
                trigger.ReplyError("Character is busy");
                return;
            }

            new GuildChestDialog(character, character.Guild.Chest).Open();
            trigger.Reply("Guild chest opened for " + character.Name);
        }
    }
}
