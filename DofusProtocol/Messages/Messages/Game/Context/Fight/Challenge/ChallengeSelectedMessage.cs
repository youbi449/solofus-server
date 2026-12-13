namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeSelectedMessage : Message
    {
        public const uint Id = 8045;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ChallengeInformation ChallengeInformation { get; set; }

        public ChallengeSelectedMessage(ChallengeInformation challengeInformation)
        {
            this.ChallengeInformation = challengeInformation;
        }

        public ChallengeSelectedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (ChallengeInformation ?? new ChallengeInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeInformation = new ChallengeInformation();
            ChallengeInformation.Deserialize(reader);
        }
    }
}
