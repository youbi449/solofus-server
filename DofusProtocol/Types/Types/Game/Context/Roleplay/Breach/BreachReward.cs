namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class BreachReward
    {
        public const short Id  = 3273;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint ObjectId { get; set; }
        public byte[] BuyLocks { get; set; }
        public string BuyCriterion { get; set; }
        public bool Bought { get; set; }
        public uint RemainingQty { get; set; }
        public uint Price { get; set; }

        public BreachReward(uint objectId, byte[] buyLocks, string buyCriterion, bool bought, uint price)
        {
            this.ObjectId = objectId;
            this.BuyLocks = buyLocks;
            this.BuyCriterion = buyCriterion;
            this.Bought = bought;
            this.Price = price;
        }

        public BreachReward(uint objectId, byte[] buyLocks, string buyCriterion, uint remainingQty, uint price)
        {
            this.ObjectId = objectId;
            this.BuyLocks = buyLocks;
            this.BuyCriterion = buyCriterion;
            this.RemainingQty = remainingQty;
            this.Price = price;
        }

        public BreachReward() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt((int)ObjectId);
            writer.WriteShort((short)BuyLocks.Count());
            for (var buyLocksIndex = 0; buyLocksIndex < BuyLocks.Count(); buyLocksIndex++)
            {
                writer.WriteByte(BuyLocks[buyLocksIndex]);
            }
            writer.WriteUTF(BuyCriterion);
            writer.WriteVarInt((int)RemainingQty);
            writer.WriteVarInt((int)Price);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = (uint)reader.ReadVarInt();
            var buyLocksCount = reader.ReadUShort();
            BuyLocks = new byte[buyLocksCount];
            for (var buyLocksIndex = 0; buyLocksIndex < buyLocksCount; buyLocksIndex++)
            {
                BuyLocks[buyLocksIndex] = reader.ReadByte();
            }
            BuyCriterion = reader.ReadUTF();
            RemainingQty = (uint)reader.ReadVarInt();
            Price = (uint)reader.ReadVarInt();
        }

    }
}
