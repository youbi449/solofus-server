namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameFightEffectTriggerCount
    {
        public const short Id = 7405;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int EffectId { get; set; }
        public double TargetId { get; set; }
        public short Count { get; set; }

        public GameFightEffectTriggerCount(int effectId, double targetId, short count)
        {
            this.EffectId = effectId;
            this.TargetId = targetId;
            this.Count = count;
        }

        public GameFightEffectTriggerCount() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(EffectId);
            writer.WriteDouble(TargetId);
            writer.WriteShort(Count);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            EffectId = reader.ReadVarInt();
            TargetId = reader.ReadDouble();
            Count = reader.ReadShort();
        }
    }
}
