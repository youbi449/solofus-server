namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiConsumeBufferRequestMessage : Message
    {
        public const uint Id = 2127;
        public override uint MessageId
        {
            get { return Id; }
        }

        public HaapiConsumeBufferRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
