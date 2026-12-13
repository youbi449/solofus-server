namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismExchangeRequestMessage : Message
    {
        public const uint Id = 1588;
        public override uint MessageId
        {
            get { return Id; }
        }

        public PrismExchangeRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
