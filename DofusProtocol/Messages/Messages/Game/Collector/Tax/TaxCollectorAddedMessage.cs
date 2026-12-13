namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorAddedMessage : Message
    {
        public const uint Id = 7370;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long CallerId { get; set; }
        public TaxCollectorInformations Description { get; set; }

        public TaxCollectorAddedMessage(long callerId, TaxCollectorInformations description)
        {
            this.CallerId = callerId;
            this.Description = description;
        }

        public TaxCollectorAddedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(CallerId);
            var _description = Description ?? new TaxCollectorInformations();
            writer.WriteShort(_description.TypeId);
            _description.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            CallerId = reader.ReadVarLong();
            Description = ProtocolTypeManager.GetInstance<TaxCollectorInformations>(reader.ReadShort());
            Description.Deserialize(reader);
        }
    }
}
