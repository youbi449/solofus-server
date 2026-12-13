namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeTypesExchangerDescriptionForUserMessage : Message
    {
        public const uint Id = 6572;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ObjectType { get; set; }
        public uint[] TypeDescription { get; set; }

        public ExchangeTypesExchangerDescriptionForUserMessage(int objectType, uint[] typeDescription)
        {
            this.ObjectType = objectType;
            this.TypeDescription = typeDescription;
        }

        public ExchangeTypesExchangerDescriptionForUserMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(ObjectType);
            writer.WriteShort((short)TypeDescription.Count());
            for (var typeDescriptionIndex = 0; typeDescriptionIndex < TypeDescription.Count(); typeDescriptionIndex++)
            {
                writer.WriteVarUInt(TypeDescription[typeDescriptionIndex]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectType = reader.ReadInt();
            var typeDescriptionCount = reader.ReadUShort();
            TypeDescription = new uint[typeDescriptionCount];
            for (var typeDescriptionIndex = 0; typeDescriptionIndex < typeDescriptionCount; typeDescriptionIndex++)
            {
                TypeDescription[typeDescriptionIndex] = reader.ReadVarUInt();
            }
        }

    }
}
