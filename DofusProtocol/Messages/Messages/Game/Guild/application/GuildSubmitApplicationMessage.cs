namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildSubmitApplicationMessage : Message
    {
        public const uint Id = 2378;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string ApplyText { get; set; }
        public int GuildId { get; set; }
        public int TimeSpent { get; set; }
        public string FilterLanguage { get; set; }
        public string FilterAmbiance { get; set; }
        public string FilterPlaytime { get; set; }
        public string FilterInterest { get; set; }
        public string FilterMinMaxGuildLevel { get; set; }
        public string FilterRecruitmentType { get; set; }
        public string FilterMinMaxCharacterLevel { get; set; }
        public string FilterMinMaxAchievement { get; set; }
        public string FilterSearchName { get; set; }
        public string FilterLastSort { get; set; }

        public GuildSubmitApplicationMessage(string applyText, int guildId, int timeSpent, string filterLanguage, string filterAmbiance, string filterPlaytime, string filterInterest, string filterMinMaxGuildLevel, string filterRecruitmentType, string filterMinMaxCharacterLevel, string filterMinMaxAchievement, string filterSearchName, string filterLastSort)
        {
            this.ApplyText = applyText;
            this.GuildId = guildId;
            this.TimeSpent = timeSpent;
            this.FilterLanguage = filterLanguage;
            this.FilterAmbiance = filterAmbiance;
            this.FilterPlaytime = filterPlaytime;
            this.FilterInterest = filterInterest;
            this.FilterMinMaxGuildLevel = filterMinMaxGuildLevel;
            this.FilterRecruitmentType = filterRecruitmentType;
            this.FilterMinMaxCharacterLevel = filterMinMaxCharacterLevel;
            this.FilterMinMaxAchievement = filterMinMaxAchievement;
            this.FilterSearchName = filterSearchName;
            this.FilterLastSort = filterLastSort;
        }

        public GuildSubmitApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(ApplyText ?? "");
            writer.WriteVarInt(GuildId);
            writer.WriteVarInt(TimeSpent);
            writer.WriteUTF(FilterLanguage ?? "");
            writer.WriteUTF(FilterAmbiance ?? "");
            writer.WriteUTF(FilterPlaytime ?? "");
            writer.WriteUTF(FilterInterest ?? "");
            writer.WriteUTF(FilterMinMaxGuildLevel ?? "");
            writer.WriteUTF(FilterRecruitmentType ?? "");
            writer.WriteUTF(FilterMinMaxCharacterLevel ?? "");
            writer.WriteUTF(FilterMinMaxAchievement ?? "");
            writer.WriteUTF(FilterSearchName ?? "");
            writer.WriteUTF(FilterLastSort ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            ApplyText = reader.ReadUTF();
            GuildId = reader.ReadVarInt();
            TimeSpent = reader.ReadVarInt();
            FilterLanguage = reader.ReadUTF();
            FilterAmbiance = reader.ReadUTF();
            FilterPlaytime = reader.ReadUTF();
            FilterInterest = reader.ReadUTF();
            FilterMinMaxGuildLevel = reader.ReadUTF();
            FilterRecruitmentType = reader.ReadUTF();
            FilterMinMaxCharacterLevel = reader.ReadUTF();
            FilterMinMaxAchievement = reader.ReadUTF();
            FilterSearchName = reader.ReadUTF();
            FilterLastSort = reader.ReadUTF();
        }
    }
}
