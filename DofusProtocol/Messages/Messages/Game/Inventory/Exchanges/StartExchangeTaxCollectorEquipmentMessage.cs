namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StartExchangeTaxCollectorEquipmentMessage : Message
    {
        public const uint Id = 878;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double Uid { get; set; }

        public StartExchangeTaxCollectorEquipmentMessage(double uid)
        {
            this.Uid = uid;
        }

        public StartExchangeTaxCollectorEquipmentMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(Uid);
        }

        public override void Deserialize(IDataReader reader)
        {
            Uid = reader.ReadDouble();
        }
    }
}
