using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Alliances;
using Stump.Server.WorldServer.Game.Alliances.Prisms;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class PrismCommand : SubCommandContainer
    {
        public PrismCommand()
        {
            Aliases = new[] { "prism" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Alliance prism tools";
        }
    }

    public class PrismPlaceCommand : InGameSubCommand
    {
        public PrismPlaceCommand()
        {
            Aliases = new[] { "place" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Places a prism of your alliance (or of the alliance with the given id) on your current cell (one per subarea)";
            ParentCommandType = typeof(PrismCommand);

            AddParameter<int>("alliance", "a", "Alliance id owning the prism (defaults to yours)", isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var alliance = character.AllianceMember?.Alliance;
            if (trigger.IsArgumentDefined("alliance"))
            {
                alliance = AllianceManager.Instance.GetAlliance(trigger.Get<int>("alliance"));
                if (alliance == null)
                {
                    trigger.ReplyError("Unknown alliance");
                    return;
                }
            }

            switch (PrismManager.Instance.Place(alliance, character.Map, character.Cell.Id, out var prism))
            {
                case PrismPlaceResult.Ok:
                    trigger.Reply($"Prism placed in subarea {prism.SubAreaId} for alliance {prism.Alliance.Name}");
                    break;
                case PrismPlaceResult.NoAlliance:
                    trigger.ReplyError("You must belong to an alliance");
                    break;
                case PrismPlaceResult.SubAreaTaken:
                    trigger.ReplyError("This subarea already has a prism");
                    break;
                default:
                    trigger.ReplyError("This map has no subarea");
                    break;
            }
        }
    }

    public class PrismRemoveCommand : InGameSubCommand
    {
        public PrismRemoveCommand()
        {
            Aliases = new[] { "remove" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Removes the prism of your current subarea";
            ParentCommandType = typeof(PrismCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var subArea = trigger.Character.Map.SubArea;
            trigger.Reply(subArea != null && PrismManager.Instance.Remove(subArea.Id) ? "Prism removed" : "No prism here");
        }
    }

    public class PrismAttackCommand : InGameSubCommand
    {
        public PrismAttackCommand()
        {
            Aliases = new[] { "attack" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Attacks the prism of your current map ignoring alliance, level and state (test aid)";
            ParentCommandType = typeof(PrismCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var error = PrismManager.Instance.Attack(trigger.Character, out _, true);
            if (error == PrismAttackError.Ok)
                trigger.Reply("Prism fight started");
            else
                trigger.ReplyError("Cannot attack the prism: " + error);
        }
    }

    public class PrismStateCommand : InGameSubCommand
    {
        public PrismStateCommand()
        {
            Aliases = new[] { "state" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Sets the state of the prism of your current subarea (0 normal, 1 weakened, 2 vulnerable, 3 protected, 4 inhibited)";
            ParentCommandType = typeof(PrismCommand);

            AddParameter<int>("state", "s", "Prism state");
            AddParameter<int>("minutes", "m", "Minutes before the state evolves", isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var subArea = trigger.Character.Map.SubArea;
            var state = trigger.Get<int>("state");
            var minutes = trigger.IsArgumentDefined("minutes") ? trigger.Get<int>("minutes") : 0;
            trigger.Reply(subArea != null && state >= 0 && state <= 4 && PrismManager.Instance.SetState(subArea.Id, (sbyte)state, minutes)
                ? "Prism state updated"
                : "No prism here or invalid state");
        }
    }

    public class PrismListCommand : SubCommand
    {
        public PrismListCommand()
        {
            Aliases = new[] { "list" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Lists every prism";
            ParentCommandType = typeof(PrismCommand);
        }

        public override void Execute(TriggerBase trigger)
        {
            var prisms = PrismManager.Instance.All();
            trigger.Reply($"{prisms.Count} prism(s)");
            foreach (var prism in prisms.OrderBy(x => x.SubAreaId))
                trigger.Reply($"- subarea {prism.SubAreaId} map {prism.Map.Id} alliance {prism.Alliance.Name} state {prism.State}");
        }
    }
}
