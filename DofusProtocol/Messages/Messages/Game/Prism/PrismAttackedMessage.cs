namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismAttackedMessage : Message
    {
        public const uint Id = 48;
        public override uint MessageId
        {
            get { return Id; }
        }
        public PrismGeolocalizedInformation Prism { get; set; }

        public PrismAttackedMessage(PrismGeolocalizedInformation prism)
        {
            this.Prism = prism;
        }

        public PrismAttackedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Prism ?? new PrismGeolocalizedInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Prism = new PrismGeolocalizedInformation();
            Prism.Deserialize(reader);
        }
    }
}
