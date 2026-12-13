namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SpawnScaledMonsterInformation : BaseSpawnMonsterInformation
    {
        public new const short Id = 8568;
        public override short TypeId
        {
            get { return Id; }
        }
        public short CreatureLevel { get; set; }

        public SpawnScaledMonsterInformation(short creatureLevel)
        {
            this.CreatureLevel = creatureLevel;
        }

        public SpawnScaledMonsterInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort(CreatureLevel);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            CreatureLevel = reader.ReadShort();
        }
    }
}
