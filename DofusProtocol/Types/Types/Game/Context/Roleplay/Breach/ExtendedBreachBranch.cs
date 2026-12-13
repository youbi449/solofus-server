namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class ExtendedBreachBranch : BreachBranch
    {
        public new const short Id = 8307;
        public override short TypeId
        {
            get { return Id; }
        }
        public BreachReward[] Rewards { get; set; }
        public int Modifier { get; set; }
        public uint Prize { get; set; }

        public ExtendedBreachBranch(sbyte room, int element, MonsterInGroupLightInformations[] bosses, double map, MonsterInGroupLightInformations[] monsters, BreachReward[] rewards, int modifier, uint prize)
        {
            this.Room = room;
            this.Element = element;
            this.Bosses = bosses;
            this.Map = map;
            this.Monsters = monsters ?? new MonsterInGroupLightInformations[0];
            this.Rewards = rewards;
            this.Modifier = modifier;
            this.Prize = prize;
        }

        public ExtendedBreachBranch() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(Rewards ?? new BreachReward[0]).Count());
            for (var rewardsIndex = 0; rewardsIndex < (Rewards ?? new BreachReward[0]).Count(); rewardsIndex++)
            {
                Rewards[rewardsIndex].Serialize(writer);
            }
            writer.WriteVarInt(Modifier);
            writer.WriteVarInt((int)Prize);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            var rewardsCount = reader.ReadUShort();
            Rewards = new BreachReward[rewardsCount];
            for (var rewardsIndex = 0; rewardsIndex < rewardsCount; rewardsIndex++)
            {
                var objectToAdd = new BreachReward();
                objectToAdd.Deserialize(reader);
                Rewards[rewardsIndex] = objectToAdd;
            }
            Modifier = reader.ReadVarInt();
            Prize = (uint)reader.ReadVarInt();
        }

    }
}
