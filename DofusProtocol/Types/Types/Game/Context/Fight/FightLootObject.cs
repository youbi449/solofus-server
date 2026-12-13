namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class FightLootObject
    {
        public const short Id = 5840;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int ObjectId { get; set; }
        public int Quantity { get; set; }
        public int PriorityHint { get; set; }

        public FightLootObject(int objectId, int quantity, int priorityHint)
        {
            this.ObjectId = objectId;
            this.Quantity = quantity;
            this.PriorityHint = priorityHint;
        }

        public FightLootObject() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteInt(ObjectId);
            writer.WriteInt(Quantity);
            writer.WriteInt(PriorityHint);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadInt();
            Quantity = reader.ReadInt();
            PriorityHint = reader.ReadInt();
        }
    }
}
