namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceApplicationPresenceMessage : Message
    {
        public const uint Id = 8886;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool IsApplication { get; set; }

        public AllianceApplicationPresenceMessage(bool isApplication)
        {
            this.IsApplication = isApplication;
        }

        public AllianceApplicationPresenceMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(IsApplication);
        }

        public override void Deserialize(IDataReader reader)
        {
            IsApplication = reader.ReadBoolean();
        }
    }
}
