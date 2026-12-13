namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeTargetsRequestMessage : Message
    {
        public const uint Id = 2450;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ChallengeId { get; set; }

        public ChallengeTargetsRequestMessage(uint challengeId)
        {
            this.ChallengeId = challengeId;
        }

        public ChallengeTargetsRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ChallengeId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeId = reader.ReadVarUInt();
        }
    }
}
