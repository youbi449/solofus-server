namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialRecruitmentInformation
    {
        public const short Id = 2211;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int SocialId { get; set; }
        public byte RecruitmentType { get; set; }
        public string RecruitmentTitle { get; set; }
        public string RecruitmentText { get; set; }
        public int[] SelectedLanguages { get; set; }
        public int[] SelectedCriterion { get; set; }
        public short MinLevel { get; set; }
        public bool MinLevelFacultative { get; set; }
        public bool InvalidatedByModeration { get; set; }
        public string LastEditPlayerName { get; set; }
        public double LastEditDate { get; set; }
        public bool RecruitmentAutoLocked { get; set; }

        public SocialRecruitmentInformation(int socialId, byte recruitmentType, string recruitmentTitle, string recruitmentText, int[] selectedLanguages, int[] selectedCriterion, short minLevel, bool minLevelFacultative, bool invalidatedByModeration, string lastEditPlayerName, double lastEditDate, bool recruitmentAutoLocked)
        {
            this.SocialId = socialId;
            this.RecruitmentType = recruitmentType;
            this.RecruitmentTitle = recruitmentTitle;
            this.RecruitmentText = recruitmentText;
            this.SelectedLanguages = selectedLanguages;
            this.SelectedCriterion = selectedCriterion;
            this.MinLevel = minLevel;
            this.MinLevelFacultative = minLevelFacultative;
            this.InvalidatedByModeration = invalidatedByModeration;
            this.LastEditPlayerName = lastEditPlayerName;
            this.LastEditDate = lastEditDate;
            this.RecruitmentAutoLocked = recruitmentAutoLocked;
        }

        public SocialRecruitmentInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, MinLevelFacultative);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, InvalidatedByModeration);
            box0 = BooleanByteWrapper.SetFlag(box0, 2, RecruitmentAutoLocked);
            writer.WriteByte(box0);
            writer.WriteVarInt(SocialId);
            writer.WriteByte(RecruitmentType);
            writer.WriteUTF(RecruitmentTitle ?? "");
            writer.WriteUTF(RecruitmentText ?? "");
            writer.WriteShort((short)(SelectedLanguages ?? new int[0]).Length);
            foreach (var item in SelectedLanguages ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
            writer.WriteShort((short)(SelectedCriterion ?? new int[0]).Length);
            foreach (var item in SelectedCriterion ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
            writer.WriteShort(MinLevel);
            writer.WriteUTF(LastEditPlayerName ?? "");
            writer.WriteDouble(LastEditDate);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var box0 = reader.ReadByte();
            MinLevelFacultative = BooleanByteWrapper.GetFlag(box0, 0);
            InvalidatedByModeration = BooleanByteWrapper.GetFlag(box0, 1);
            RecruitmentAutoLocked = BooleanByteWrapper.GetFlag(box0, 2);
            SocialId = reader.ReadVarInt();
            RecruitmentType = reader.ReadByte();
            RecruitmentTitle = reader.ReadUTF();
            RecruitmentText = reader.ReadUTF();
            {
                var count = reader.ReadUShort();
                SelectedLanguages = new int[count];
                for (var i = 0; i < count; i++)
                {
                    SelectedLanguages[i] = reader.ReadVarInt();
                }
            }
            {
                var count = reader.ReadUShort();
                SelectedCriterion = new int[count];
                for (var i = 0; i < count; i++)
                {
                    SelectedCriterion[i] = reader.ReadVarInt();
                }
            }
            MinLevel = reader.ReadShort();
            LastEditPlayerName = reader.ReadUTF();
            LastEditDate = reader.ReadDouble();
        }
    }
}
