namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RemoveListenerOnSynchronizedStorageMessage : Message
    {
        public const uint Id = 91;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Player { get; set; }

        public RemoveListenerOnSynchronizedStorageMessage(string player)
        {
            this.Player = player;
        }

        public RemoveListenerOnSynchronizedStorageMessage() { }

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
