namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ConsumeAllGameActionItemMessage : Message
    {
        public const uint Id = 3120;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long CharacterId { get; set; }

        public ConsumeAllGameActionItemMessage(long characterId)
        {
            this.CharacterId = characterId;
        }

        public ConsumeAllGameActionItemMessage() { }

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
