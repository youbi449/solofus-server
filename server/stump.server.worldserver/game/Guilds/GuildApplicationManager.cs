using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Guilds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Guilds
{
    public enum SocialApplicationStateEnum : byte
    {
        Added = 0,
        Deleted = 1,
        Updated = 2,
    }

    /// <summary>Candidatures de guilde : une par joueur, conservées en mémoire et écrites à chaque changement.</summary>
    public class GuildApplicationManager : DataManager<GuildApplicationManager>
    {
        public const int MaxApplyTextLength = 255;

        readonly object m_lock = new object();
        readonly Dictionary<int, GuildApplicationRecord> m_byPlayer = new Dictionary<int, GuildApplicationRecord>();

        [Initialization(InitializationPass.Sixth)]
        public override void Initialize()
        {
            foreach (var record in Database.Query<GuildApplicationRecord>(GuildApplicationRelator.FetchQuery))
                m_byPlayer[record.PlayerId] = record;
        }

        static long NowMs() => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;

        public GuildApplicationRecord GetByPlayer(int playerId)
        {
            lock (m_lock)
                return m_byPlayer.TryGetValue(playerId, out var record) ? record : null;
        }

        public IReadOnlyList<GuildApplicationRecord> GetByGuild(int guildId)
        {
            lock (m_lock)
                return m_byPlayer.Values.Where(x => x.GuildId == guildId).OrderBy(x => x.CreationDate).ToList();
        }

        public int CountByGuild(int guildId)
        {
            lock (m_lock)
                return m_byPlayer.Values.Count(x => x.GuildId == guildId);
        }

        /// <summary>Dépose ou remplace la candidature du joueur ; null si le texte est trop long.</summary>
        public GuildApplicationRecord Submit(Character character, int guildId, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaxApplyTextLength)
                return null;

            var record = new GuildApplicationRecord
            {
                GuildId = guildId,
                PlayerId = character.Id,
                PlayerName = character.Name,
                Breed = (byte)character.Breed.Id,
                Sex = character.Sex == Stump.DofusProtocol.Enums.SexTypeEnum.SEX_FEMALE,
                Level = character.Level,
                AccountId = character.Account.Id,
                AccountNickname = character.Account.Nickname ?? "",
                ApplyText = text,
                CreationDate = NowMs(),
            };

            lock (m_lock)
                m_byPlayer[record.PlayerId] = record;

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                Database.Execute("DELETE FROM guild_applications WHERE PlayerId=@0", record.PlayerId);
                Database.Insert(record);
            });

            return record;
        }

        /// <summary>Change le texte (et la guilde visée) sans changer la date de dépôt.</summary>
        public GuildApplicationRecord Update(int playerId, int guildId, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaxApplyTextLength)
                return null;

            GuildApplicationRecord record;
            lock (m_lock)
            {
                if (!m_byPlayer.TryGetValue(playerId, out record))
                    return null;

                record.GuildId = guildId;
                record.ApplyText = text;
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("UPDATE guild_applications SET GuildId=@0, ApplyText=@1 WHERE PlayerId=@2", guildId, text, playerId));

            return record;
        }

        public bool Remove(int playerId)
        {
            lock (m_lock)
            {
                if (!m_byPlayer.Remove(playerId))
                    return false;
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("DELETE FROM guild_applications WHERE PlayerId=@0", playerId));
            return true;
        }

        public void RemoveByGuild(int guildId)
        {
            lock (m_lock)
            {
                foreach (var id in m_byPlayer.Values.Where(x => x.GuildId == guildId).Select(x => x.PlayerId).ToList())
                    m_byPlayer.Remove(id);
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("DELETE FROM guild_applications WHERE GuildId=@0", guildId));
        }

        public static SocialApplicationInformation ToNetwork(GuildApplicationRecord record)
        {
            var online = World.Instance.GetCharacter(record.PlayerId);

            return new SocialApplicationInformation
            {
                PlayerInfo = new ApplicationPlayerInformation
                {
                    PlayerId = record.PlayerId,
                    PlayerName = record.PlayerName,
                    Breed = record.Breed,
                    Sex = record.Sex,
                    Level = online?.Level ?? record.Level,
                    AccountId = record.AccountId,
                    AccountTag = "",
                    AccountNickname = record.AccountNickname,
                    Status = online?.Status ?? new PlayerStatus((sbyte)Stump.DofusProtocol.Enums.PlayerStatusEnum.PLAYER_STATUS_OFFLINE),
                },
                ApplyText = record.ApplyText,
                CreationDate = record.CreationDate,
            };
        }
    }
}
