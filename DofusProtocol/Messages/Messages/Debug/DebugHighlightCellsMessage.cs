namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class DebugHighlightCellsMessage : Message
    {
        public const uint Id = 9357;

        public override uint MessageId
        {
            get { return Id; }
        }

        public int Color { get; set; }
        public ushort[] Cells { get; set; }

        public DebugHighlightCellsMessage(int color, IEnumerable<ushort> cells)
        {
            Color = color;
            Cells = cells == null ? new ushort[0] : cells.ToArray();
        }

        public DebugHighlightCellsMessage(int color, ushort[] cells)
            : this(color, (IEnumerable<ushort>)cells)
        {
        }

        public DebugHighlightCellsMessage()
        {
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(Color);
            writer.WriteShort((short)Cells.Count());

            for (var cellsIndex = 0; cellsIndex < Cells.Length; cellsIndex++)
            {
                writer.WriteVarUShort(Cells[cellsIndex]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Color = (int)reader.ReadDouble();
            var cellsCount = reader.ReadUShort();
            Cells = new ushort[cellsCount];

            for (var cellsIndex = 0; cellsIndex < cellsCount; cellsIndex++)
            {
                Cells[cellsIndex] = reader.ReadVarUShort();
            }
        }
    }
}
