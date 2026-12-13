namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeObjectTransfertAllToInvMessage : Message
    {
        public const uint Id = 4357;
        public override uint MessageId
        {
            get { return Id; }
        }

        public ExchangeObjectTransfertAllToInvMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}
