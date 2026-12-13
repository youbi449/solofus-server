namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFactSheetInformation : AllianceInformation
    {
        public new const short Id = 6340;
        public override short TypeId
        {
            get { return Id; }
        }
        public int CreationDate { get; set; }
        public short NbMembers { get; set; }
        public short NbSubarea { get; set; }
        public short NbTaxCollectors { get; set; }
        public AllianceRecruitmentInformation Recruitment { get; set; }

        public AllianceFactSheetInformation(int creationDate, short nbMembers, short nbSubarea, short nbTaxCollectors, AllianceRecruitmentInformation recruitment)
        {
            this.CreationDate = creationDate;
            this.NbMembers = nbMembers;
            this.NbSubarea = nbSubarea;
            this.NbTaxCollectors = nbTaxCollectors;
            this.Recruitment = recruitment;
        }

        public AllianceFactSheetInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(CreationDate);
            writer.WriteVarShort(NbMembers);
            writer.WriteVarShort(NbSubarea);
            writer.WriteVarShort(NbTaxCollectors);
            (Recruitment ?? new AllianceRecruitmentInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            CreationDate = reader.ReadInt();
            NbMembers = reader.ReadVarShort();
            NbSubarea = reader.ReadVarShort();
            NbTaxCollectors = reader.ReadVarShort();
            Recruitment = new AllianceRecruitmentInformation();
            Recruitment.Deserialize(reader);
        }
    }
}
