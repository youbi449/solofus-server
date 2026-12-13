namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BaseSpawnMonsterInformation : SpawnInformation
    {
        public new const short Id = 5062;
        public override short TypeId
        {
            get { return Id; }
        }
        public short CreatureGenericId { get; set; }

        public BaseSpawnMonsterInformation(short creatureGenericId)
        {
            this.CreatureGenericId = creatureGenericId;
        }

        public BaseSpawnMonsterInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarShort(CreatureGenericId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            CreatureGenericId = reader.ReadVarShort();
        }
    }
}
