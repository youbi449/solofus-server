namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AddListenerOnSynchronizedStorageMessage : Message
    {
        public const uint Id = 1826;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Player { get; set; }

        public AddListenerOnSynchronizedStorageMessage(string player)
        {
            this.Player = player;
        }

        public AddListenerOnSynchronizedStorageMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Player ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Player = reader.ReadUTF();
        }
    }
}
