namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class KamaDebtInformation : DebtInformation
    {
        public new const short Id = 2104;
        public override short TypeId
        {
            get { return Id; }
        }
        public long Kamas { get; set; }

        public KamaDebtInformation(long kamas)
        {
            this.Kamas = kamas;
        }

        public KamaDebtInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(Kamas);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Kamas = reader.ReadVarLong();
        }
    }
}
