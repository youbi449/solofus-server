namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ObtainedItemMessage : Message
    {
        public const uint Id = 9678;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint GenericId { get; set; }
        public uint BaseQuantity { get; set; }

        public ObtainedItemMessage(uint genericId, uint baseQuantity)
        {
            this.GenericId = genericId;
            this.BaseQuantity = baseQuantity;
        }

        public ObtainedItemMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(GenericId);
            writer.WriteVarUInt(BaseQuantity);
        }

        public override void Deserialize(IDataReader reader)
        {
            GenericId = reader.ReadVarUInt();
            BaseQuantity = reader.ReadVarUInt();
        }

    }
}
