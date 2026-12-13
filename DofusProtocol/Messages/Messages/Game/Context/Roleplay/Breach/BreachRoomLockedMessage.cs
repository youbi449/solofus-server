namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BreachRoomLockedMessage : Message
    {
        public const uint Id = 8241;
        public override uint MessageId
        {
            get { return Id; }
        }

        public BreachRoomLockedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
