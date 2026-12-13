namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class DiceRollRequestMessage : Message
    {
        public const uint Id = 8901;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int Dice { get; set; }
        public int Faces { get; set; }
        public byte Channel { get; set; }

        public DiceRollRequestMessage(int dice, int faces, byte channel)
        {
            this.Dice = dice;
            this.Faces = faces;
            this.Channel = channel;
        }

        public DiceRollRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(Dice);
            writer.WriteVarInt(Faces);
            writer.WriteByte(Channel);
        }

        public override void Deserialize(IDataReader reader)
        {
            Dice = reader.ReadVarInt();
            Faces = reader.ReadVarInt();
            Channel = reader.ReadByte();
        }
    }
}
