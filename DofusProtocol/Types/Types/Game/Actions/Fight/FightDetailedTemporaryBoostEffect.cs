namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class FightDetailedTemporaryBoostEffect : FightTemporaryBoostEffect
    {
        public new const short Id = 2061;
        public override short TypeId
        {
            get { return Id; }
        }
        public int Param1 { get; set; }
        public int Param2 { get; set; }
        public int Param3 { get; set; }

        public FightDetailedTemporaryBoostEffect(int param1, int param2, int param3)
        {
            this.Param1 = param1;
            this.Param2 = param2;
            this.Param3 = param3;
        }

        public FightDetailedTemporaryBoostEffect() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(Param1);
            writer.WriteInt(Param2);
            writer.WriteInt(Param3);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Param1 = reader.ReadInt();
            Param2 = reader.ReadInt();
            Param3 = reader.ReadInt();
        }
    }
}
