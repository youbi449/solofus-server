using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.TreasureHunts;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class TreasureHuntCommand : SubCommandContainer
    {
        public TreasureHuntCommand()
        {
            Aliases = new[] { "hunt" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Treasure hunt tools";
        }
    }

    public class TreasureHuntStartCommand : InGameSubCommand
    {
        public TreasureHuntStartCommand()
        {
            Aliases = new[] { "start" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Starts a classic treasure hunt from your current map (the NPC that normally starts it is not in the data)";
            ParentCommandType = typeof(TreasureHuntCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var result = TreasureHuntManager.Instance.StartClassic(trigger.Character);
            if (result != TreasureHuntManager.RequestOk)
            {
                trigger.Character.Client.Send(new TreasureHuntRequestAnswerMessage(TreasureHuntManager.TypeClassic, (sbyte)result));
                trigger.ReplyError("Hunt refused (" + result + ")");
            }
        }
    }

    public class TreasureHuntLegendaryCommand : InGameSubCommand
    {
        public TreasureHuntLegendaryCommand()
        {
            Aliases = new[] { "legendary" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Opens the legendary hunt window; with --give <id>, gives the map of that legendary hunt first";
            ParentCommandType = typeof(TreasureHuntCommand);

            AddParameter<int>("give", "g", "Legendary hunt id whose map item is given", isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            if (trigger.IsArgumentDefined("give"))
            {
                var data = TreasureHuntManager.LegendaryHunts.FirstOrDefault(x => x.Id == trigger.Get<int>("give"));
                var template = data == null ? null : ItemManager.Instance.TryGetTemplate(data.MapItemId);
                if (template == null)
                {
                    trigger.ReplyError("Unknown legendary hunt or map item");
                    return;
                }

                character.Inventory.AddItem(template);
            }

            character.Client.Send(new TreasureHuntShowLegendaryUIMessage(TreasureHuntManager.Instance.GetAvailableLegendary(character)));
        }
    }

    public class TreasureHuntGotoCommand : InGameSubCommand
    {
        public TreasureHuntGotoCommand()
        {
            Aliases = new[] { "goto" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Teleports you to the map the next hint (flag or dig) points to; --wrong picks a neighbouring map instead";
            ParentCommandType = typeof(TreasureHuntCommand);

            AddParameter<bool>("wrong", "w", "Teleports next to the right map instead", isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var map = TreasureHuntManager.Instance.NextTargetMap(character, trigger.IsArgumentDefined("wrong"));
            if (map == null)
            {
                trigger.ReplyError("No target map");
                return;
            }

            character.Teleport(map, map.GetRandomFreePosition().Cell);
            trigger.Reply("Teleported to map " + map.Id + " [" + map.Position.X + "," + map.Position.Y + "]");
        }
    }
}
