namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeResultMessage : Message
    {
        // Dofus 2.73 client protocol id (6019).
        public const uint Id = 6019;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ChallengeId { get; set; }
        public bool Success { get; set; }

        public ChallengeResultMessage(uint challengeId, bool success)
        {
            this.ChallengeId = challengeId;
            this.Success = success;
        }

        public ChallengeResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ChallengeId);
            writer.WriteBoolean(Success);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeId = reader.ReadVarUInt();
            Success = reader.ReadBoolean();
        }

    }
}
