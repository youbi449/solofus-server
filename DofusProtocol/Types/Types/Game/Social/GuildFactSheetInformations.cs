namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildFactSheetInformations : GuildInformations
    {
        public new const short Id = 643;
        public override short TypeId
        {
            get { return Id; }
        }
        public ulong LeaderId { get; set; }
        public ushort NbMembers { get; set; }
        public short LastActivityDay { get; set; }
        public GuildRecruitmentInformation Recruitment { get; set; }
        public int NbPendingApply { get; set; }

        public GuildFactSheetInformations(uint guildId, string guildName, byte guildLevel, SocialEmblem guildEmblem, ulong leaderId, ushort nbMembers)
        {
            this.GuildId = guildId;
            this.GuildName = guildName;
            this.GuildLevel = guildLevel;
            this.GuildEmblem = guildEmblem;
            this.LeaderId = leaderId;
            this.NbMembers = nbMembers;
            this.Recruitment = new GuildRecruitmentInformation();
        }

        public GuildFactSheetInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarULong(LeaderId);
            writer.WriteVarUShort(NbMembers);
            writer.WriteShort(LastActivityDay);
            (Recruitment ?? new GuildRecruitmentInformation()).Serialize(writer);
            writer.WriteInt(NbPendingApply);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            LeaderId = reader.ReadVarULong();
            NbMembers = reader.ReadVarUShort();
            LastActivityDay = reader.ReadShort();
            Recruitment = new GuildRecruitmentInformation();
            Recruitment.Deserialize(reader);
            NbPendingApply = reader.ReadInt();
        }

    }
}
