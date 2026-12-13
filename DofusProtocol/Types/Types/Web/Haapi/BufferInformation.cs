namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BufferInformation
    {
        public const short Id = 7749;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public long ObjectId { get; set; }
        public long Amount { get; set; }

        public BufferInformation(long objectId, long amount)
        {
            this.ObjectId = objectId;
            this.Amount = amount;
        }

        public BufferInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(ObjectId);
            writer.WriteVarLong(Amount);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarLong();
            Amount = reader.ReadVarLong();
        }
    }
}
