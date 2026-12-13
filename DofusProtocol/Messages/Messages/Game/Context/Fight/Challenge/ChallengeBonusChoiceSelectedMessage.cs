namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeBonusChoiceSelectedMessage : Message
    {
        public const uint Id = 4926;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte ChallengeBonus { get; set; }

        public ChallengeBonusChoiceSelectedMessage(byte challengeBonus)
        {
            this.ChallengeBonus = challengeBonus;
        }

        public ChallengeBonusChoiceSelectedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(ChallengeBonus);
        }

        public override void Deserialize(IDataReader reader)
        {
            ChallengeBonus = reader.ReadByte();
        }
    }
}
