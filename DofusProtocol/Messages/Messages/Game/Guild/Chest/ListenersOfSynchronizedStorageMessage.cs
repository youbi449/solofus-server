namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ListenersOfSynchronizedStorageMessage : Message
    {
        public const uint Id = 8036;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string[] Players { get; set; }

        public ListenersOfSynchronizedStorageMessage(string[] players)
        {
            this.Players = players;
        }

        public ListenersOfSynchronizedStorageMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Players ?? new string[0]).Length);
            foreach (var item in Players ?? new string[0])
            {
                writer.WriteUTF(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Players = new string[count];
                for (var i = 0; i < count; i++)
                {
                    Players[i] = reader.ReadUTF();
                }
            }
        }
    }
}
