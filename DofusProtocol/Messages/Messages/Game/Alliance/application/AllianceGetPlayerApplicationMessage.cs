namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceGetPlayerApplicationMessage : Message
    {
        public const uint Id = 3631;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceGetPlayerApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
