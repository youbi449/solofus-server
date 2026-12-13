namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeSelectionMessage : Message
    {
        public const uint Id = 5920;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ChallengeId { get; set; }

        public ChallengeSelectionMessage(int challengeId)
        {
            this.ChallengeId = challengeId;
        }

        public ChallengeSelectionMessage() { }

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
