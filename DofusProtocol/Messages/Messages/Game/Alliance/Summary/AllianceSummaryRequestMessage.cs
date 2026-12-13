namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceSummaryRequestMessage : PaginationRequestAbstractMessage
    {
        public new const uint Id = 4007;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int FilterType { get; set; }
        public string TextFilter { get; set; }
        public bool HideFullFilter { get; set; }
        public bool FollowingAllianceCriteria { get; set; }
        public int[] CriterionFilter { get; set; }
        public byte SortType { get; set; }
        public bool SortDescending { get; set; }
        public int[] LanguagesFilter { get; set; }
        public byte[] RecruitmentTypeFilter { get; set; }
        public short MinPlayerLevelFilter { get; set; }
        public short MaxPlayerLevelFilter { get; set; }

        public AllianceSummaryRequestMessage(int filterType, string textFilter, bool hideFullFilter, bool followingAllianceCriteria, int[] criterionFilter, byte sortType, bool sortDescending, int[] languagesFilter, byte[] recruitmentTypeFilter, short minPlayerLevelFilter, short maxPlayerLevelFilter)
        {
            this.FilterType = filterType;
            this.TextFilter = textFilter;
            this.HideFullFilter = hideFullFilter;
            this.FollowingAllianceCriteria = followingAllianceCriteria;
            this.CriterionFilter = criterionFilter;
            this.SortType = sortType;
            this.SortDescending = sortDescending;
            this.LanguagesFilter = languagesFilter;
            this.RecruitmentTypeFilter = recruitmentTypeFilter;
            this.MinPlayerLevelFilter = minPlayerLevelFilter;
            this.MaxPlayerLevelFilter = maxPlayerLevelFilter;
        }

        public AllianceSummaryRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, HideFullFilter);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, FollowingAllianceCriteria);
            box0 = BooleanByteWrapper.SetFlag(box0, 2, SortDescending);
            writer.WriteByte(box0);
            writer.WriteInt(FilterType);
            writer.WriteUTF(TextFilter ?? "");
            writer.WriteShort((short)(CriterionFilter ?? new int[0]).Length);
            foreach (var item in CriterionFilter ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
            writer.WriteByte(SortType);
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
            writer.WriteShort(MinPlayerLevelFilter);
            writer.WriteShort(MaxPlayerLevelFilter);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            var box0 = reader.ReadByte();
            HideFullFilter = BooleanByteWrapper.GetFlag(box0, 0);
            FollowingAllianceCriteria = BooleanByteWrapper.GetFlag(box0, 1);
            SortDescending = BooleanByteWrapper.GetFlag(box0, 2);
            FilterType = reader.ReadInt();
            TextFilter = reader.ReadUTF();
            {
                var count = reader.ReadUShort();
                CriterionFilter = new int[count];
                for (var i = 0; i < count; i++)
                {
                    CriterionFilter[i] = reader.ReadVarInt();
                }
            }
            SortType = reader.ReadByte();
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
            MinPlayerLevelFilter = reader.ReadShort();
            MaxPlayerLevelFilter = reader.ReadShort();
        }
    }
}
