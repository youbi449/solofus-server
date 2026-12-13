namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceApplicationListenMessage : Message
    {
        public const uint Id = 8909;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Listen { get; set; }

        public AllianceApplicationListenMessage(bool listen)
        {
            this.Listen = listen;
        }

        public AllianceApplicationListenMessage() { }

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
