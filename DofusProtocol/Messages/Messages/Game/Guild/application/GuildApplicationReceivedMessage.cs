namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildApplicationReceivedMessage : Message
    {
        public const uint Id = 8148;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string PlayerName { get; set; }
        public long PlayerId { get; set; }

        public GuildApplicationReceivedMessage(string playerName, long playerId)
        {
            this.PlayerName = playerName;
            this.PlayerId = playerId;
        }

        public GuildApplicationReceivedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(PlayerName ?? "");
            writer.WriteVarLong(PlayerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            PlayerName = reader.ReadUTF();
            PlayerId = reader.ReadVarLong();
        }
    }
}
