namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderRefusedBeforeTurn : SurrenderRefused
    {
        public new const short Id = 9548;
        public override short TypeId
        {
            get { return Id; }
        }
        public int MinTurnForSurrender { get; set; }

        public SurrenderRefusedBeforeTurn(int minTurnForSurrender)
        {
            this.MinTurnForSurrender = minTurnForSurrender;
        }

        public SurrenderRefusedBeforeTurn() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(MinTurnForSurrender);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            MinTurnForSurrender = reader.ReadInt();
        }
    }
}
