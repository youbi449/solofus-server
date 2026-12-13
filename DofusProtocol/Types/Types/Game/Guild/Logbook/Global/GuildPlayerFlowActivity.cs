namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPlayerFlowActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 2970;
        public override short TypeId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }
        public string PlayerName { get; set; }
        public byte PlayerFlowEventType { get; set; }

        public GuildPlayerFlowActivity(long playerId, string playerName, byte playerFlowEventType)
        {
            this.PlayerId = playerId;
            this.PlayerName = playerName;
            this.PlayerFlowEventType = playerFlowEventType;
        }

        public GuildPlayerFlowActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(PlayerId);
            writer.WriteUTF(PlayerName ?? "");
            writer.WriteByte(PlayerFlowEventType);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            PlayerId = reader.ReadVarLong();
            PlayerName = reader.ReadUTF();
            PlayerFlowEventType = reader.ReadByte();
        }
    }
}
