namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StartListenNuggetsMessage : Message
    {
        public const uint Id = 4559;
        public override uint MessageId
        {
            get { return Id; }
        }

        public StartListenNuggetsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
