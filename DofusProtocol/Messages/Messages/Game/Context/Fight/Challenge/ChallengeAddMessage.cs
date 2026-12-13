namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeAddMessage : Message
    {
        public const uint Id = 8563;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ChallengeInformation ChallengeInformation { get; set; }

        public ChallengeAddMessage(ChallengeInformation challengeInformation)
        {
            this.ChallengeInformation = challengeInformation ?? new ChallengeInformation();
        }

        public ChallengeAddMessage()
        {
            ChallengeInformation = new ChallengeInformation();
        }

        public override void Serialize(IDataWriter writer)
        {
            ChallengeInformation.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeInformation = new ChallengeInformation();
            ChallengeInformation.Deserialize(reader);
        }
    }
}
