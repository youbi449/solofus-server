using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class AlignmentCommands : SubCommandContainer
    {
        public AlignmentCommands()
        {
            Aliases = new[] {"alignment", "align"};
            RequiredRole = RoleEnum.GameMaster;
            Description = "Provides many commands to manage player alignment";
        }
    }

    public class AlignmentSideCommand : TargetSubCommand
    {
        public AlignmentSideCommand()
        {
            Aliases = new[] { "side" };
            RequiredRole = RoleEnum.GameMaster;
            ParentCommandType = typeof(AlignmentCommands);
            Description = "Set the alignement side of the given target";
            AddTargetParameter(true);
            AddParameter("side", "s", "Alignement side", converter: ParametersConverter.GetEnumConverter<AlignmentSideEnum>());
        }

        public override void Execute(TriggerBase trigger)
        {
            foreach(var target in GetTargets(trigger))
                target.ChangeAlignementSide(trigger.Get<AlignmentSideEnum>("side"));
        }
    }

    public class AlignMeCommand : CommandBase
    {
        public AlignMeCommand()
        {
            Aliases = new[] { "alignme" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Set your own alignment side (bonta/brakmar)";
            AddParameter("side", "s", "Alignment side", converter: ParametersConverter.GetEnumConverter<AlignmentSideEnum>());
        }

        public override void Execute(TriggerBase trigger)
        {
            if (!(trigger is GameTrigger gameTrigger))
            {
                trigger.Reply("This command can only be used in-game.");
                return;
            }

            var side = trigger.Get<AlignmentSideEnum>("side");
            gameTrigger.Character.ChangeAlignementSide(side);
            trigger.Reply($"Alignment set to {side}.");
        }
    }
}
