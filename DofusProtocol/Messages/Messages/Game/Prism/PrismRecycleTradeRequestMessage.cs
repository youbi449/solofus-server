namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismRecycleTradeRequestMessage : Message
    {
        public const uint Id = 299;
        public override uint MessageId
        {
            get { return Id; }
        }

        public PrismRecycleTradeRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
