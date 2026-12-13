namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRanksRequestMessage : Message
    {
        public const uint Id = 7629;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceRanksRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
