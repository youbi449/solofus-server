using System;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;

namespace Stump.Server.WorldServer.Handlers.Misc
{
    /// <summary>Signalement de joueur (fenêtre Report du client) : enregistré pour le staff, une réponse succès / échec.</summary>
    public class ReportHandler : WorldHandlerContainer
    {
        public const int MaxCategory = 10;
        public const int MaxDescriptionLength = 4000;
        public static readonly TimeSpan RepeatDelay = TimeSpan.FromMinutes(1);

        [WorldHandler(ReportRequestMessage.Id)]
        public static void HandleReportRequestMessage(WorldClient client, ReportRequestMessage message)
        {
            client.Send(new ReportResponseMessage(Register(client, message)));
        }

        static bool Register(WorldClient client, ReportRequestMessage message)
        {
            var reporter = client.Character;
            var categories = (message.Categories ?? new byte[0]).Distinct().ToArray();
            var description = message.Description ?? "";

            if (reporter == null || categories.Length == 0 || categories.Any(x => x == 0 || x > MaxCategory) || description.Length > MaxDescriptionLength)
                return false;

            var database = WorldServer.Instance.DBAccessor.Database;
            var targetId = (int)message.TargetId;
            var target = Game.World.Instance.GetCharacter(targetId);
            var targetName = target != null ? target.Name : database.ExecuteScalar<string>("SELECT Name FROM characters WHERE Id=@0", targetId);

            if (string.IsNullOrEmpty(targetName) || targetId == reporter.Id)
                return false;

            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (database.ExecuteScalar<int>(PlayerReportRelator.CountRecent, reporter.Account.Id, targetId, now - (long)RepeatDelay.TotalMilliseconds) > 0)
                return false;

            var record = new PlayerReportRecord
            {
                ReporterAccountId = reporter.Account.Id,
                ReporterCharacterId = reporter.Id,
                ReporterName = reporter.Name,
                TargetCharacterId = targetId,
                TargetName = targetName,
                Categories = string.Join(",", categories),
                Description = description,
                MapId = reporter.Map != null ? reporter.Map.Id : 0,
                CreationDate = now,
            };

            WorldServer.Instance.IOTaskPool.AddMessage(() => database.Insert(record));
            return true;
        }
    }
}
