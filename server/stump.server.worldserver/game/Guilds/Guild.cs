using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Guilds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.TaxCollectors;
using Stump.Server.WorldServer.Game.Guilds.Chest;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Maps.Paddocks;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Handlers.Basic;
using Stump.Server.WorldServer.Handlers.TaxCollector;
using Stump.Server.WorldServer.Handlers.Guilds;
using NetworkGuildEmblem = Stump.DofusProtocol.Types.SocialEmblem;

namespace Stump.Server.WorldServer.Game.Guilds
{
    public class Guild
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        static readonly double[][] XP_PER_GAP =
        {
            new double[] {0, 10},
            new double[] {10, 8},
            new double[] {20, 6},
            new double[] {30, 4},
            new double[] {40, 3},
            new double[] {50, 2},
            new double[] {60, 1.5},
            new double[] {70, 1}
        };

        public static readonly short[] TAX_COLLECTOR_SPELLS =
        {
            (short) SpellIdEnum.ROCK,
            (short) SpellIdEnum.WAVE,
            (short) SpellIdEnum.CYCLONE,
            (short) SpellIdEnum.FLAMES,
            (short) SpellIdEnum.DESTABILISATION,
            (short) SpellIdEnum.UNBEWITCHMENT,
            (short) SpellIdEnum.WORD_OF_HEALING,
            (short) SpellIdEnum.AQUEOUS_SHIELD,
            (short) SpellIdEnum.EARTH_SHIELD,
            (short) SpellIdEnum.WIND_SHIELD,
            (short) SpellIdEnum.GLOWING_SHIELD,
            (short) SpellIdEnum.MASS_COMPULSION,
        };
        public const int TAX_COLLECTOR_MAX_PODS = 5000;
        public const int TAX_COLLECTOR_MAX_PROSPECTING = 500;
        public const int TAX_COLLECTOR_MAX_TAX = 50;
        public const int TAX_COLLECTOR_MAX_WISDOM = 400;

        // Game rules: hardcoded on purpose, not configurable.
        public static int BaseMaxMembers = 30;

        public static int MaxGuildXP = 500000;

        readonly List<GuildMember> m_members = new List<GuildMember>();
        readonly List<GuildRank> m_ranks = new List<GuildRank>();
        readonly List<GuildRankRecord> m_deletedRanks = new List<GuildRankRecord>();
        private readonly List<Paddock> m_paddocks = new List<Paddock>(); 
        readonly WorldClientCollection m_clients = new WorldClientCollection();
        readonly List<TaxCollectorNpc> m_taxCollectors = new List<TaxCollectorNpc>();
        readonly Spell[] m_spells = new Spell[TAX_COLLECTOR_SPELLS.Length];
        bool m_isDirty;

        public Guild(GuildRecord record, IEnumerable<GuildMember> members, IEnumerable<GuildRankRecord> ranks = null)
        {
            Record = record;
            LoadRanks(ranks);
            m_members.AddRange(members);
            Level = ExperienceManager.Instance.GetGuildLevel(Experience);
            ExperienceLevelFloor = ExperienceManager.Instance.GetGuildLevelExperience(Level);
            ExperienceNextLevelFloor = ExperienceManager.Instance.GetGuildNextLevelExperience(Level);
            Emblem = new GuildEmblem(Record);

            BulletinDate = DateTime.Now;
            LastNotifiedDate = DateTime.Now;

            if (m_members.Count == 0 && !record.IsNew)
            {
                logger.Error("Guild {0} ({1}) is empty", Id, Name);
                return;
            }

            foreach (var member in m_members)
            {
                BindMemberEvents(member);
                member.BindGuild(this);
            }

            if (Boss == null && !record.IsNew)
            {
                logger.Error("There is at no boss in guild {0} ({1}) -> Promote new Boss", Id, Name);
                var newBoss = Members.OrderBy(x => x.Rank.Order).FirstOrDefault();
                if (newBoss != null)
                    SetBoss(newBoss);
            }

            // un rang inconnu (ancien modèle de rangs) retombe sur le rang par défaut
            foreach (var member in m_members.Where(x => GetRank(x.RankId) == null))
                member.RankId = GuildRank.DefaultRankId;

            // load spells
            for (var i = 0; i < record.Spells.Length && i < TAX_COLLECTOR_SPELLS.Length; i++)
            {
                if (record.Spells[i] == 0)
                    continue;

                var template = SpellManager.Instance.GetSpellTemplate(TAX_COLLECTOR_SPELLS[i]);

                if (template == null)
                    continue;

                m_spells[i] = new Spell(template, (byte)record.Spells[i]);
            }
        }

        public ReadOnlyCollection<GuildMember> Members => m_members.AsReadOnly();

        public WorldClientCollection Clients => m_clients;

        public ReadOnlyCollection<TaxCollectorNpc> TaxCollectors => m_taxCollectors.AsReadOnly();

        public GuildRecord Record
        {
            get;
            set;
        }

        public int Id
        {
            get { return Record.Id; }
            private set { Record.Id = value; }
        }

        public GuildMember Boss => Members.FirstOrDefault(x => x.RankId == GuildRank.BossRankId);

        public IReadOnlyList<GuildRank> Ranks => m_ranks.OrderBy(x => x.Order).ToList();

        public GuildRank DefaultRank => GetRank(GuildRank.DefaultRankId) ?? m_ranks.OrderBy(x => x.Order).Last();

        public GuildRank GetRank(int rankId) => m_ranks.FirstOrDefault(x => x.Id == rankId);

        public int MaxMembers
        {
            get { return BaseMaxMembers + (Level / 2); }
        }

        public long Experience
        {
            get { return Record.Experience; }
            protected set
            {
                Record.Experience = value;
                IsDirty = true;
            }
        }

        public uint Boost
        {
            get { return Record.Boost; }
            protected set
            {
                Record.Boost = value;
                IsDirty = true;
            }
        }

        public int TaxCollectorProspecting
        {
            get { return Record.Prospecting; }
            protected set
            {
                Record.Prospecting = value;
                IsDirty = true;
            }
        }

        public int TaxCollectorWisdom
        {
            get { return Record.Wisdom; }
            protected set
            {
                Record.Wisdom = value;
                IsDirty = true;
            }
        }

        public int TaxCollectorPods
        {
            get { return Record.Pods; }
            protected set
            {
                Record.Pods = value;
                IsDirty = true;
            }
        }

        public int TaxCollectorHealth => 100 * Level;

        public int TaxCollectorResistance => Level > 50 ? 50 : Level;

        public int TaxCollectorDamageBonuses => Level;

        public int MaxTaxCollectors
        {
            get { return Record.MaxTaxCollectors; }
            protected set
            {
                Record.MaxTaxCollectors = value;
                IsDirty = true;
            }
        }

        public long ExperienceLevelFloor
        {
            get;
            protected set;
        }

        public long ExperienceNextLevelFloor
        {
            get;
            protected set;
        }

        public DateTime CreationDate => Record.CreationDate;

        public string Name
        {
            get { return Record.Name; }
            protected set
            {
                Record.Name = value;
                IsDirty = true;
            }
        }

        public GuildEmblem Emblem
        {
            get;
            protected set;
        }

        public ushort Level
        {
            get;
            protected set;
        }

        public string MotdContent
        {
            get { return Record.MotdContent; }
            protected set
            {
                Record.MotdContent = value;
            }
        }

        public DateTime MotdDate
        {
            get { return Record.MotdDate; }
            protected set
            {
                Record.MotdDate = value;
            }
        }

        public GuildMember MotdMember
        {
            get { return TryGetMember(Record.MotdMemberId); }
            protected set
            {
                Record.MotdMemberId = value.Id;
            }
        }

        public string BulletinContent
        {
            get { return Record.BulletinContent; }
            protected set
            {
                Record.BulletinContent = value;
            }
        }

        public DateTime BulletinDate
        {
            get { return Record.BulletinDate; }
            protected set
            {
                Record.BulletinDate = value;
            }
        }

        public DateTime LastNotifiedDate
        {
            get { return Record.LastNotifiedDate; }
            protected set
            {
                Record.LastNotifiedDate = value;
            }
        }

        public GuildMember BulletinMember
        {
            get { return TryGetMember(Record.BulletinMemberId); }
            protected set
            {
                Record.BulletinMemberId = value.Id;
            }
        }

        public ReadOnlyCollection<Paddock> Paddocks => m_paddocks.AsReadOnly(); 

        public bool IsDirty
        {
            get { return m_isDirty || Emblem.IsDirty || Members.Any(x => x.IsDirty || x.IsNew) || m_ranks.Any(x => x.Record.IsNew || x.Record.IsDirty) || m_deletedRanks.Count > 0 || (RecruitmentRecord != null && (RecruitmentRecord.IsNew || RecruitmentRecord.IsDirty)); }
            set
            {
                m_isDirty = value;

                if (!value)
                    Emblem.IsDirty = false;
            }
        }

        public void UpdateMotd(GuildMember member, string content)
        {
            MotdContent = content;
            MotdMember = member;
            MotdDate = DateTime.Now;

            GuildHandler.SendGuildMotdMessage(m_clients, this);
        }

        public void UpdateBulletin(GuildMember member, string content, bool notify)
        {
            BulletinContent = content;
            BulletinMember = member;
            BulletinDate = DateTime.Now;

            if (notify)
                LastNotifiedDate = DateTime.Now;

            GuildHandler.SendGuildBulletinMessage(m_clients, this);
        }

        public void AddTaxCollector(TaxCollectorNpc taxCollector)
        {
            m_taxCollectors.Add(taxCollector);
        }

        public void RemoveTaxCollector(TaxCollectorNpc taxCollector)
        {
            m_taxCollectors.Remove(taxCollector);
            TaxCollectorManager.Instance.RemoveTaxCollectorSpawn(taxCollector);
            TaxCollectorHandler.SendTaxCollectorMovementRemoveMessage(taxCollector.Guild.Clients, taxCollector);
        }

        public void RemoveTaxCollectors()
        {
            foreach (var taxCollector in m_taxCollectors.ToArray())
            {
                RemoveTaxCollector(taxCollector);
            }
        }

        public void RemoveGuildMembers()
        {
            foreach (var member in m_members.ToArray())
            {
                RemoveMember(member);
            }
        }

        public long AdjustGivenExperience(Character giver, long amount)
        {
            var gap = giver.Level - Level;

            for (var i = XP_PER_GAP.Length - 1; i >= 0; i--)
            {
                if (gap > XP_PER_GAP[i][0])
                    return (long)(amount * XP_PER_GAP[i][1] * 0.01);
            }

            return (long)(amount * XP_PER_GAP[0][1] * 0.01);
        }

        public void AddXP(long experience)
        {
            Experience += experience;

            var level = ExperienceManager.Instance.GetGuildLevel(Experience);

            if (level == Level)
                return;

            if (level > Level)
                Boost += (uint)((level - Level) * 5);

            Level = level;
            OnLevelChanged();
        }

        public void SetXP(long experience)
        {
            Experience = experience;

            var level = ExperienceManager.Instance.GetGuildLevel(Experience);

            if (level == Level) return;

            Level = level;
            OnLevelChanged();
        }

        public bool UpgradeTaxCollectorPods()
        {
            if (TaxCollectorPods >= TAX_COLLECTOR_MAX_PODS)
                return false;

            if (Boost <= 0)
                return false;

            Boost -= 1;
            TaxCollectorPods += 20;

            if (TaxCollectorPods > TAX_COLLECTOR_MAX_PODS)
                TaxCollectorPods = TAX_COLLECTOR_MAX_PODS;

            return true;
        }

        public bool UpgradeTaxCollectorProspecting()
        {
            if (TaxCollectorProspecting >= TAX_COLLECTOR_MAX_PROSPECTING)
                return false;

            if (Boost <= 0)
                return false;

            Boost -= 1;
            TaxCollectorProspecting += 1;

            if (TaxCollectorProspecting > TAX_COLLECTOR_MAX_PROSPECTING)
                TaxCollectorProspecting = TAX_COLLECTOR_MAX_PROSPECTING;

            return true;
        }

        public bool UpgradeTaxCollectorWisdom()
        {
            if (TaxCollectorWisdom >= TAX_COLLECTOR_MAX_WISDOM)
                return false;

            if (Boost <= 0)
                return false;

            Boost -= 1;
            TaxCollectorWisdom += 1;

            if (TaxCollectorWisdom > TAX_COLLECTOR_MAX_WISDOM)
                TaxCollectorWisdom = TAX_COLLECTOR_MAX_WISDOM;

            return true;
        }

        public bool UpgradeMaxTaxCollectors()
        {
            if (MaxTaxCollectors >= TAX_COLLECTOR_MAX_TAX)
                return false;

            if (Boost < 10)
                return false;

            Boost -= 10;
            MaxTaxCollectors += 1;

            if (MaxTaxCollectors > TAX_COLLECTOR_MAX_TAX)
                MaxTaxCollectors = TAX_COLLECTOR_MAX_TAX;

            return true;
        }

        public bool UpgradeSpell(int spellId)
        {
            var spellIndex = Array.IndexOf(TAX_COLLECTOR_SPELLS, (short)spellId);

            if (spellIndex == -1)
                return false;

            if (Boost < 5)
                return false;

            var spell = m_spells[spellIndex];

            if (spell == null)
            {
                var template = SpellManager.Instance.GetSpellTemplate(spellId);

                if (template == null)
                {
                    logger.Error("Cannot boost tax collector spell {0}, template not found", spellId);
                    return false;
                }

                m_spells[spellIndex] = new Spell(template, 1);
            }
            else
            {
                if (!spell.BoostSpell())
                    return false;
            }

            Boost -= 5;

            return true;
        }

        public bool UnBoostSpell(int spellId)
        {
            var spellIndex = Array.IndexOf(TAX_COLLECTOR_SPELLS, (short)spellId);

            if (spellIndex == -1)
                return false;

            var spell = m_spells[spellIndex];

            if (spell == null)
                return false;

            if (!spell.UnBoostSpell())
                return false;

            Boost += 5;
            return true;
        }

        public ReadOnlyCollection<Spell> GetTaxCollectorSpells() => m_spells.Where(x => x != null).ToList().AsReadOnly();

        public int[] GetTaxCollectorSpellsLevels() => m_spells.Select(x => x == null ? 0 : x.CurrentLevel).ToArray();

        public SocialGroupCreationResultEnum SetGuildName(Character character, string name)
        {
            var potion = character.Inventory.TryGetItem(ItemManager.Instance.TryGetTemplate(ItemIdEnum.POTION_DE_RENOMMAGE_DE_GUILDE_13273));
            if (potion == null)
                return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_ERROR_REQUIREMENT_UNMET;

            if (!Regex.IsMatch(name, "^([A-Z][a-z\u00E0-\u00FC']{2,14}(\\s|-)?)([A-Z]?[a-z\u00E0-\u00FC']{1,15}(\\s|-)?){0,2}([A-Z]?[a-z\u00E0-\u00FC']{1,15})?$", RegexOptions.Compiled))
            {
                return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_ERROR_NAME_INVALID;
            }

            if (GuildManager.Instance.DoesNameExist(name))
                return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_ERROR_NAME_ALREADY_EXISTS;

            character.Inventory.RemoveItem(potion, 1);

            Name = name;

            foreach (var taxCollector in TaxCollectors)
            {
                taxCollector.RefreshLook();
                taxCollector.Map.Refresh(taxCollector);
            }

            foreach (var member in Members)
            {
                member.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 383);
                GuildHandler.SendGuildMembershipMessage(member.Character.Client, member.Character.GuildMember);

                member.Character.RefreshActor();
            }

            return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_OK;
        }

        public SocialGroupCreationResultEnum SetGuildEmblem(Character character, NetworkGuildEmblem emblem)
        {
            var potion = character.Inventory.TryGetItem(ItemManager.Instance.TryGetTemplate(ItemIdEnum.POTION_DE_CHANGEMENT_DE_BLASON_DE_GUILDE_13270));
            if (potion == null)
                return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_ERROR_REQUIREMENT_UNMET;

            if (GuildManager.Instance.DoesEmblemExist(emblem))
                return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_ERROR_EMBLEM_ALREADY_EXISTS;

            character.Inventory.RemoveItem(potion, 1);

            Emblem.ChangeEmblem(emblem);

            foreach (var taxCollector in TaxCollectors)
            {
                taxCollector.RefreshLook();
                taxCollector.Map.Refresh(taxCollector);
            }

            foreach (var member in Members.Where(x => x.IsConnected))
            {
                member.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 382);
                GuildHandler.SendGuildMembershipMessage(member.Character.Client, member.Character.GuildMember);

                member.Character.RefreshActor();
            }

            return SocialGroupCreationResultEnum.SOCIAL_GROUP_CREATE_OK;
        }

        public void SetBoss(GuildMember guildMember)
        {
            if (guildMember.Guild != this)
                return;

            if (Boss != null)
            {
                if (Boss == guildMember)
                    return;

                var oldBoss = Boss;

                oldBoss.RankId = 2;

                // <b>%1</b> a remplacé <b>%2</b>  au poste de meneur de la guilde <b>%3</b>
                BasicHandler.SendTextInformationMessage(m_clients,
                    TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 199,
                    guildMember.Name, oldBoss.Name, Name);

                UpdateMember(oldBoss);
            }

            guildMember.RankId = GuildRank.BossRankId;

            UpdateMember(guildMember);
        }

        public bool KickMember(GuildMember from, GuildMember kickedMember)
        {
            var leave = from.Id == kickedMember.Id;

            if (!from.HasRight(GuildRightsBitEnum.GUILD_RIGHT_BAN_MEMBERS) && !leave)
                return false;

            if (kickedMember.IsBoss && (!leave || Members.Count > 1))
                return false;

            if (!leave && !from.IsBoss && kickedMember.Rank.Order <= from.Rank.Order)
                return false;

            if (!RemoveMember(kickedMember))
                return false;

            if (!leave)
                from.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 177, kickedMember.Name);  // Vous avez banni <b>%1</b> de votre guilde.

            GuildHandler.SendGuildMemberLeavingMessage(m_clients, kickedMember, !leave);

            return true;
        }

        public bool ChangeParameters(Character from, GuildMember member, short rankId, byte xpPercent, uint rights)
        {
            var actor = from.GuildMember;

            if (xpPercent > 90)
                return false;

            var previousRankId = member.RankId;

            if (rankId != member.RankId)
            {
                var rank = GetRank(rankId);
                if (rank == null || !actor.HasRight(GuildRank.RightAssignRanks) || member.IsBoss)
                    return false;

                if (rank.IsBoss)
                {
                    if (!actor.IsBoss)
                        return false;

                    SetBoss(member);
                }
                else
                {
                    // seuls les rangs inférieurs au sien peuvent être attribués ou retirés
                    if (!actor.IsBoss && (rank.Order <= actor.Rank.Order || member.Rank.Order <= actor.Rank.Order))
                        return false;

                    member.RankId = (short)rank.Id;
                }
            }

            if (member.RankId != previousRankId)
                Logbook.LogPlayerRank(actor.Id, actor.Name, member.Id, member.Name, member.RankId, member.Rank.Name);

            if (xpPercent != member.GivenPercent &&
                (actor.HasRight(GuildRank.RightManageMembersXp) || (actor == member && actor.HasRight(GuildRank.RightManageOwnXp))))
                member.GivenPercent = xpPercent;

            UpdateMember(member);

            if (member.IsConnected)
            {
                GuildHandler.SendGuildMembershipMessage(member.Character.Client, member);
                GuildHandler.SendGuildInformationsGeneralMessage(member.Character.Client, this);
            }

            return true;
        }

        #region Applications and recruitment

        readonly HashSet<int> m_applicationListeners = new HashSet<int>();

        public GuildRecruitmentRecord RecruitmentRecord { get; private set; }

        public void SetRecruitment(GuildRecruitmentRecord record)
        {
            RecruitmentRecord = record;
        }

        public GuildRecruitmentInformation GetRecruitmentInformation()
        {
            var record = RecruitmentRecord;

            return new GuildRecruitmentInformation
            {
                SocialId = Id,
                RecruitmentType = record?.RecruitmentType ?? (byte)0,
                RecruitmentTitle = record?.Title ?? "",
                RecruitmentText = record?.Text ?? "",
                SelectedLanguages = GuildRecruitmentRecord.ParseIds(record?.Languages),
                SelectedCriterion = GuildRecruitmentRecord.ParseIds(record?.Criteria),
                MinLevel = record?.MinLevel ?? (short)0,
                MinLevelFacultative = record?.MinLevelFacultative ?? false,
                InvalidatedByModeration = false,
                LastEditPlayerName = record?.LastEditPlayerName ?? "",
                LastEditDate = record?.LastEditDate ?? 0,
                RecruitmentAutoLocked = false,
                MinSuccess = (uint)(record?.MinSuccess ?? 0),
                MinSuccessFacultative = record?.MinSuccessFacultative ?? false,
            };
        }

        public bool UpdateRecruitment(GuildMember actor, GuildRecruitmentInformation info)
        {
            if (actor == null || info == null || !actor.HasRight(GuildRank.RightManageRecruitment))
                return false;

            var title = (info.RecruitmentTitle ?? "").Trim();
            var text = (info.RecruitmentText ?? "").Trim();
            if (title.Length > 64 || text.Length > 512 || info.RecruitmentType > 2)
                return false;

            var record = RecruitmentRecord ?? new GuildRecruitmentRecord { GuildId = Id, IsNew = true };
            record.RecruitmentType = info.RecruitmentType;
            record.Title = title;
            record.Text = text;
            record.Languages = GuildRecruitmentRecord.JoinIds(info.SelectedLanguages);
            record.Criteria = GuildRecruitmentRecord.JoinIds(info.SelectedCriterion);
            record.MinLevel = info.MinLevel;
            record.MinLevelFacultative = info.MinLevelFacultative;
            record.MinSuccess = (int)info.MinSuccess;
            record.MinSuccessFacultative = info.MinSuccessFacultative;
            record.LastEditPlayerName = actor.Name;
            record.LastEditDate = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            record.IsDirty = true;
            RecruitmentRecord = record;
            IsDirty = true;

            m_clients.Send(new RecruitmentInformationMessage(GetRecruitmentInformation()));
            return true;
        }

        /// <summary>Membres qui gèrent les candidatures (droit « candidatures et invitations »).</summary>
        IEnumerable<GuildMember> ApplicationManagers() => m_members.Where(x => x.IsConnected && x.HasRight(GuildRank.RightManageApplications)).ToList();

        public void SetApplicationListening(GuildMember member, bool listen)
        {
            lock (m_applicationListeners)
            {
                if (listen && member.HasRight(GuildRank.RightManageApplications))
                    m_applicationListeners.Add(member.Id);
                else
                    m_applicationListeners.Remove(member.Id);
            }
        }

        public void NotifyApplication(GuildApplicationRecord record, SocialApplicationStateEnum state)
        {
            var apply = GuildApplicationManager.ToNetwork(record);
            List<int> listeners;
            lock (m_applicationListeners)
                listeners = m_applicationListeners.ToList();

            foreach (var member in ApplicationManagers())
            {
                if (state == SocialApplicationStateEnum.Added)
                    member.Character.Client.Send(new GuildApplicationReceivedMessage(record.PlayerName, record.PlayerId));

                if (listeners.Contains(member.Id))
                    member.Character.Client.Send(new GuildListApplicationModifiedMessage(apply, (byte)state, record.PlayerId));
            }
        }

        /// <summary>Accepte (ou refuse) une candidature : le joueur rejoint la guilde même hors ligne.</summary>
        public bool AnswerApplication(GuildMember actor, int playerId, bool accepted)
        {
            var application = GuildApplicationManager.Instance.GetByPlayer(playerId);

            if (actor == null || !actor.HasRight(GuildRank.RightManageApplications) || application == null || application.GuildId != Id)
                return false;

            if (!accepted)
            {
                FinishApplication(application, false);
                return true;
            }

            var applicant = World.Instance.GetCharacter(playerId);
            if (applicant != null)
            {
                if (applicant.GuildMember != null || !TryAddMember(applicant))
                {
                    FinishApplication(application, false);
                    return false;
                }

                FinishApplication(application, true);
                return true;
            }

            // hors ligne : la fiche est lue en base, la guilde est modifiée dans le contexte de celui qui répond
            var context = actor.Character.Context;
            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                var character = CharacterManager.Instance.GetCharacterById(playerId);

                context.ExecuteInContext(() =>
                {
                    var current = GuildApplicationManager.Instance.GetByPlayer(playerId);
                    if (current == null || current.GuildId != Id)
                        return;

                    var alreadyInGuild = character == null || GuildManager.Instance.TryGetGuildMember(playerId) != null;
                    var joined = !alreadyInGuild && TryAddMember(character, out _);
                    FinishApplication(current, joined);
                });
            });

            return true;
        }

        void FinishApplication(GuildApplicationRecord application, bool accepted)
        {
            GuildApplicationManager.Instance.Remove(application.PlayerId);
            NotifyApplication(application, SocialApplicationStateEnum.Deleted);

            var applicant = World.Instance.GetCharacter(application.PlayerId);
            applicant?.Client.Send(new GuildApplicationIsAnsweredMessage(accepted, GetGuildInformations()));
        }

        /// <summary>Un joueur hors ligne rejoint la guilde (candidature acceptée) : membre enregistré, connecté plus tard.</summary>
        public bool TryAddMember(CharacterRecord character, out GuildMember member)
        {
            if (!CanAddMember() || character == null)
            {
                member = null;
                return false;
            }

            var record = new GuildMemberRecord
            {
                CharacterId = character.Id,
                AccountId = character.AccountId,
                Character = character,
                GivenExperience = 0,
                GivenPercent = 0,
                RankId = GuildRank.DefaultRankId,
                GuildId = Id,
                Rights = GuildRightsBitEnum.GUILD_RIGHT_NONE,
            };

            member = new GuildMember(record);
            member.BindGuild(this);
            member.MarkNew();
            m_members.Add(member);

            OnMemberAdded(member);
            return true;
        }

        public void SetMemberNote(GuildMember actor, GuildMember member, string note)
        {
            note = (note ?? "").Trim();
            if (actor == null || member == null || note.Length > 255 || !actor.HasRight(GuildRank.RightEditMemberNotes))
                return;

            member.SetNote(note);
            UpdateMember(member);
        }

        #endregion

        #region Ranks

        void LoadRanks(IEnumerable<GuildRankRecord> records)
        {
            m_ranks.Clear();
            if (records != null)
                m_ranks.AddRange(records.Select(x => new GuildRank(x)));

            if (m_ranks.Count == 0)
                m_ranks.AddRange(GuildRank.CreateDefaults(Record.Id).Select(x => new GuildRank(x)));
        }

        static void RenumberRanks(IEnumerable<GuildRank> ordered)
        {
            var order = 0;
            foreach (var rank in ordered.ToList())
                rank.SetOrder(order++);
        }

        /// <summary>Envoie la liste complète des rangs aux membres connectés (le client la remplace en entier).</summary>
        public void SendRanks()
        {
            GuildHandler.SendGuildRanksMessage(m_clients, this);
        }

        static bool IsValidRankName(string name)
        {
            return name != null && name.Length >= GuildRank.MinNameLength && name.Length <= GuildRank.MaxNameLength;
        }

        /// <summary>Un membre ne gère que les rangs situés sous le sien ; le maître de guilde gère tous les rangs modifiables.</summary>
        static bool CanManageRank(GuildMember actor, GuildRank target)
        {
            if (actor == null || !actor.HasRight(GuildRank.RightManageRanks) || target == null || !target.Modifiable)
                return false;

            return actor.IsBoss || target.Order > actor.Rank.Order;
        }

        public bool CreateRank(GuildMember actor, int parentRankId, int gfxId, string name)
        {
            name = (name ?? "").Trim();
            var parent = GetRank(parentRankId);

            if (actor == null || !actor.HasRight(GuildRank.RightManageRanks) || parent == null || !IsValidRankName(name) || m_ranks.Count >= GuildRank.MaxRanks)
                return false;

            // on ne peut copier que des droits que l'on possède
            var actorRights = actor.Rank.Rights;
            var rights = parent.Rights.Where(actorRights.Contains).ToArray();

            var rankId = m_ranks.Max(x => x.Id) + 1;
            var last = DefaultRank;
            var rank = new GuildRank(GuildRank.NewRecord(Id, rankId, name, last.Order, gfxId, true, rights));

            // le nouveau rang s'insère juste avant le rang par défaut, qui reste le dernier
            var ordered = m_ranks.OrderBy(x => x.Order).ToList();
            ordered.Insert(ordered.IndexOf(last), rank);
            m_ranks.Add(rank);
            RenumberRanks(ordered);

            IsDirty = true;
            Logbook.LogRank(0, rank.Id, rank.Name);
            SendRanks();
            return true;
        }

        public bool UpdateRank(GuildMember actor, int rankId, string name, int gfxId)
        {
            name = (name ?? "").Trim();
            var rank = GetRank(rankId);

            if (!CanManageRank(actor, rank) || !IsValidRankName(name))
                return false;

            rank.Update(name, gfxId);
            IsDirty = true;
            Logbook.LogRank(1, rank.Id, rank.Name);
            SendRanks();
            return true;
        }

        public bool UpdateRankRights(GuildMember actor, int rankId, int[] rights)
        {
            var rank = GetRank(rankId);

            if (!CanManageRank(actor, rank))
                return false;

            // on n'accorde ni ne retire que les droits que l'on possède soi-même
            var actorRights = actor.Rank.Rights;
            var kept = rank.Rights.Where(x => !actorRights.Contains(x));
            var granted = (rights ?? new int[0]).Where(actorRights.Contains);
            rank.SetRights(kept.Concat(granted));

            IsDirty = true;
            SendRanks();
            return true;
        }

        public bool ReorderRanks(GuildMember actor, IEnumerable<RankInformation> received)
        {
            if (actor == null || !actor.HasRight(GuildRank.RightManageRanks))
                return false;

            var old = m_ranks.OrderBy(x => x.Order).ToList();
            var sequence = received.Where(x => GetRank(x.ObjectId) != null).OrderBy(x => x.Order).Select(x => GetRank(x.ObjectId)).Distinct().ToList();

            // le maître de guilde reste en tête, le rang par défaut en dernier, les rangs oubliés gardent leur place
            var middle = sequence.Where(x => !x.IsBoss && !x.IsDefault).ToList();
            middle.AddRange(old.Where(x => !x.IsBoss && !x.IsDefault && !middle.Contains(x)));

            var result = new List<GuildRank>();
            result.AddRange(old.Where(x => x.IsBoss));
            result.AddRange(middle);
            result.AddRange(old.Where(x => x.IsDefault && !x.IsBoss));

            // les rangs supérieurs ou égaux au sien ne bougent pas, et seuls les rangs modifiables changent de place
            var allowed = result.Count == old.Count &&
                old.Where(x => !x.Modifiable || (!actor.IsBoss && x.Order <= actor.Rank.Order)).All(x => old.IndexOf(x) == result.IndexOf(x));

            if (allowed)
            {
                RenumberRanks(result);
                IsDirty = true;
            }

            // dans tous les cas le client reçoit l'état réel
            SendRanks();
            return allowed;
        }

        public bool RemoveRank(GuildMember actor, int rankId, int newRankId)
        {
            var rank = GetRank(rankId);
            var replacement = GetRank(newRankId);

            if (!CanManageRank(actor, rank) || replacement == null || replacement == rank)
                return false;

            // jamais le rang du maître ; un officier ne peut remplacer que par un rang inférieur au sien
            if (replacement.IsBoss || (!actor.IsBoss && replacement.Order <= actor.Rank.Order))
                return false;

            var moved = m_members.Where(x => x.RankId == rank.Id).ToList();
            foreach (var member in moved)
                member.RankId = (short)replacement.Id;

            Logbook.LogRank(2, rank.Id, rank.Name);
            m_ranks.Remove(rank);
            if (!rank.Record.IsNew)
                m_deletedRanks.Add(rank.Record);

            RenumberRanks(m_ranks.OrderBy(x => x.Order));

            IsDirty = true;
            SendRanks();

            foreach (var member in moved)
            {
                UpdateMember(member);

                if (member.IsConnected)
                    GuildHandler.SendGuildMembershipMessage(member.Character.Client, member);
            }

            return true;
        }

        #endregion

        GuildLogbook m_logbook;

        /// <summary>Journal de la guilde (arrivees, departs, niveaux, rangs, coffre).</summary>
        public GuildLogbook Logbook => m_logbook ?? (m_logbook = new GuildLogbook(this, Enumerable.Empty<GuildLogbookRecord>()));

        public void LoadLogbook(IEnumerable<GuildLogbookRecord> records)
        {
            m_logbook = new GuildLogbook(this, records);
        }

        GuildChest m_chest;

        /// <summary>Coffre de la guilde ; vide tant qu'aucun objet n'y est depose.</summary>
        public GuildChest Chest => m_chest ?? (m_chest = new GuildChest(this, null, Enumerable.Empty<GuildChestTabRecord>(),
            Enumerable.Empty<GuildChestItemRecord>(), Enumerable.Empty<GuildChestContributionRecord>()));

        public void LoadChest(GuildChestRecord record, IEnumerable<GuildChestTabRecord> tabs, IEnumerable<GuildChestItemRecord> items,
            IEnumerable<GuildChestContributionRecord> contributions)
        {
            m_chest = new GuildChest(this, record, tabs, items, contributions);
        }

        public void Save(ORM.Database database)
        {
            Record.Spells = GetTaxCollectorSpellsLevels();

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                if (Record.IsNew)
                    database.Insert(Record);
                else
                    database.Update(Record);

                IsDirty = false;
                Record.IsNew = false;

                foreach (var member in Members.Where(x => x.IsDirty || x.IsNew))
                    member.Save(database);

                foreach (var rank in m_ranks.Where(x => x.Record.IsNew || x.Record.IsDirty).ToList())
                {
                    rank.Record.GuildId = Id;

                    if (rank.Record.IsNew)
                        database.Insert(rank.Record);
                    else
                        database.Update(rank.Record);

                    rank.Record.IsNew = false;
                    rank.Record.IsDirty = false;
                }

                if (RecruitmentRecord != null && (RecruitmentRecord.IsNew || RecruitmentRecord.IsDirty))
                {
                    if (RecruitmentRecord.IsNew)
                        database.Insert(RecruitmentRecord);
                    else
                        database.Update(RecruitmentRecord);

                    RecruitmentRecord.IsNew = false;
                    RecruitmentRecord.IsDirty = false;
                }

                foreach (var deleted in m_deletedRanks.ToList())
                {
                    database.Delete(deleted);
                    m_deletedRanks.Remove(deleted);
                }

                foreach (var paddock in Paddocks)
                    paddock.Save(database);

                m_chest?.Save(database);
                m_logbook?.Save(database);
            });
        }

        public void UpdateMember(GuildMember member)
        {
            GuildHandler.SendGuildInformationsMemberUpdateMessage(m_clients, member);
        }

        public bool CanAddMember() => m_members.Count < MaxMembers;

        public GuildMember TryGetMember(int id) => m_members.FirstOrDefault(x => x.Id == id);

        public bool TryAddMember(Character character)
        {
            return TryAddMember(character, out var dummy);
        }

        public bool TryAddMember(Character character, out GuildMember member)
        {
            if (!CanAddMember())
            {
                member = null;
                return false;
            }

            member = new GuildMember(this, character);
            m_members.Add(member);
            character.GuildMember = member;

            m_clients.Add(character.Client);

            if (m_members.Count == 1)
            {
                // The client does not know this guild until OnMemberAdded sends GuildJoinedMessage.
                // SetBoss would broadcast a member update first and crash SocialFrame on a null guild.
                member.RankId = GuildRank.BossRankId;
            }

            OnMemberAdded(member);

            return true;
        }

        public bool RemoveMember(GuildMember member)
        {
            if (member == null || !m_members.Contains(member))
                return false;

            m_members.Remove(member);

            if (member.IsConnected)
                m_clients.Remove(member.Character.Client);

            OnMemberRemoved(member);

            return true;
        }

        protected virtual void OnMemberAdded(GuildMember member)
        {
            IsDirty = true;
            Logbook.LogPlayerFlow(member.Id, member.Name, 0);

            BindMemberEvents(member);
            GuildManager.Instance.RegisterGuildMember(member);

            if (member.IsConnected)
            {
                GuildHandler.SendGuildJoinedMessage(member.Character.Client, member);
                GuildHandler.SendGuildInformationsMembersMessage(member.Character.Client, this);
                GuildHandler.SendGuildInformationsGeneralMessage(member.Character.Client, this);

                if (BulletinContent != null)
                    GuildHandler.SendGuildBulletinMessage(member.Character.Client, this);

                if (MotdContent != null)
                    GuildHandler.SendGuildMotdMessage(member.Character.Client, this);

                member.Character.RefreshActor();

                member.Character.AddEmote(EmotesEnum.EMOTE_GUILD);
            }

            UpdateMember(member);
        }

        protected virtual void OnMemberRemoved(GuildMember member)
        {
            IsDirty = true;
            if (Members.Count > 0)
                Logbook.LogPlayerFlow(member.Id, member.Name, 1);

            GuildManager.Instance.DeleteGuildMember(member);
            UnBindMemberEvents(member);

            if (Members.Count == 0)
            {
                GuildManager.Instance.DeleteGuild(this);
            }
            else if (member.IsBoss)
            {
                var newBoss = Members.OrderBy(x => x.Rank.Order).FirstOrDefault();
                if (newBoss != null)
                {
                    SetBoss(newBoss);

                    // <b>%1</b> a remplacé <b>%2</b>  au poste de meneur de la guilde <b>%3</b>
                    BasicHandler.SendTextInformationMessage(m_clients,
                        TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 199,
                        newBoss.Name, member.Name, Name);
                }
            }

            if (!member.IsConnected)
                return;

            member.Character.RemoveEmote(EmotesEnum.EMOTE_GUILD);

            member.Character.GuildMember = null;
            member.Character.RefreshActor();

            // Vous avez quitté la guilde.
            member.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 176);
            GuildHandler.SendGuildLeftMessage(member.Character.Client);
        }

        protected virtual void OnLevelChanged()
        {
            ExperienceLevelFloor = ExperienceManager.Instance.GetGuildLevelExperience(Level);
            ExperienceNextLevelFloor = ExperienceManager.Instance.GetGuildNextLevelExperience(Level);
            Logbook.LogLevelUp(Level);

            //Votre guilde passe niveau %1
            BasicHandler.SendTextInformationMessage(m_clients, TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 208,
                Level);

            m_clients.Send(new GuildLevelUpMessage((byte)Level));
        }

        void OnMemberConnected(GuildMember member)
        {
            //Un membre de votre guilde, {player,%1,%2}, est en ligne.
            BasicHandler.SendTextInformationMessage(m_clients, TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 224,
                member.Character.Name);

            m_clients.Add(member.Character.Client);

            UpdateMember(member);

            m_clients.Send(new GuildMemberOnlineStatusMessage((ulong)member.Id, true));
        }

        void OnMemberDisconnected(GuildMember member, Character character)
        {
            m_clients.Remove(character.Client);

            UpdateMember(member);

            m_clients.Send(new GuildMemberOnlineStatusMessage((ulong)member.Id, false));
            m_clients.Send(new GuildMemberLeavingMessage(false, (ulong)member.Id));
        }

        void BindMemberEvents(GuildMember member)
        {
            member.Connected += OnMemberConnected;
            member.Disconnected += OnMemberDisconnected;
        }


        void UnBindMemberEvents(GuildMember member)
        {
            member.Connected -= OnMemberConnected;
            member.Disconnected -= OnMemberDisconnected;
        }

        public GuildInformations GetGuildInformations() => new GuildInformations((uint)Id, Name, (byte)Level, Emblem.GetNetworkGuildEmblem());

        public GuildVersatileInformations GetGuildVersatileInformations() => new GuildVersatileInformations((uint)Id, (ulong)Boss.Id, (byte)Level, (byte)Members.Count);

        public BasicGuildInformations GetBasicGuildInformations() => new BasicGuildInformations((uint)Id, Name, (byte)Level);

        public GuildFactSheetInformations GetGuildFactSheetInformations() => new GuildFactSheetInformations((uint)Id, Name, (byte)Level, Emblem.GetNetworkGuildEmblem(), (ulong)Boss.Id, (ushort)Members.Count)
        {
            Recruitment = GetRecruitmentInformation(),
            NbPendingApply = GuildApplicationManager.Instance.CountByGuild(Id),
        };
    }
}
