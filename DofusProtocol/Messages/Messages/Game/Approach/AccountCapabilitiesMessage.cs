namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AccountCapabilitiesMessage : Message
    {
        // Dofus 2.73 protocol id (was 6216 in 2.51); breeds and unlimitedRestatEndDate removed in 2.73
        public const uint Id = 8908;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool TutorialAvailable { get; set; }
        public bool CanCreateNewCharacter { get; set; }
        public int AccountId { get; set; }
        public sbyte Status { get; set; }

        public AccountCapabilitiesMessage(bool tutorialAvailable, bool canCreateNewCharacter, int accountId, sbyte status)
        {
            this.TutorialAvailable = tutorialAvailable;
            this.CanCreateNewCharacter = canCreateNewCharacter;
            this.AccountId = accountId;
            this.Status = status;
        }

        public AccountCapabilitiesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var flag = new byte();
            flag = BooleanByteWrapper.SetFlag(flag, 0, TutorialAvailable);
            flag = BooleanByteWrapper.SetFlag(flag, 1, CanCreateNewCharacter);
            writer.WriteByte(flag);
            writer.WriteInt(AccountId);
            writer.WriteSByte(Status);
        }

        public override void Deserialize(IDataReader reader)
        {
            var flag = reader.ReadByte();
            TutorialAvailable = BooleanByteWrapper.GetFlag(flag, 0);
            CanCreateNewCharacter = BooleanByteWrapper.GetFlag(flag, 1);
            AccountId = reader.ReadInt();
            Status = reader.ReadSByte();
        }

    }
}
