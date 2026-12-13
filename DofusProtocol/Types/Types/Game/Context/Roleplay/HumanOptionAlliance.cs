namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HumanOptionAlliance : HumanOption
    {
        public new const short Id = 7953;
        public override short TypeId
        {
            get { return Id; }
        }
        public AllianceInformation AllianceInformations { get; set; }
        public sbyte Aggressable { get; set; }

        public HumanOptionAlliance(AllianceInformation allianceInformations, sbyte aggressable)
        {
            this.AllianceInformations = allianceInformations;
            this.Aggressable = aggressable;
        }

        public HumanOptionAlliance() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (AllianceInformations ?? new AllianceInformation()).Serialize(writer);
            writer.WriteByte((byte)Aggressable);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceInformations = new AllianceInformation();
            AllianceInformations.Deserialize(reader);
            Aggressable = (sbyte)reader.ReadByte();
        }

    }
}
