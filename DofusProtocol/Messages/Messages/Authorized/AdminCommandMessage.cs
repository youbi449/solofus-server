namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AdminCommandMessage : Message
    {
        public const uint Id = 9773;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Content { get; set; }
        public Uuid MessageUuid { get; set; }

        public AdminCommandMessage(string content)
        {
            this.Content = content;
            this.MessageUuid = new Uuid("");
        }

        public AdminCommandMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var uuid = MessageUuid ?? new Uuid("");
            uuid.Serialize(writer);
            writer.WriteUTF(Content);
        }

        public override void Deserialize(IDataReader reader)
        {
            MessageUuid = new Uuid();
            MessageUuid.Deserialize(reader);
            Content = reader.ReadUTF();
        }

    }
}
