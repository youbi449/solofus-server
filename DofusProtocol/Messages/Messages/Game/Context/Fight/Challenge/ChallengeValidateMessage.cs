namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeValidateMessage : Message
    {
        public const uint Id = 8427;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ChallengeId { get; set; }

        public ChallengeValidateMessage(int challengeId)
        {
            this.ChallengeId = challengeId;
        }

        public ChallengeValidateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ChallengeId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeId = reader.ReadVarInt();
        }
    }
}
