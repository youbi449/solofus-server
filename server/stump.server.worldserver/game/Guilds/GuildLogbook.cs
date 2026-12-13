using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Guilds;

namespace Stump.Server.WorldServer.Game.Guilds
{
    /// <summary>
    /// Journal de guilde 2.73 : deux listes (generale, coffre) des derniers evenements, enregistrees en base ; le coffre n'est
    /// montre qu'aux rangs qui ont le droit de l'ouvrir.
    /// </summary>
    public class GuildLogbook
    {
        public const int MaxEntriesPerList = 200;

        readonly List<GuildLogbookRecord> m_records = new List<GuildLogbookRecord>();
        readonly Queue<GuildLogbookRecord> m_deleted = new Queue<GuildLogbookRecord>();
        readonly object m_locker = new object();

        public GuildLogbook(Guild guild, IEnumerable<GuildLogbookRecord> records)
        {
            Guild = guild;
            m_records.AddRange(records.OrderBy(x => x.Date));
        }

        public Guild Guild { get; }

        public int Count => m_records.Count;

        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        void Add(byte kind, Action<GuildLogbookRecord> fill)
        {
            var record = new GuildLogbookRecord { GuildId = Guild.Id, Kind = kind, Date = Now, IsNew = true };
            fill(record);

            lock (m_locker)
            {
                m_records.Add(record);
                var sameList = m_records.Where(x => x.IsChest == record.IsChest).OrderBy(x => x.Date).ToList();
                foreach (var old in sameList.Take(Math.Max(0, sameList.Count - MaxEntriesPerList)))
                {
                    m_records.Remove(old);
                    if (!old.IsNew)
                        m_deleted.Enqueue(old);
                }
            }

            Guild.IsDirty = true;
        }

        public void LogChest(int playerId, string playerName, int eventType, int itemId, int quantity, int sourceTab, int destinationTab)
        {
            Add(GuildLogbookRecord.KindChest, r =>
            {
                r.PlayerId = playerId;
                r.PlayerName = playerName ?? string.Empty;
                r.EventType = eventType;
                r.ItemId = itemId;
                r.Quantity = quantity;
                r.SourceTab = sourceTab;
                r.DestinationTab = destinationTab;
            });
        }

        public void LogUnlockTab() => Add(GuildLogbookRecord.KindUnlockTab, r => { });

        public void LogPlayerFlow(int playerId, string playerName, int eventType)
        {
            Add(GuildLogbookRecord.KindPlayerFlow, r =>
            {
                r.PlayerId = playerId;
                r.PlayerName = playerName ?? string.Empty;
                r.EventType = eventType;
            });
        }

        public void LogLevelUp(int level) => Add(GuildLogbookRecord.KindLevelUp, r => r.Level = level);

        public void LogRank(int activityType, int rankId, string rankName)
        {
            Add(GuildLogbookRecord.KindRank, r =>
            {
                r.EventType = activityType;
                r.RankId = rankId;
                r.RankName = rankName ?? string.Empty;
            });
        }

        public void LogPlayerRank(int sourceId, string sourceName, int targetId, string targetName, int rankId, string rankName)
        {
            Add(GuildLogbookRecord.KindPlayerRank, r =>
            {
                r.PlayerId = sourceId;
                r.PlayerName = sourceName ?? string.Empty;
                r.TargetId = targetId;
                r.TargetName = targetName ?? string.Empty;
                r.RankId = rankId;
                r.RankName = rankName ?? string.Empty;
            });
        }

        static GuildLogbookEntryBasicInformation ToNetwork(GuildLogbookRecord r)
        {
            switch (r.Kind)
            {
                case GuildLogbookRecord.KindChest:
                    return new GuildLogbookChestActivity
                    {
                        ObjectId = r.Id,
                        Date = r.Date,
                        PlayerId = r.PlayerId,
                        PlayerName = r.PlayerName,
                        EventType = (byte)r.EventType,
                        Quantity = r.Quantity,
                        Object = new ObjectItemNotInContainer((uint)r.ItemId, new ObjectEffect[0], 0, (uint)r.Quantity),
                        SourceTabId = r.SourceTab,
                        DestinationTabId = r.DestinationTab,
                    };
                case GuildLogbookRecord.KindUnlockTab:
                    return new GuildUnlockNewTabActivity { ObjectId = r.Id, Date = r.Date };
                case GuildLogbookRecord.KindPlayerFlow:
                    return new GuildPlayerFlowActivity { ObjectId = r.Id, Date = r.Date, PlayerId = r.PlayerId, PlayerName = r.PlayerName, PlayerFlowEventType = (byte)r.EventType };
                case GuildLogbookRecord.KindLevelUp:
                    return new GuildLevelUpActivity { ObjectId = r.Id, Date = r.Date, NewGuildLevel = (byte)r.Level };
                case GuildLogbookRecord.KindRank:
                    return new GuildRankActivity { ObjectId = r.Id, Date = r.Date, RankActivityType = (byte)r.EventType, GuildRankMinimalInfos = new RankMinimalInformation { ObjectId = r.RankId, Name = r.RankName } };
                case GuildLogbookRecord.KindPlayerRank:
                    return new GuildPlayerRankUpdateActivity
                    {
                        ObjectId = r.Id,
                        Date = r.Date,
                        GuildRankMinimalInfos = new RankMinimalInformation { ObjectId = r.RankId, Name = r.RankName },
                        SourcePlayerId = r.PlayerId,
                        TargetPlayerId = r.TargetId,
                        SourcePlayerName = r.PlayerName,
                        TargetPlayerName = r.TargetName,
                    };
                default:
                    return null;
            }
        }

        public GuildLogbookInformationMessage GetNetworkMessage(bool includeChest)
        {
            lock (m_locker)
            {
                var general = m_records.Where(x => !x.IsChest).OrderByDescending(x => x.Date).Select(ToNetwork).Where(x => x != null).ToArray();
                var chest = includeChest
                    ? m_records.Where(x => x.IsChest).OrderByDescending(x => x.Date).Select(ToNetwork).Where(x => x != null).ToArray()
                    : new GuildLogbookEntryBasicInformation[0];
                return new GuildLogbookInformationMessage(general, chest);
            }
        }

        public void Save(Stump.ORM.Database database)
        {
            lock (m_locker)
            {
                foreach (var record in m_records.Where(x => x.IsNew).ToList())
                {
                    database.Insert(record);
                    record.IsNew = false;
                }

                while (m_deleted.Count > 0)
                    database.Delete(m_deleted.Dequeue());
            }
        }
    }
}
