namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismAttackResultMessage : Message
    {
        public const uint Id = 8541;
        public override uint MessageId
        {
            get { return Id; }
        }
        public PrismGeolocalizedInformation Prism { get; set; }
        public byte Result { get; set; }

        public PrismAttackResultMessage(PrismGeolocalizedInformation prism, byte result)
        {
            this.Prism = prism;
            this.Result = result;
        }

        public PrismAttackResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Prism ?? new PrismGeolocalizedInformation()).Serialize(writer);
            writer.WriteByte(Result);
        }

        public override void Deserialize(IDataReader reader)
        {
            Prism = new PrismGeolocalizedInformation();
            Prism.Deserialize(reader);
            Result = reader.ReadByte();
        }
    }
}
