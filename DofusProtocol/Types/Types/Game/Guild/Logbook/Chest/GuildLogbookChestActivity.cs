namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildLogbookChestActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 9067;
        public override short TypeId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }
        public string PlayerName { get; set; }
        public byte EventType { get; set; }
        public int Quantity { get; set; }
        public ObjectItemNotInContainer @Object { get; set; }
        public int SourceTabId { get; set; }
        public int DestinationTabId { get; set; }

        public GuildLogbookChestActivity(long playerId, string playerName, byte eventType, int quantity, ObjectItemNotInContainer value, int sourceTabId, int destinationTabId)
        {
            this.PlayerId = playerId;
            this.PlayerName = playerName;
            this.EventType = eventType;
            this.Quantity = quantity;
            this.@Object = value;
            this.SourceTabId = sourceTabId;
            this.DestinationTabId = destinationTabId;
        }

        public GuildLogbookChestActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(PlayerId);
            writer.WriteUTF(PlayerName ?? "");
            writer.WriteByte(EventType);
            writer.WriteInt(Quantity);
            (@Object ?? new ObjectItemNotInContainer()).Serialize(writer);
            writer.WriteInt(SourceTabId);
            writer.WriteInt(DestinationTabId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            PlayerId = reader.ReadVarLong();
            PlayerName = reader.ReadUTF();
            EventType = reader.ReadByte();
            Quantity = reader.ReadInt();
            @Object = new ObjectItemNotInContainer();
            @Object.Deserialize(reader);
            SourceTabId = reader.ReadInt();
            DestinationTabId = reader.ReadInt();
        }
    }
}
