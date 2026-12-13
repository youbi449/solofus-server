using System;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Handlers.Guilds
{
    /// <summary>Candidatures, recrutement, notes de membres et annuaire de guildes (client 2.73).</summary>
    public class GuildApplicationHandler : WorldHandlerContainer
    {
        public const int MaxPageSize = 100;

        [WorldHandler(GuildSubmitApplicationMessage.Id)]
        public static void HandleGuildSubmitApplicationMessage(WorldClient client, GuildSubmitApplicationMessage message)
        {
            var character = client.Character;
            var guild = GuildManager.Instance.TryGetGuild(message.GuildId);

            if (character.GuildMember != null || guild == null || guild.RecruitmentRecord == null || guild.RecruitmentRecord.RecruitmentType == 0)
                return;

            var previous = GuildApplicationManager.Instance.GetByPlayer(character.Id);
            var record = GuildApplicationManager.Instance.Submit(character, guild.Id, message.ApplyText);
            if (record == null)
                return;

            if (previous != null && previous.GuildId != guild.Id)
                GuildManager.Instance.TryGetGuild(previous.GuildId)?.NotifyApplication(previous, SocialApplicationStateEnum.Deleted);

            SendPlayerApplication(client, record);
            guild.NotifyApplication(record, SocialApplicationStateEnum.Added);
        }

        [WorldHandler(GuildUpdateApplicationMessage.Id)]
        public static void HandleGuildUpdateApplicationMessage(WorldClient client, GuildUpdateApplicationMessage message)
        {
            var character = client.Character;
            var guild = GuildManager.Instance.TryGetGuild(message.GuildId);
            var previous = GuildApplicationManager.Instance.GetByPlayer(character.Id);

            if (character.GuildMember != null || guild == null || previous == null)
                return;

            var oldGuildId = previous.GuildId;
            var record = GuildApplicationManager.Instance.Update(character.Id, guild.Id, message.ApplyText);
            if (record == null)
                return;

            SendPlayerApplication(client, record);

            if (oldGuildId != guild.Id)
            {
                var snapshot = new Database.Guilds.GuildApplicationRecord
                {
                    GuildId = oldGuildId, PlayerId = record.PlayerId, PlayerName = record.PlayerName, Breed = record.Breed, Sex = record.Sex,
                    Level = record.Level, AccountId = record.AccountId, AccountNickname = record.AccountNickname, ApplyText = record.ApplyText, CreationDate = record.CreationDate,
                };
                GuildManager.Instance.TryGetGuild(oldGuildId)?.NotifyApplication(snapshot, SocialApplicationStateEnum.Deleted);
                guild.NotifyApplication(record, SocialApplicationStateEnum.Added);
            }
            else
            {
                guild.NotifyApplication(record, SocialApplicationStateEnum.Updated);
            }
        }

        [WorldHandler(GuildDeleteApplicationRequestMessage.Id)]
        public static void HandleGuildDeleteApplicationRequestMessage(WorldClient client, GuildDeleteApplicationRequestMessage message)
        {
            var record = GuildApplicationManager.Instance.GetByPlayer(client.Character.Id);
            if (record == null)
            {
                client.Send(new GuildApplicationDeletedMessage(true));
                return;
            }

            GuildApplicationManager.Instance.Remove(record.PlayerId);
            client.Send(new GuildApplicationDeletedMessage(true));
            GuildManager.Instance.TryGetGuild(record.GuildId)?.NotifyApplication(record, SocialApplicationStateEnum.Deleted);
        }

        [WorldHandler(GuildGetPlayerApplicationMessage.Id)]
        public static void HandleGuildGetPlayerApplicationMessage(WorldClient client, GuildGetPlayerApplicationMessage message)
        {
            var record = GuildApplicationManager.Instance.GetByPlayer(client.Character.Id);
            if (record == null)
                client.Send(new GuildPlayerNoApplicationInformationMessage());
            else
                SendPlayerApplication(client, record);
        }

        [WorldHandler(GuildListApplicationRequestMessage.Id)]
        public static void HandleGuildListApplicationRequestMessage(WorldClient client, GuildListApplicationRequestMessage message)
        {
            var member = client.Character.GuildMember;
            if (member == null || !member.HasRight(GuildRank.RightManageApplications))
                return;

            var all = GuildApplicationManager.Instance.GetByGuild(member.Guild.Id);
            var page = all.Where(x => x.CreationDate > message.Offset).Take((int)Math.Min(message.Count, MaxPageSize)).ToArray();

            client.Send(new GuildListApplicationAnswerMessage(page.Select(GuildApplicationManager.ToNetwork).ToArray())
            {
                Offset = message.Offset,
                Count = (uint)page.Length,
                Total = (uint)all.Count,
            });
        }

        [WorldHandler(GuildApplicationListenMessage.Id)]
        public static void HandleGuildApplicationListenMessage(WorldClient client, GuildApplicationListenMessage message)
        {
            var member = client.Character.GuildMember;
            member?.Guild.SetApplicationListening(member, message.Listen);
        }

        [WorldHandler(GuildIsThereAnyApplicationMessage.Id)]
        public static void HandleGuildIsThereAnyApplicationMessage(WorldClient client, GuildIsThereAnyApplicationMessage message)
        {
            var member = client.Character.GuildMember;
            if (member == null || !member.HasRight(GuildRank.RightManageApplications))
                return;

            client.Send(new GuildApplicationPresenceMessage(GuildApplicationManager.Instance.CountByGuild(member.Guild.Id) > 0));
        }

        [WorldHandler(GuildApplicationAnswerMessage.Id)]
        public static void HandleGuildApplicationAnswerMessage(WorldClient client, GuildApplicationAnswerMessage message)
        {
            var member = client.Character.GuildMember;
            member?.Guild.AnswerApplication(member, (int)message.PlayerId, message.Accepted);
        }

        [WorldHandler(GuildUpdateNoteMessage.Id)]
        public static void HandleGuildUpdateNoteMessage(WorldClient client, GuildUpdateNoteMessage message)
        {
            var actor = client.Character.GuildMember;
            if (actor == null)
                return;

            actor.Guild.SetMemberNote(actor, actor.Guild.TryGetMember((int)message.MemberId), message.Note);
        }

        [WorldHandler(UpdateRecruitmentInformationMessage.Id)]
        public static void HandleUpdateRecruitmentInformationMessage(WorldClient client, UpdateRecruitmentInformationMessage message)
        {
            var actor = client.Character.GuildMember;
            if (actor == null)
                return;

            if (!actor.Guild.UpdateRecruitment(actor, message.RecruitmentData))
                client.Send(new RecruitmentInformationMessage(actor.Guild.GetRecruitmentInformation()));
        }

        [WorldHandler(GuildJoinAutomaticallyRequestMessage.Id)]
        public static void HandleGuildJoinAutomaticallyRequestMessage(WorldClient client, GuildJoinAutomaticallyRequestMessage message)
        {
            var character = client.Character;
            var guild = GuildManager.Instance.TryGetGuild(message.GuildId);
            var recruitment = guild?.RecruitmentRecord;

            // 1 = recrutement automatique ; le niveau minimum est obligatoire quand il n'est pas facultatif
            if (character.GuildMember != null || recruitment == null || recruitment.RecruitmentType != 1)
                return;

            if (!recruitment.MinLevelFacultative && character.Level < recruitment.MinLevel)
                return;

            if (guild.TryAddMember(character))
                GuildApplicationManager.Instance.Remove(character.Id);
        }

        [WorldHandler(GuildSummaryRequestMessage.Id)]
        public static void HandleGuildSummaryRequestMessage(WorldClient client, GuildSummaryRequestMessage message)
        {
            var guilds = GuildManager.Instance.GetGuilds().Where(x => x.Members.Count > 0 && Matches(x, message));

            switch (message.SortType)
            {
                case 1: guilds = Sort(guilds, x => x.Level, message.SortDescending); break;
                case 2: guilds = Sort(guilds, x => x.Members.Count, message.SortDescending); break;
                case 3: guilds = Sort(guilds, x => x.Members.Max(m => m.IsConnected ? DateTime.MaxValue : (m.LastConnection ?? DateTime.MinValue)), message.SortDescending); break;
                default: guilds = Sort(guilds, x => x.Name.ToLowerInvariant(), message.SortDescending); break;
            }

            var list = guilds.ToList();
            var offset = Math.Max(0, (int)message.Offset);
            var page = list.Skip(offset).Take((int)Math.Min(message.Count, MaxPageSize)).Select(x => x.GetGuildFactSheetInformations()).ToArray();

            client.Send(new GuildSummaryMessage(page)
            {
                Offset = message.Offset,
                Count = (uint)page.Length,
                Total = (uint)list.Count,
            });
        }

        static System.Collections.Generic.IEnumerable<Guild> Sort<TKey>(System.Collections.Generic.IEnumerable<Guild> guilds, Func<Guild, TKey> key, bool descending)
            => descending ? guilds.OrderByDescending(key) : guilds.OrderBy(key);

        static bool Matches(Guild guild, GuildSummaryRequestMessage filter)
        {
            if (!string.IsNullOrWhiteSpace(filter.NameFilter) && guild.Name.IndexOf(filter.NameFilter.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                return false;

            if (filter.HideFullFilter && !guild.CanAddMember())
                return false;

            if (filter.MinLevelFilter > 0 && guild.Level < filter.MinLevelFilter)
                return false;

            if (filter.MaxLevelFilter > 0 && guild.Level > filter.MaxLevelFilter)
                return false;

            var recruitment = guild.RecruitmentRecord;
            if (filter.RecruitmentTypeFilter != null && filter.RecruitmentTypeFilter.Length > 0 &&
                !filter.RecruitmentTypeFilter.Contains(recruitment?.RecruitmentType ?? (byte)0))
                return false;

            if (filter.LanguagesFilter != null && filter.LanguagesFilter.Length > 0)
            {
                var languages = Database.Guilds.GuildRecruitmentRecord.ParseIds(recruitment?.Languages);
                if (!filter.LanguagesFilter.Any(languages.Contains))
                    return false;
            }

            if (filter.CriterionFilter != null && filter.CriterionFilter.Length > 0)
            {
                var criteria = Database.Guilds.GuildRecruitmentRecord.ParseIds(recruitment?.Criteria);
                if (!filter.CriterionFilter.All(criteria.Contains))
                    return false;
            }

            // niveau du joueur que la guilde accepte : borné par le niveau minimum de la fiche
            if (filter.MinPlayerLevelFilter > 0 && (recruitment?.MinLevel ?? 0) < filter.MinPlayerLevelFilter)
                return false;

            if (filter.MaxPlayerLevelFilter > 0 && (recruitment?.MinLevel ?? 0) > filter.MaxPlayerLevelFilter)
                return false;

            if (filter.MinSuccessFilter > 0 && (recruitment?.MinSuccess ?? 0) < filter.MinSuccessFilter)
                return false;

            if (filter.MaxSuccessFilter > 0 && (recruitment?.MinSuccess ?? 0) > filter.MaxSuccessFilter)
                return false;

            return true;
        }

        static void SendPlayerApplication(WorldClient client, Database.Guilds.GuildApplicationRecord record)
        {
            var guild = GuildManager.Instance.TryGetGuild(record.GuildId);
            if (guild == null)
            {
                client.Send(new GuildPlayerNoApplicationInformationMessage());
                return;
            }

            client.Send(new GuildPlayerApplicationInformationMessage(guild.GetGuildInformations(), GuildApplicationManager.ToNetwork(record)));
        }
    }
}
