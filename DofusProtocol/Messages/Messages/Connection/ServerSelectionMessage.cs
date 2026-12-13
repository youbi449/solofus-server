namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ServerSelectionMessage : Message
    {
        // Dofus 2.73 protocol id (was 40 in 2.51)
        public const uint Id = 4134;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort ServerId { get; set; }

        public ServerSelectionMessage(ushort serverId)
        {
            this.ServerId = serverId;
        }

        public ServerSelectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(ServerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ServerId = reader.ReadVarUShort();
        }

    }
}
