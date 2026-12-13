namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HumanOptionSpeedMultiplier : HumanOption
    {
        public new const short Id = 4364;
        public override short TypeId
        {
            get { return Id; }
        }
        public int SpeedMultiplier { get; set; }

        public HumanOptionSpeedMultiplier(int speedMultiplier)
        {
            this.SpeedMultiplier = speedMultiplier;
        }

        public HumanOptionSpeedMultiplier() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(SpeedMultiplier);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            SpeedMultiplier = reader.ReadVarInt();
        }
    }
}
