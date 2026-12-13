namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterDeletionPrepareRequestMessage : Message
    {
        public const uint Id = 3535;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long CharacterId { get; set; }

        public CharacterDeletionPrepareRequestMessage(long characterId)
        {
            this.CharacterId = characterId;
        }

        public CharacterDeletionPrepareRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(CharacterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            CharacterId = reader.ReadVarLong();
        }
    }
}
