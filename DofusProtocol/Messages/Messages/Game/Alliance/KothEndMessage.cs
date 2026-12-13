namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class KothEndMessage : Message
    {
        public const uint Id = 506;
        public override uint MessageId
        {
            get { return Id; }
        }
        public KothWinner Winner { get; set; }

        public KothEndMessage(KothWinner winner)
        {
            this.Winner = winner;
        }

        public KothEndMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Winner ?? new KothWinner()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Winner = new KothWinner();
            Winner.Deserialize(reader);
        }
    }
}
