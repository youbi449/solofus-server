namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ConsumeGameActionItemMessage : Message
    {
        public const uint Id = 2113;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ActionId { get; set; }
        public long CharacterId { get; set; }

        public ConsumeGameActionItemMessage(int actionId, long characterId)
        {
            this.ActionId = actionId;
            this.CharacterId = characterId;
        }

        public ConsumeGameActionItemMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(ActionId);
            writer.WriteVarLong(CharacterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActionId = reader.ReadInt();
            CharacterId = reader.ReadVarLong();
        }
    }
}
