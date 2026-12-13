using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Guilds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using System;
using NetworkGuildMember = Stump.DofusProtocol.Types.GuildMemberInfo;

namespace Stump.Server.WorldServer.Game.Guilds
{
    public class GuildMember
    {
        public GuildMember(GuildMemberRecord record)
        {
            Record = record;
        }

        public GuildMember(Guild guild, Character character)
        {
            Record = new GuildMemberRecord
            {
                CharacterId = character.Id,
                AccountId = character.Account.Id,
                Character = character.Record,
                GivenExperience = 0,
                GivenPercent = 0,
                RankId = GuildRank.DefaultRankId,
                GuildId = guild.Id,
                Rights = GuildRightsBitEnum.GUILD_RIGHT_NONE,
            };

            Guild = guild;
            Character = character;
            IsDirty = true;
            IsNew = true;
        }

        public GuildMemberRecord Record
        {
            get;
        }

        public int Id => Record.CharacterId;

        /// <summary>
        ///     Null if the character isn't connected.
        /// </summary>
        public Character Character
        {
            get;
            private set;
        }

        public bool IsConnected => Character != null;

        public Guild Guild
        {
            get;
            private set;
        }

        public long GivenExperience
        {
            get { return Record.GivenExperience; }
            set
            {
                Record.GivenExperience = value;
                IsDirty = true;
            }
        }

        public byte GivenPercent
        {
            get { return Record.GivenPercent; }
            set
            {
                Record.GivenPercent = value;
                IsDirty = true;
            }
        }

        public short RankId
        {
            get { return Record.RankId; }
            set
            {
                Record.RankId = value;
                IsDirty = true;
            }
        }

        /// <summary>Rang courant ; un identifiant inconnu (ancien modèle de rangs) retombe sur le rang par défaut.</summary>
        public GuildRank Rank => Guild.GetRank(RankId) ?? Guild.DefaultRank;

        public bool IsBoss => RankId == 1;

        public string Name => Record.Name;

        public long Experience => Record.Experience;

        public int PrestigeRank => Record.PrestigeRank;

        public PlayableBreedEnum Breed => Record.Breed;

        public SexTypeEnum Sex => Record.Sex;

        public AlignmentSideEnum AlignementSide => Record.AlignementSide;

        public DateTime? LastConnection => Record.LastConnection;

        /// <summary>
        /// True if must be saved
        /// </summary>
        public bool IsDirty
        {
            get;
            protected set;
        }

        public bool IsNew
        {
            get;
            protected set;
        }

        /// <summary>Membre ajouté sans personnage connecté (candidature acceptée hors ligne) : il sera inséré à la prochaine sauvegarde.</summary>
        public void MarkNew()
        {
            IsNew = true;
            IsDirty = true;
        }

        public string Note => Record.Note ?? "";

        public void SetNote(string note)
        {
            Record.Note = note;
            Record.NoteDate = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            IsDirty = true;
        }

        public CharacterMinimalInformations GetCharacterMinimalInformations() => new CharacterMinimalInformations((ulong)Id, Name, (ushort)ExperienceManager.Instance.GetCharacterLevel(Experience, PrestigeRank));

        public CharacterMinimalSocialPublicInformations GetCharacterMinimalGuildPublicInformations()
        {
            return new CharacterMinimalSocialPublicInformations
            {
                ObjectId = (ulong)Id,
                Name = Name,
                Level = (ushort)ExperienceManager.Instance.GetCharacterLevel(Experience),
                Rank = Rank.GetPublicInformation()
            };
        }

        public NetworkGuildMember GetNetworkGuildMember()
        {
            string name;
            ushort level;
            bool sex;
            bool havenBagShared = false;
            byte breed;
            byte connected;
            short hours;
            int accountId;
            PlayerStatus status;
            sbyte alignment;
            short mood;
            int achievement = 0;

            var hvb = HavenBags.HavenBagManager.Instance.GetHavenBagByOwner(Character);
            if (this.IsConnected)
            {
                name = Character.Name;
                level = (ushort)Character.Level;
                sex = Character.Sex == SexTypeEnum.SEX_FEMALE;
                havenBagShared = hvb != null && hvb.GuildAllowed;
                breed = (byte)Character.Breed.Id;
                connected = Character.IsInFight() ? (byte)2 : (byte)1;
                hours = (short)DateTime.Now.Hour;
                mood = (short)Character.SmileyMoodId;
                accountId = Record.AccountId;
                status = Character.Status;
                alignment = (sbyte)Character.AlignmentSide;
            }
            else
            {
                name = Name;
                level = (ushort)ExperienceManager.Instance.GetCharacterLevel(Experience, PrestigeRank);
                sex = Sex == SexTypeEnum.SEX_FEMALE;
                breed = (byte)Breed;
                connected = 0;
                hours = LastConnection != null ? (short)(DateTime.Now - LastConnection.Value).TotalHours : (short)0;
                mood = 0;
                accountId = Record.AccountId;
                status = new PlayerStatus((sbyte)PlayerStatusEnum.PLAYER_STATUS_OFFLINE);
                alignment = (sbyte)AlignementSide;
            }

            return new NetworkGuildMember
            {
                ObjectId = (ulong)Id,
                Name = name,
                Level = level,
                Breed = breed,
                Sex = sex,
                Connected = connected,
                HoursSinceLastConnection = hours,
                AccountId = accountId,
                Status = status,
                RankId = RankId,
                EnrollmentDate = 0,
                GivenExperience = GivenExperience,
                ExperienceGivenPercent = (byte)GivenPercent,
                AlignmentSide = (byte)alignment,
                MoodSmileyId = mood,
                AchievementPoints = achievement,
                HavenBagShared = havenBagShared,
                Note = new PlayerNote(Note, Record.NoteDate)
            };
        }

        public bool HasRight(int rightId) => Rank.HasRight(rightId);

        public bool HasRight(GuildRightsBitEnum right) => right == GuildRightsBitEnum.GUILD_RIGHT_BOSS ? IsBoss : Rank.HasRight(GuildRank.MapLegacyRight(right));

        public event Action<GuildMember> Connected;

        public event Action<GuildMember, Character> Disconnected;

        public void OnCharacterConnected(Character character)
        {
            if (character.Id != Record.CharacterId)
            {
                throw new Exception(string.Format("GuildMember.CharacterId ({0}) != characterid ({1})",
                                                  Record.CharacterId, character.Id));
            }

            Character = character;

            var evnt = Connected;
            if (evnt != null)
                evnt(this);
        }

        public void OnCharacterDisconnected(Character character)
        {
            IsDirty = true;
            Character = null;

            var evnt = Disconnected;
            if (evnt != null)
                evnt(this, character);
        }

        public void AddXP(long experience)
        {
            GivenExperience += experience;
            Guild.AddXP(experience);
        }

        public void BindGuild(Guild guild)
        {
            if (Guild != null)
                throw new Exception(string.Format("Guild already bound to GuildMember {0}", Id));

            Guild = guild;
        }

        public void Save(ORM.Database database)
        {
            WorldServer.Instance.IOTaskPool.ExecuteInContext(() =>
            {
                if (IsNew)
                    database.Insert(Record);
                else
                    database.Update(Record);

                IsDirty = false;
                IsNew = false;
            });
        }
    }
}