namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiBufferListRequestMessage : Message
    {
        public const uint Id = 4581;
        public override uint MessageId
        {
            get { return Id; }
        }

        public HaapiBufferListRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
