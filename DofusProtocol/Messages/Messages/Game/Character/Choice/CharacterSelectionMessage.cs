namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterSelectionMessage : Message
    {
        // Dofus 2.73 protocol id (was 152 in 2.51)
        public const uint Id = 6792;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ulong ObjectId { get; set; }

        public CharacterSelectionMessage(ulong objectId)
        {
            this.ObjectId = objectId;
        }

        public CharacterSelectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarULong(ObjectId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarULong();
        }

    }
}

