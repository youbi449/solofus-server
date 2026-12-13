namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildApplicationListenMessage : Message
    {
        public const uint Id = 5367;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Listen { get; set; }

        public GuildApplicationListenMessage(bool listen)
        {
            this.Listen = listen;
        }

        public GuildApplicationListenMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Listen);
        }

        public override void Deserialize(IDataReader reader)
        {
            Listen = reader.ReadBoolean();
        }
    }
}
