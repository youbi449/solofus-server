namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StopListenTaxCollectorPresetsUpdatesMessage : Message
    {
        public const uint Id = 4043;
        public override uint MessageId
        {
            get { return Id; }
        }

        public StopListenTaxCollectorPresetsUpdatesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
