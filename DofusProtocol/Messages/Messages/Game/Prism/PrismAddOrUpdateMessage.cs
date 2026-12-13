namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismAddOrUpdateMessage : Message
    {
        public const uint Id = 1525;
        public override uint MessageId
        {
            get { return Id; }
        }
        public PrismGeolocalizedInformation Prism { get; set; }

        public PrismAddOrUpdateMessage(PrismGeolocalizedInformation prism)
        {
            this.Prism = prism;
        }

        public PrismAddOrUpdateMessage() { }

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
