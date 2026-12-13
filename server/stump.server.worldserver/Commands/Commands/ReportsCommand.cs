using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Database.Accounts;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class ReportsCommand : CommandBase
    {
        public ReportsCommand()
        {
            Aliases = new[] { "reports" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Lists the last player reports";

            AddParameter("count", "n", "How many reports (default 10)", 10, isOptional: true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var reports = WorldServer.Instance.DBAccessor.Database.Fetch<PlayerReportRecord>(PlayerReportRelator.FetchLast, Math.Min(50, trigger.Get<int>("count")));
            trigger.Reply(reports.Count + " report(s)" + string.Concat(reports.Select(x =>
                "\n#" + x.Id + " " + x.ReporterName + " -> " + x.TargetName + " [" + x.Categories + "] " + x.Description)));
        }
    }
}
