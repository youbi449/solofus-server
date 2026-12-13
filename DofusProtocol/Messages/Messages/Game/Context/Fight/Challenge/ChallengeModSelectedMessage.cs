namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeModSelectedMessage : Message
    {
        public const uint Id = 4667;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte ChallengeMod { get; set; }

        public ChallengeModSelectedMessage(byte challengeMod)
        {
            this.ChallengeMod = challengeMod;
        }

        public ChallengeModSelectedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(ChallengeMod);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeMod = reader.ReadByte();
        }
    }
}
