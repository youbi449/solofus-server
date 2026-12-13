namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeProposalMessage : Message
    {
        public const uint Id = 8830;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ChallengeInformation[] ChallengeProposals { get; set; }
        public double Timer { get; set; }

        public ChallengeProposalMessage(ChallengeInformation[] challengeProposals, double timer)
        {
            this.ChallengeProposals = challengeProposals;
            this.Timer = timer;
        }

        public ChallengeProposalMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(ChallengeProposals ?? new ChallengeInformation[0]).Length);
            foreach (var item in ChallengeProposals ?? new ChallengeInformation[0])
            {
                item.Serialize(writer);
            }
            writer.WriteDouble(Timer);
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                ChallengeProposals = new ChallengeInformation[count];
                for (var i = 0; i < count; i++)
                {
                    ChallengeProposals[i] = new ChallengeInformation();
                    ChallengeProposals[i].Deserialize(reader);
                }
            }
            Timer = reader.ReadDouble();
        }
    }
}
