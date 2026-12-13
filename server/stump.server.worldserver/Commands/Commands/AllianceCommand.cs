using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Dialogs.Alliances;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class AllianceCommand : SubCommandContainer
    {
        public AllianceCommand()
        {
            Aliases = new[] { "alliance" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Provides commands to manage alliances";
        }
    }

    public class AllianceCreateCommand : InGameSubCommand
    {
        public AllianceCreateCommand()
        {
            Aliases = new[] { "create" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Opens the alliance creation window (the character must lead a guild)";
            ParentCommandType = typeof(AllianceCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            new AllianceCreationPanel(trigger.Character).Open();
        }
    }

    public class AllianceModifyCommand : InGameSubCommand
    {
        public AllianceModifyCommand()
        {
            Aliases = new[] { "modify" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Opens the alliance name / tag / emblem window (alliance leader only)";
            ParentCommandType = typeof(AllianceCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            new AllianceModificationPanel(trigger.Character).Open();
        }
    }
}
