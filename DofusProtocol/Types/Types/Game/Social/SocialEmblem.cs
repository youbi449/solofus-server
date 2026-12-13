namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialEmblem
    {
        public const short Id = 6817;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public short SymbolShape { get; set; }
        public int SymbolColor { get; set; }
        public byte BackgroundShape { get; set; }
        public int BackgroundColor { get; set; }

        public SocialEmblem(short symbolShape, int symbolColor, byte backgroundShape, int backgroundColor)
        {
            this.SymbolShape = symbolShape;
            this.SymbolColor = symbolColor;
            this.BackgroundShape = backgroundShape;
            this.BackgroundColor = backgroundColor;
        }

        public SocialEmblem() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(SymbolShape);
            writer.WriteInt(SymbolColor);
            writer.WriteByte(BackgroundShape);
            writer.WriteInt(BackgroundColor);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SymbolShape = reader.ReadVarShort();
            SymbolColor = reader.ReadInt();
            BackgroundShape = reader.ReadByte();
            BackgroundColor = reader.ReadInt();
        }
    }
}
