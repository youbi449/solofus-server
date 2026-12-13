using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Items.ServerMarket;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class ServerMarketCommand : SubCommandContainer
    {
        public ServerMarketCommand()
        {
            Aliases = new[] { "servermarket", "hdvserver", "hdvauto" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Provides commands to test and manage the server-controlled HDV market";
        }
    }

    public class ServerMarketEvaluateCommand : InGameSubCommand
    {
        public ServerMarketEvaluateCommand()
        {
            Aliases = new[] { "eval", "evaluate", "force" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Forces server buy/refuse evaluation of player HDV listings without waiting one hour";
            ParentCommandType = typeof(ServerMarketCommand);

            AddParameter("scope", "scope", "Use 'me' for your listings or 'all' for every player listing", "me", true);
            AddParameter<int>("itemId", "item", "Optional item id filter", 0, true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var scope = trigger.Get<string>("scope");
            var itemId = trigger.Get<int>("itemId");

            var all = string.Equals(scope, "all", System.StringComparison.OrdinalIgnoreCase);
            var ownerAccountId = all ? (int?)null : trigger.Character.Account.Id;
            var itemFilter = itemId > 0 ? (int?)itemId : null;

            var result = ServerMarketManager.Instance.ForceEvaluatePlayerListings(ownerAccountId, itemFilter);

            trigger.ReplyBold("Server market forced evaluation: {0} listing(s) checked.", result.EvaluatedListings);
            trigger.Reply("Bought: {0} listing(s), {1} lot(s), {2} kamas created.",
                result.BoughtListings, result.BoughtLots, result.KamasCreated);
            trigger.Reply("Expired/refused: {0} listing(s), {1} lot(s).",
                result.ExpiredListings, result.ExpiredLots);

            if (!all)
                trigger.Reply("Scope: your account only. Use '.servermarket eval all' to force every player listing.");
        }
    }
}
