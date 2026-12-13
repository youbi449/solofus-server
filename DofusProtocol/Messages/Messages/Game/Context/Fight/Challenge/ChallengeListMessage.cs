namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeListMessage : Message
    {
        public const uint Id = 4436;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ChallengeInformation[] ChallengesInformation { get; set; }

        public ChallengeListMessage(ChallengeInformation[] challengesInformation)
        {
            this.ChallengesInformation = challengesInformation;
        }

        public ChallengeListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(ChallengesInformation ?? new ChallengeInformation[0]).Length);
            foreach (var item in ChallengesInformation ?? new ChallengeInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                ChallengesInformation = new ChallengeInformation[count];
                for (var i = 0; i < count; i++)
                {
                    ChallengesInformation[i] = new ChallengeInformation();
                    ChallengesInformation[i].Deserialize(reader);
                }
            }
        }
    }
}
