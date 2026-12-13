namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameFightStartingMessage : Message
    {
        public const uint Id = 6131;
        public override uint MessageId
        {
            get { return Id; }
        }
        public sbyte FightType { get; set; }
        public ushort FightId { get; set; }
        public double AttackerId { get; set; }
        public double DefenderId { get; set; }
        public bool ContainsBoss { get; set; }
        public int[] Monsters { get; set; }

        public GameFightStartingMessage(sbyte fightType, ushort fightId, double attackerId, double defenderId)
            : this(fightType, fightId, attackerId, defenderId, false, new int[0])
        {
        }

        public GameFightStartingMessage(sbyte fightType, ushort fightId, double attackerId, double defenderId, bool containsBoss, int[] monsters)
        {
            this.FightType = fightType;
            this.FightId = fightId;
            this.AttackerId = attackerId;
            this.DefenderId = defenderId;
            this.ContainsBoss = containsBoss;
            this.Monsters = monsters ?? new int[0];
        }

        public GameFightStartingMessage()
        {
            Monsters = new int[0];
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteSByte(FightType);
            writer.WriteVarUShort(FightId);
            writer.WriteDouble(AttackerId);
            writer.WriteDouble(DefenderId);
            writer.WriteBoolean(ContainsBoss);
            var monsters = Monsters ?? new int[0];
            writer.WriteShort((short)monsters.Length);
            for (var i = 0; i < monsters.Length; i++)
            {
                writer.WriteInt(monsters[i]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            FightType = reader.ReadSByte();
            FightId = reader.ReadVarUShort();
            AttackerId = reader.ReadDouble();
            DefenderId = reader.ReadDouble();
            ContainsBoss = reader.ReadBoolean();
            var count = reader.ReadUShort();
            Monsters = new int[count];
            for (var i = 0; i < count; i++)
            {
                Monsters[i] = reader.ReadInt();
            }
        }

    }
}
