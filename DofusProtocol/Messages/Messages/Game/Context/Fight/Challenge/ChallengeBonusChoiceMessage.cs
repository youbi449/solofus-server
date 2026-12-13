namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeBonusChoiceMessage : Message
    {
        public const uint Id = 2271;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte ChallengeBonus { get; set; }

        public ChallengeBonusChoiceMessage(byte challengeBonus)
        {
            this.ChallengeBonus = challengeBonus;
        }

        public ChallengeBonusChoiceMessage() { }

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
