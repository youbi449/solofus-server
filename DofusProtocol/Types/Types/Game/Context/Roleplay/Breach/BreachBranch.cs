namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class BreachBranch
    {
        public const short Id  = 7507;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public sbyte Room { get; set; }
        public int Element { get; set; }
        public MonsterInGroupLightInformations[] Bosses { get; set; }
        public double Map { get; set; }
        public short Score { get; set; }
        public short RelativeScore { get; set; }
        public MonsterInGroupLightInformations[] Monsters { get; set; }

        public BreachBranch(sbyte room, int element, MonsterInGroupLightInformations[] bosses, double map, short score = 0, short relativeScore = 0, MonsterInGroupLightInformations[] monsters = null)
        {
            this.Room = room;
            this.Element = element;
            this.Bosses = bosses;
            this.Map = map;
            this.Score = score;
            this.RelativeScore = relativeScore;
            this.Monsters = monsters ?? new MonsterInGroupLightInformations[0];
        }

        public BreachBranch() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteSByte(Room);
            writer.WriteInt(Element);
            writer.WriteShort((short)Bosses.Count());
            for (var bossesIndex = 0; bossesIndex < Bosses.Count(); bossesIndex++)
            {
                var objectToSend = Bosses[bossesIndex];
                objectToSend.Serialize(writer);
            }
            writer.WriteDouble(Map);
            writer.WriteShort(Score);
            writer.WriteShort(RelativeScore);
            writer.WriteShort((short)(Monsters ?? new MonsterInGroupLightInformations[0]).Count());
            for (var monstersIndex = 0; monstersIndex < (Monsters ?? new MonsterInGroupLightInformations[0]).Count(); monstersIndex++)
            {
                Monsters[monstersIndex].Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Room = reader.ReadSByte();
            Element = reader.ReadInt();
            var bossesCount = reader.ReadUShort();
            Bosses = new MonsterInGroupLightInformations[bossesCount];
            for (var bossesIndex = 0; bossesIndex < bossesCount; bossesIndex++)
            {
                var objectToAdd = new MonsterInGroupLightInformations();
                objectToAdd.Deserialize(reader);
                Bosses[bossesIndex] = objectToAdd;
            }
            Map = reader.ReadDouble();
            Score = reader.ReadShort();
            RelativeScore = reader.ReadShort();
            var monstersCount = reader.ReadUShort();
            Monsters = new MonsterInGroupLightInformations[monstersCount];
            for (var monstersIndex = 0; monstersIndex < monstersCount; monstersIndex++)
            {
                var objectToAdd = new MonsterInGroupLightInformations();
                objectToAdd.Deserialize(reader);
                Monsters[monstersIndex] = objectToAdd;
            }
        }

    }
}
