using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Alliances;
using Stump.Server.WorldServer.Game.Dialogs.Alliances;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Handlers.Alliances
{
    /// <summary>Alliances 2.73 : création, appartenance, rangs, candidatures, annuaire, message du jour et bulletin.</summary>
    public class AllianceHandler : WorldHandlerContainer
    {
        public const int MaxPageSize = 100;

        // ---- connexion : le client demande les rangs quand son cadre social est prêt --------------------

        [WorldHandler(AllianceRanksRequestMessage.Id)]
        public static void HandleAllianceRanksRequestMessage(WorldClient client, AllianceRanksRequestMessage message)
        {
            var member = client.Character.AllianceMember;

            if (member == null)
                client.Send(new AllianceRanksMessage(new RankInformation[0]));
            else
                member.Alliance.SendState(member);
        }

        [WorldHandler(AllianceGetPlayerApplicationMessage.Id)]
        public static void HandleAllianceGetPlayerApplicationMessage(WorldClient client, AllianceGetPlayerApplicationMessage message)
        {
            var record = AllianceManager.Instance.GetApplication(client.Character.Id);

            if (record == null)
                client.Send(new AlliancePlayerNoApplicationInformationMessage());
            else
                SendPlayerApplication(client, record);
        }

        [WorldHandler(AllianceInsiderInfoRequestMessage.Id)]
        public static void HandleAllianceInsiderInfoRequestMessage(WorldClient client, AllianceInsiderInfoRequestMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member != null)
                client.Send(member.Alliance.GetInsiderInfo());
        }

        [WorldHandler(AllianceGetRecruitmentInformationMessage.Id)]
        public static void HandleAllianceGetRecruitmentInformationMessage(WorldClient client, AllianceGetRecruitmentInformationMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member != null)
                client.Send(new AllianceRecruitmentInformationMessage(member.Alliance.GetRecruitmentInformation()));
        }

        [WorldHandler(AllianceMemberStartWarningOnConnectionMessage.Id)]
        public static void HandleAllianceMemberStartWarningOnConnectionMessage(WorldClient client, AllianceMemberStartWarningOnConnectionMessage message)
        {
        }

        [WorldHandler(AllianceMemberStopWarningOnConnectionMessage.Id)]
        public static void HandleAllianceMemberStopWarningOnConnectionMessage(WorldClient client, AllianceMemberStopWarningOnConnectionMessage message)
        {
        }

        // ---- création et modification ---------------------------------------------------------------------

        [WorldHandler(AllianceCreationValidMessage.Id)]
        public static void HandleAllianceCreationValidMessage(WorldClient client, AllianceCreationValidMessage message)
        {
            (client.Character.Dialog as AllianceCreationPanel)?.Create(message.AllianceName, message.AllianceTag, message.AllianceEmblem);
        }

        [WorldHandler(AllianceModificationValidMessage.Id)]
        public static void HandleAllianceModificationValidMessage(WorldClient client, AllianceModificationValidMessage message)
        {
            (client.Character.Dialog as AllianceModificationPanel)?.Modify(message.AllianceName, message.AllianceTag, message.Alliancemblem);
        }

        [WorldHandler(AllianceModificationNameAndTagValidMessage.Id)]
        public static void HandleAllianceModificationNameAndTagValidMessage(WorldClient client, AllianceModificationNameAndTagValidMessage message)
        {
            (client.Character.Dialog as AllianceModificationPanel)?.Modify(message.AllianceName, message.AllianceTag, null);
        }

        [WorldHandler(AllianceModificationEmblemValidMessage.Id)]
        public static void HandleAllianceModificationEmblemValidMessage(WorldClient client, AllianceModificationEmblemValidMessage message)
        {
            (client.Character.Dialog as AllianceModificationPanel)?.Modify(null, null, message.Alliancemblem);
        }

        // ---- invitations -------------------------------------------------------------------------------------

        [WorldHandler(AllianceInvitationMessage.Id)]
        public static void HandleAllianceInvitationMessage(WorldClient client, AllianceInvitationMessage message)
        {
            var target = World.Instance.GetCharacter((int)message.TargetId);
            AllianceManager.Instance.Invite(client.Character, target);
        }

        [WorldHandler(AllianceInvitationAnswerMessage.Id)]
        public static void HandleAllianceInvitationAnswerMessage(WorldClient client, AllianceInvitationAnswerMessage message)
        {
            AllianceManager.Instance.AnswerInvitation(client.Character, message.Accept);
        }

        // ---- membres ---------------------------------------------------------------------------------------------

        [WorldHandler(AllianceKickRequestMessage.Id)]
        public static void HandleAllianceKickRequestMessage(WorldClient client, AllianceKickRequestMessage message)
        {
            var member = client.Character.AllianceMember;
            member?.Alliance.Kick(member, (int)message.KickedId);
        }

        [WorldHandler(AllianceChangeMemberRankMessage.Id)]
        public static void HandleAllianceChangeMemberRankMessage(WorldClient client, AllianceChangeMemberRankMessage message)
        {
            var member = client.Character.AllianceMember;
            member?.Alliance.ChangeMemberRank(member, (int)message.MemberId, message.RankId);
        }

        // ---- rangs et droits ------------------------------------------------------------------------------------

        [WorldHandler(AllianceRankCreateRequestMessage.Id)]
        public static void HandleAllianceRankCreateRequestMessage(WorldClient client, AllianceRankCreateRequestMessage message)
        {
            Reply(client, member => member.Alliance.CreateRank(member, message.ParentRankId, message.GfxId, message.Name));
        }

        [WorldHandler(AllianceRankUpdateRequestMessage.Id)]
        public static void HandleAllianceRankUpdateRequestMessage(WorldClient client, AllianceRankUpdateRequestMessage message)
        {
            Reply(client, member => member.Alliance.UpdateRank(member, message.Rank.ObjectId, message.Rank.Name, message.Rank.GfxId));
        }

        [WorldHandler(AllianceAllRanksUpdateRequestMessage.Id)]
        public static void HandleAllianceAllRanksUpdateRequestMessage(WorldClient client, AllianceAllRanksUpdateRequestMessage message)
        {
            Reply(client, member => member.Alliance.ReorderRanks(member, message.Ranks ?? new RankInformation[0]));
        }

        [WorldHandler(AllianceRankRemoveRequestMessage.Id)]
        public static void HandleAllianceRankRemoveRequestMessage(WorldClient client, AllianceRankRemoveRequestMessage message)
        {
            Reply(client, member => member.Alliance.RemoveRank(member, message.RankId, message.NewRankId));
        }

        [WorldHandler(AllianceRightsUpdateMessage.Id)]
        public static void HandleAllianceRightsUpdateMessage(WorldClient client, AllianceRightsUpdateMessage message)
        {
            Reply(client, member => member.Alliance.UpdateRankRights(member, message.RankId, message.Rights));
        }

        /// <summary>Le client n'a pas d'accusé pour les rangs : en cas de refus on lui renvoie l'état réel.</summary>
        static void Reply(WorldClient client, Func<AllianceMember, bool> action)
        {
            var member = client.Character.AllianceMember;
            if (member == null)
                return;

            if (!action(member))
                client.Send(new AllianceRanksMessage(member.Alliance.Ranks.Select(x => x.GetNetworkRank()).ToArray()));
        }

        // ---- message du jour et bulletin --------------------------------------------------------------------------

        [WorldHandler(AllianceMotdSetRequestMessage.Id)]
        public static void HandleAllianceMotdSetRequestMessage(WorldClient client, AllianceMotdSetRequestMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member == null)
                return;

            var error = member.Alliance.SetMotd(member, message.Content);
            if (error >= 0)
                client.Send(new AllianceMotdSetErrorMessage { Reason = error });
        }

        [WorldHandler(AllianceBulletinSetRequestMessage.Id)]
        public static void HandleAllianceBulletinSetRequestMessage(WorldClient client, AllianceBulletinSetRequestMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member == null)
                return;

            var error = member.Alliance.SetBulletin(member, message.Content);
            if (error >= 0)
                client.Send(new AllianceBulletinSetErrorMessage { Reason = error });
        }

        // ---- fiche et annuaire -----------------------------------------------------------------------------------------

        [WorldHandler(AllianceFactsRequestMessage.Id)]
        public static void HandleAllianceFactsRequestMessage(WorldClient client, AllianceFactsRequestMessage message)
        {
            var alliance = AllianceManager.Instance.GetAlliance((int)message.AllianceId);

            if (alliance == null)
                client.Send(new AllianceFactsErrorMessage(message.AllianceId));
            else
                client.Send(alliance.GetFacts());
        }

        [WorldHandler(AllianceSummaryRequestMessage.Id)]
        public static void HandleAllianceSummaryRequestMessage(WorldClient client, AllianceSummaryRequestMessage message)
        {
            IEnumerable<Alliance> alliances = AllianceManager.Instance.All().Where(x => x.Members.Count > 0 && Matches(x, message));

            switch (message.SortType)
            {
                case 1: alliances = Sort(alliances, x => x.Tag.ToLowerInvariant(), message.SortDescending); break;
                case 3: alliances = Sort(alliances, x => x.Members.Count, message.SortDescending); break;
                case 2: alliances = Sort(alliances, x => 0, message.SortDescending); break;
                default: alliances = Sort(alliances, x => x.Name.ToLowerInvariant(), message.SortDescending); break;
            }

            var list = alliances.ToList();
            var offset = Math.Max(0, (int)message.Offset);
            var page = list.Skip(offset).Take((int)Math.Min(message.Count, MaxPageSize)).Select(x => x.GetFactSheet()).ToArray();

            client.Send(new AllianceSummaryMessage(page)
            {
                Offset = message.Offset,
                Count = (uint)page.Length,
                Total = (uint)list.Count,
            });
        }

        static IEnumerable<Alliance> Sort<TKey>(IEnumerable<Alliance> alliances, Func<Alliance, TKey> key, bool descending)
            => descending ? alliances.OrderByDescending(key) : alliances.OrderBy(key);

        static bool Matches(Alliance alliance, AllianceSummaryRequestMessage filter)
        {
            var text = (filter.TextFilter ?? "").Trim();
            if (text.Length > 0)
            {
                var byName = alliance.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                var byTag = alliance.Tag.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

                // 0 : nom ou tag ; 1 : nom ; 2 : tag
                if (filter.FilterType == 1 ? !byName : filter.FilterType == 2 ? !byTag : !(byName || byTag))
                    return false;
            }

            if (filter.HideFullFilter && !alliance.CanAddMember())
                return false;

            var recruitment = alliance.RecruitmentRecord;
            if (filter.RecruitmentTypeFilter != null && filter.RecruitmentTypeFilter.Length > 0 &&
                !filter.RecruitmentTypeFilter.Contains(recruitment?.RecruitmentType ?? (byte)0))
                return false;

            if (filter.LanguagesFilter != null && filter.LanguagesFilter.Length > 0)
            {
                var languages = GuildRecruitmentIds.Parse(recruitment?.Languages);
                if (!filter.LanguagesFilter.Any(languages.Contains))
                    return false;
            }

            if (filter.CriterionFilter != null && filter.CriterionFilter.Length > 0)
            {
                var criteria = GuildRecruitmentIds.Parse(recruitment?.Criteria);
                if (!filter.CriterionFilter.All(criteria.Contains))
                    return false;
            }

            var minLevel = recruitment?.MinLevel ?? 0;
            if (filter.MinPlayerLevelFilter > 0 && minLevel < filter.MinPlayerLevelFilter)
                return false;

            if (filter.MaxPlayerLevelFilter > 0 && minLevel > filter.MaxPlayerLevelFilter)
                return false;

            return true;
        }

        // ---- recrutement ----------------------------------------------------------------------------------------------------

        [WorldHandler(AllianceUpdateRecruitmentInformationMessage.Id)]
        public static void HandleAllianceUpdateRecruitmentInformationMessage(WorldClient client, AllianceUpdateRecruitmentInformationMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member == null)
                return;

            if (!member.Alliance.UpdateRecruitment(member, message.RecruitmentData))
                client.Send(new AllianceRecruitmentInformationMessage(member.Alliance.GetRecruitmentInformation()));
        }

        [WorldHandler(AllianceJoinAutomaticallyRequestMessage.Id)]
        public static void HandleAllianceJoinAutomaticallyRequestMessage(WorldClient client, AllianceJoinAutomaticallyRequestMessage message)
        {
            var character = client.Character;
            var alliance = AllianceManager.Instance.GetAlliance(message.AllianceId);
            var recruitment = alliance?.RecruitmentRecord;

            if (character.AllianceMember != null || recruitment == null || recruitment.RecruitmentType != 1)
                return;

            if (!recruitment.MinLevelFacultative && character.Level < recruitment.MinLevel)
                return;

            if (alliance.AddMember(character))
                AllianceManager.Instance.RemoveApplication(character.Id);
        }

        // ---- candidatures --------------------------------------------------------------------------------------------------------

        [WorldHandler(AllianceSubmitApplicationMessage.Id)]
        public static void HandleAllianceSubmitApplicationMessage(WorldClient client, AllianceSubmitApplicationMessage message)
        {
            var character = client.Character;
            var alliance = AllianceManager.Instance.GetAlliance(message.AllianceId);

            if (character.AllianceMember != null || alliance == null || alliance.RecruitmentRecord == null || alliance.RecruitmentRecord.RecruitmentType == 0)
                return;

            var previous = AllianceManager.Instance.GetApplication(character.Id);
            var record = AllianceManager.Instance.SubmitApplication(character, alliance.Id, message.ApplyText);
            if (record == null)
                return;

            if (previous != null && previous.AllianceId != alliance.Id)
                AllianceManager.Instance.GetAlliance(previous.AllianceId)?.NotifyApplication(previous, SocialApplicationStateEnum.Deleted);

            SendPlayerApplication(client, record);
            alliance.NotifyApplication(record, SocialApplicationStateEnum.Added);
        }

        [WorldHandler(AllianceUpdateApplicationMessage.Id)]
        public static void HandleAllianceUpdateApplicationMessage(WorldClient client, AllianceUpdateApplicationMessage message)
        {
            var character = client.Character;
            var alliance = AllianceManager.Instance.GetAlliance(message.AllianceId);
            var previous = AllianceManager.Instance.GetApplication(character.Id);

            if (character.AllianceMember != null || alliance == null || previous == null)
                return;

            var oldAllianceId = previous.AllianceId;
            var record = AllianceManager.Instance.UpdateApplication(character.Id, alliance.Id, message.ApplyText);
            if (record == null)
                return;

            SendPlayerApplication(client, record);

            if (oldAllianceId != alliance.Id)
            {
                var snapshot = new Database.Alliances.AllianceApplicationRecord
                {
                    AllianceId = oldAllianceId, PlayerId = record.PlayerId, PlayerName = record.PlayerName, Breed = record.Breed, Sex = record.Sex,
                    Level = record.Level, AccountId = record.AccountId, AccountNickname = record.AccountNickname, ApplyText = record.ApplyText, CreationDate = record.CreationDate,
                };
                AllianceManager.Instance.GetAlliance(oldAllianceId)?.NotifyApplication(snapshot, SocialApplicationStateEnum.Deleted);
                alliance.NotifyApplication(record, SocialApplicationStateEnum.Added);
            }
            else
            {
                alliance.NotifyApplication(record, SocialApplicationStateEnum.Updated);
            }
        }

        [WorldHandler(AllianceDeleteApplicationRequestMessage.Id)]
        public static void HandleAllianceDeleteApplicationRequestMessage(WorldClient client, AllianceDeleteApplicationRequestMessage message)
        {
            var record = AllianceManager.Instance.GetApplication(client.Character.Id);
            if (record != null)
            {
                AllianceManager.Instance.RemoveApplication(record.PlayerId);
                AllianceManager.Instance.GetAlliance(record.AllianceId)?.NotifyApplication(record, SocialApplicationStateEnum.Deleted);
            }

            client.Send(new AllianceApplicationDeletedMessage(true));
        }

        [WorldHandler(AllianceListApplicationRequestMessage.Id)]
        public static void HandleAllianceListApplicationRequestMessage(WorldClient client, AllianceListApplicationRequestMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member == null || !member.HasRight(AllianceRank.RightManageApplications))
                return;

            var all = AllianceManager.Instance.GetApplications(member.Alliance.Id);
            var page = all.Skip((int)message.Offset).Take((int)Math.Min(message.Count, MaxPageSize)).ToArray();

            client.Send(new AllianceListApplicationAnswerMessage(page.Select(AllianceManager.ToNetwork).ToArray())
            {
                Offset = message.Offset,
                Count = (uint)page.Length,
                Total = (uint)all.Count,
            });
        }

        [WorldHandler(AllianceApplicationListenMessage.Id)]
        public static void HandleAllianceApplicationListenMessage(WorldClient client, AllianceApplicationListenMessage message)
        {
            var member = client.Character.AllianceMember;
            member?.Alliance.SetApplicationListening(member, message.Listen);
        }

        [WorldHandler(AllianceIsThereAnyApplicationMessage.Id)]
        public static void HandleAllianceIsThereAnyApplicationMessage(WorldClient client, AllianceIsThereAnyApplicationMessage message)
        {
            var member = client.Character.AllianceMember;
            if (member == null || !member.HasRight(AllianceRank.RightManageApplications))
                return;

            client.Send(new AllianceApplicationPresenceMessage(AllianceManager.Instance.CountApplications(member.Alliance.Id) > 0));
        }

        [WorldHandler(AllianceApplicationAnswerMessage.Id)]
        public static void HandleAllianceApplicationAnswerMessage(WorldClient client, AllianceApplicationAnswerMessage message)
        {
            var member = client.Character.AllianceMember;
            member?.Alliance.AnswerApplication(member, (int)message.PlayerId, message.Accepted);
        }

        static void SendPlayerApplication(WorldClient client, Database.Alliances.AllianceApplicationRecord record)
        {
            var alliance = AllianceManager.Instance.GetAlliance(record.AllianceId);
            if (alliance == null)
            {
                client.Send(new AlliancePlayerNoApplicationInformationMessage());
                return;
            }

            client.Send(new AlliancePlayerApplicationInformationMessage(alliance.GetInformation(), AllianceManager.ToNetwork(record)));
        }
    }
}
