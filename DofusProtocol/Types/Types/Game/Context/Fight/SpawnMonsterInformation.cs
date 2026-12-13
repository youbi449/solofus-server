namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SpawnMonsterInformation : BaseSpawnMonsterInformation
    {
        public new const short Id = 571;
        public override short TypeId
        {
            get { return Id; }
        }
        public byte CreatureGrade { get; set; }

        public SpawnMonsterInformation(byte creatureGrade)
        {
            this.CreatureGrade = creatureGrade;
        }

        public SpawnMonsterInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteByte(CreatureGrade);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            CreatureGrade = reader.ReadByte();
        }
    }
}
