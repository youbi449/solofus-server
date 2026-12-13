namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceApplicationReceivedMessage : Message
    {
        public const uint Id = 1686;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string PlayerName { get; set; }
        public long PlayerId { get; set; }

        public AllianceApplicationReceivedMessage(string playerName, long playerId)
        {
            this.PlayerName = playerName;
            this.PlayerId = playerId;
        }

        public AllianceApplicationReceivedMessage() { }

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
