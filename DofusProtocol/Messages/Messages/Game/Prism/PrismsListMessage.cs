namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class PrismsListMessage : Message
    {
        public const uint Id = 7733;
        public override uint MessageId
        {
            get { return Id; }
        }
        public PrismGeolocalizedInformation[] Prisms { get; set; }

        public PrismsListMessage(PrismGeolocalizedInformation[] prisms)
        {
            this.Prisms = prisms;
        }

        public PrismsListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Prisms.Count());
            for (var prismsIndex = 0; prismsIndex < Prisms.Count(); prismsIndex++)
            {
                var objectToSend = Prisms[prismsIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var prismsCount = reader.ReadUShort();
            Prisms = new PrismGeolocalizedInformation[prismsCount];
            for (var prismsIndex = 0; prismsIndex < prismsCount; prismsIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<PrismGeolocalizedInformation>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Prisms[prismsIndex] = objectToAdd;
            }
        }

    }
}
