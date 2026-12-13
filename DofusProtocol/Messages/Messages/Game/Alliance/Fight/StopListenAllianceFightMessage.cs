namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StopListenAllianceFightMessage : Message
    {
        public const uint Id = 6339;
        public override uint MessageId
        {
            get { return Id; }
        }

        public StopListenAllianceFightMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
