using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Accounts.Gifts;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class GiftCommand : SubCommandContainer
    {
        public GiftCommand()
        {
            Aliases = new[] { "gift" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Account gifts (picked up by any character of the account)";
        }
    }

    public class GiftAddCommand : SubCommand
    {
        public GiftAddCommand()
        {
            Aliases = new[] { "add" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Adds a gift to the account of a character, e.g. .gift add Name 1234:5,2345:1 Bienvenue";
            ParentCommandType = typeof(GiftCommand);

            AddParameter<string>("character", "c", "Character name (connected, or any existing character)");
            AddParameter<string>("items", "i", "gid:quantity[,gid:quantity...] (suffix :max for maximum effects)");
            AddParameter<string>("title", "t", "Gift title", "Cadeau", isOptional: true);
            AddParameter<string>("text", "x", "Gift text", "", isOptional: true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var name = trigger.Get<string>("character");
            var items = GiftManager.Instance.NormalizeItems(trigger.Get<string>("items"), out var error);

            if (items == null)
            {
                trigger.ReplyError(error);
                return;
            }

            var online = World.Instance.GetCharacter(name);
            var accountId = online != null
                ? online.Account.Id
                : WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>("SELECT AccountId FROM characters WHERE Name=@0", name);

            if (accountId == 0)
            {
                trigger.ReplyError("Unknown character " + name);
                return;
            }

            var gift = GiftManager.Instance.Add(accountId, trigger.Get<string>("title"), trigger.Get<string>("text"), items);
            trigger.Reply("Gift #" + gift.Id + " added to account " + accountId + " (" + items + ")");
        }
    }

    public class GiftListCommand : SubCommand
    {
        public GiftListCommand()
        {
            Aliases = new[] { "list" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Lists the pending gifts of a connected character's account";
            ParentCommandType = typeof(GiftCommand);

            AddParameter<string>("character", "c", "Connected character name");
        }

        public override void Execute(TriggerBase trigger)
        {
            var online = World.Instance.GetCharacter(trigger.Get<string>("character"));
            if (online == null)
            {
                trigger.ReplyError("Character not connected");
                return;
            }

            var gifts = GiftManager.Instance.GetPending(online.Account.Id);
            trigger.Reply(gifts.Count + " pending gift(s)" + string.Concat(gifts.Select(x => "\n#" + x.Id + " " + x.Title + " [" + x.Items + "]")));
        }
    }
}
