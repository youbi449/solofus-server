using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public sealed class AdventurerPortalSnapshot
    {
        public AdventurerPortalSnapshot(int id, short cellId)
        {
            Id = id;
            CellId = cellId;
        }

        public int Id { get; }

        public short CellId { get; }
    }

    public sealed class AdventurerAlliedPortalRoute
    {
        public AdventurerAlliedPortalRoute(
            string networkSignature,
            short entryCellId,
            short exitCellId,
            short projectedTargetCellId)
            : this(
                networkSignature,
                entryCellId,
                exitCellId,
                projectedTargetCellId,
                targetActorId: 0,
                targetCellId: -1,
                targetWasAlive: false)
        {
        }

        public AdventurerAlliedPortalRoute(
            string networkSignature,
            short entryCellId,
            short exitCellId,
            short projectedTargetCellId,
            int targetActorId,
            short targetCellId,
            bool targetWasAlive)
        {
            NetworkSignature = networkSignature ?? string.Empty;
            EntryCellId = entryCellId;
            ExitCellId = exitCellId;
            ProjectedTargetCellId = projectedTargetCellId;
            TargetActorId = targetActorId;
            TargetCellId = targetCellId;
            TargetWasAlive = targetWasAlive;
        }

        public string NetworkSignature { get; }

        public short EntryCellId { get; }

        public short ExitCellId { get; }

        public short ProjectedTargetCellId { get; }

        public int TargetActorId { get; }

        public short TargetCellId { get; }

        public bool TargetWasAlive { get; }

        public bool MatchesNetwork(string currentSignature)
        {
            return string.Equals(NetworkSignature, currentSignature, StringComparison.Ordinal);
        }

        public bool MatchesTarget(int actorId, short cellId, bool isAlive)
        {
            return TargetWasAlive
                && isAlive
                && TargetActorId == actorId
                && TargetCellId == cellId;
        }

        public static string BuildNetworkSignature(IEnumerable<AdventurerPortalSnapshot> portals)
        {
            return string.Join(
                "|",
                (portals ?? Enumerable.Empty<AdventurerPortalSnapshot>())
                    .Where(portal => portal != null)
                    .OrderBy(portal => portal.Id)
                    .ThenBy(portal => portal.CellId)
                    .Select(portal => portal.Id + ":" + portal.CellId));
        }
    }
}
