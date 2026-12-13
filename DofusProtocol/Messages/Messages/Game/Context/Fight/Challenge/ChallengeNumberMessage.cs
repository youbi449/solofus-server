namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeNumberMessage : Message
    {
        public const uint Id = 2779;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ChallengeNumber { get; set; }

        public ChallengeNumberMessage(int challengeNumber)
        {
            this.ChallengeNumber = challengeNumber;
        }

        public ChallengeNumberMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ChallengeNumber);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeNumber = reader.ReadVarInt();
        }
    }
}
