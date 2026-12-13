namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class FightLoot
    {
        public const short Id  = 3066;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public FightLootObject[] Objects { get; set; }
        public ulong Kamas { get; set; }

        public FightLoot(FightLootObject[] objects, ulong kamas)
        {
            this.Objects = objects ?? new FightLootObject[0];
            this.Kamas = kamas;
        }

        public FightLoot()
        {
            Objects = new FightLootObject[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Objects.Count());
            for (var objectsIndex = 0; objectsIndex < Objects.Count(); objectsIndex++)
            {
                Objects[objectsIndex].Serialize(writer);
            }
            writer.WriteVarULong(Kamas);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var objectsCount = reader.ReadUShort();
            Objects = new FightLootObject[objectsCount];
            for (var objectsIndex = 0; objectsIndex < objectsCount; objectsIndex++)
            {
                var objectToAdd = new FightLootObject();
                objectToAdd.Deserialize(reader);
                Objects[objectsIndex] = objectToAdd;
            }
            Kamas = reader.ReadVarULong();
        }

    }
}
