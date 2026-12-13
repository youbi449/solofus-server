namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class OpponentSurrenderMessage : Message
    {
        public const uint Id = 6059;
        public override uint MessageId
        {
            get { return Id; }
        }

        public OpponentSurrenderMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
