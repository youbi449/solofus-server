namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class FightPhase
    {
        public const short Id = 2770;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public byte Phase { get; set; }
        public double PhaseEndTimeStamp { get; set; }

        public FightPhase(byte phase, double phaseEndTimeStamp)
        {
            this.Phase = phase;
            this.PhaseEndTimeStamp = phaseEndTimeStamp;
        }

        public FightPhase() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Phase);
            writer.WriteDouble(PhaseEndTimeStamp);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Phase = reader.ReadByte();
            PhaseEndTimeStamp = reader.ReadDouble();
        }
    }
}
