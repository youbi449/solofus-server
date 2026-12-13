namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StartListenTaxCollectorPresetsUpdatesMessage : Message
    {
        public const uint Id = 3876;
        public override uint MessageId
        {
            get { return Id; }
        }

        public StartListenTaxCollectorPresetsUpdatesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
