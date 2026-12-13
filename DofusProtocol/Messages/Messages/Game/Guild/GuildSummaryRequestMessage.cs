namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildSummaryRequestMessage : PaginationRequestAbstractMessage
    {
        public new const uint Id = 1163;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string NameFilter { get; set; }
        public bool HideFullFilter { get; set; }
        public bool FollowingGuildCriteria { get; set; }
        public int[] CriterionFilter { get; set; }
        public int[] LanguagesFilter { get; set; }
        public byte[] RecruitmentTypeFilter { get; set; }
        public short MinLevelFilter { get; set; }
        public short MaxLevelFilter { get; set; }
        public short MinPlayerLevelFilter { get; set; }
        public short MaxPlayerLevelFilter { get; set; }
        public int MinSuccessFilter { get; set; }
        public int MaxSuccessFilter { get; set; }
        public byte SortType { get; set; }
        public bool SortDescending { get; set; }

        public GuildSummaryRequestMessage(string nameFilter, bool hideFullFilter, bool followingGuildCriteria, int[] criterionFilter, int[] languagesFilter, byte[] recruitmentTypeFilter, short minLevelFilter, short maxLevelFilter, short minPlayerLevelFilter, short maxPlayerLevelFilter, int minSuccessFilter, int maxSuccessFilter, byte sortType, bool sortDescending)
        {
            this.NameFilter = nameFilter;
            this.HideFullFilter = hideFullFilter;
            this.FollowingGuildCriteria = followingGuildCriteria;
            this.CriterionFilter = criterionFilter;
            this.LanguagesFilter = languagesFilter;
            this.RecruitmentTypeFilter = recruitmentTypeFilter;
            this.MinLevelFilter = minLevelFilter;
            this.MaxLevelFilter = maxLevelFilter;
            this.MinPlayerLevelFilter = minPlayerLevelFilter;
            this.MaxPlayerLevelFilter = maxPlayerLevelFilter;
            this.MinSuccessFilter = minSuccessFilter;
            this.MaxSuccessFilter = maxSuccessFilter;
            this.SortType = sortType;
            this.SortDescending = sortDescending;
        }

        public GuildSummaryRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, HideFullFilter);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, FollowingGuildCriteria);
            box0 = BooleanByteWrapper.SetFlag(box0, 2, SortDescending);
            writer.WriteByte(box0);
            writer.WriteUTF(NameFilter ?? "");
            writer.WriteShort((short)(CriterionFilter ?? new int[0]).Length);
            foreach (var item in CriterionFilter ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
            writer.WriteShort((short)(LanguagesFilter ?? new int[0]).Length);
            foreach (var item in LanguagesFilter ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
            writer.WriteShort((short)(RecruitmentTypeFilter ?? new byte[0]).Length);
            foreach (var item in RecruitmentTypeFilter ?? new byte[0])
            {
                writer.WriteByte(item);
            }
            writer.WriteShort(MinLevelFilter);
            writer.WriteShort(MaxLevelFilter);
            writer.WriteShort(MinPlayerLevelFilter);
            writer.WriteShort(MaxPlayerLevelFilter);
            writer.WriteVarInt(MinSuccessFilter);
            writer.WriteVarInt(MaxSuccessFilter);
            writer.WriteByte(SortType);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            var box0 = reader.ReadByte();
            HideFullFilter = BooleanByteWrapper.GetFlag(box0, 0);
            FollowingGuildCriteria = BooleanByteWrapper.GetFlag(box0, 1);
            SortDescending = BooleanByteWrapper.GetFlag(box0, 2);
            NameFilter = reader.ReadUTF();
            {
                var count = reader.ReadUShort();
                CriterionFilter = new int[count];
                for (var i = 0; i < count; i++)
                {
                    CriterionFilter[i] = reader.ReadVarInt();
                }
            }
            {
                var count = reader.ReadUShort();
                LanguagesFilter = new int[count];
                for (var i = 0; i < count; i++)
                {
                    LanguagesFilter[i] = reader.ReadVarInt();
                }
            }
            {
                var count = reader.ReadUShort();
                RecruitmentTypeFilter = new byte[count];
                for (var i = 0; i < count; i++)
                {
                    RecruitmentTypeFilter[i] = reader.ReadByte();
                }
            }
            MinLevelFilter = reader.ReadShort();
            MaxLevelFilter = reader.ReadShort();
            MinPlayerLevelFilter = reader.ReadShort();
            MaxPlayerLevelFilter = reader.ReadShort();
            MinSuccessFilter = reader.ReadVarInt();
            MaxSuccessFilter = reader.ReadVarInt();
            SortType = reader.ReadByte();
        }
    }
}
