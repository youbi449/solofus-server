namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class GuildGetPlayerApplicationMessage : Message
    {
        public const uint Id = 5398;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildGetPlayerApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
