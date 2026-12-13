namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPaddockActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 3935;
        public override short TypeId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }
        public string PlayerName { get; set; }
        public MapCoordinatesExtended PaddockCoordinates { get; set; }
        public double FarmId { get; set; }
        public byte PaddockEventType { get; set; }

        public GuildPaddockActivity(long playerId, string playerName, MapCoordinatesExtended paddockCoordinates, double farmId, byte paddockEventType)
        {
            this.PlayerId = playerId;
            this.PlayerName = playerName;
            this.PaddockCoordinates = paddockCoordinates;
            this.FarmId = farmId;
            this.PaddockEventType = paddockEventType;
        }

        public GuildPaddockActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(PlayerId);
            writer.WriteUTF(PlayerName ?? "");
            (PaddockCoordinates ?? new MapCoordinatesExtended()).Serialize(writer);
            writer.WriteDouble(FarmId);
            writer.WriteByte(PaddockEventType);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            PlayerId = reader.ReadVarLong();
            PlayerName = reader.ReadUTF();
            PaddockCoordinates = new MapCoordinatesExtended();
            PaddockCoordinates.Deserialize(reader);
            FarmId = reader.ReadDouble();
            PaddockEventType = reader.ReadByte();
        }
    }
}
