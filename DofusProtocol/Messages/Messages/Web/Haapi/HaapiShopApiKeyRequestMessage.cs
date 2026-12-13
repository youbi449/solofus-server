namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiShopApiKeyRequestMessage : Message
    {
        public const uint Id = 9104;
        public override uint MessageId
        {
            get { return Id; }
        }

        public HaapiShopApiKeyRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
