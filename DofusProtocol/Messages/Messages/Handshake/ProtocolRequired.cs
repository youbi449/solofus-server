namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ProtocolRequired : Message
    {
        // Dofus 2.73 protocol id (was 1 in 2.51)
        public const uint Id = 1939;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Version { get; set; }

        public ProtocolRequired(string version)
        {
            this.Version = version;
        }

        public ProtocolRequired() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Version);
        }

        public override void Deserialize(IDataReader reader)
        {
            Version = reader.ReadUTF();
        }

    }
}
