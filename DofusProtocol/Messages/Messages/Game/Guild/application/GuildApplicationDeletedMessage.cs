namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildApplicationDeletedMessage : Message
    {
        public const uint Id = 8782;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Deleted { get; set; }

        public GuildApplicationDeletedMessage(bool deleted)
        {
            this.Deleted = deleted;
        }

        public GuildApplicationDeletedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Deleted);
        }

        public override void Deserialize(IDataReader reader)
        {
            Deleted = reader.ReadBoolean();
        }
    }
}
