namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceInsiderPrismInformation : PrismInformation
    {
        public new const short Id = 7229;
        public override short TypeId
        {
            get { return Id; }
        }
        public ObjectItem ModuleObject { get; set; }
        public int ModuleType { get; set; }
        public ObjectItem CristalObject { get; set; }
        public int CristalType { get; set; }
        public int CristalNumberLeft { get; set; }

        public AllianceInsiderPrismInformation(sbyte state, int placementDate, int nuggetsCount, int durability, double nextEvolutionDate, ObjectItem moduleObject, int moduleType, ObjectItem cristalObject, int cristalType, int cristalNumberLeft)
            : base(state, placementDate, nuggetsCount, durability, nextEvolutionDate)
        {
            this.ModuleObject = moduleObject;
            this.ModuleType = moduleType;
            this.CristalObject = cristalObject;
            this.CristalType = cristalType;
            this.CristalNumberLeft = cristalNumberLeft;
        }

        public AllianceInsiderPrismInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            ModuleObject.Serialize(writer);
            writer.WriteInt(ModuleType);
            CristalObject.Serialize(writer);
            writer.WriteInt(CristalType);
            writer.WriteInt(CristalNumberLeft);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            ModuleObject = new ObjectItem();
            ModuleObject.Deserialize(reader);
            ModuleType = reader.ReadInt();
            CristalObject = new ObjectItem();
            CristalObject.Deserialize(reader);
            CristalType = reader.ReadInt();
            CristalNumberLeft = reader.ReadInt();
        }

    }
}
