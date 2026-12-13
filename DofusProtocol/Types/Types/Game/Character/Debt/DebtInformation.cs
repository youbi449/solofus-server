namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class DebtInformation
    {
        public const short Id = 8943;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public double ObjectId { get; set; }
        public double Timestamp { get; set; }

        public DebtInformation(double objectId, double timestamp)
        {
            this.ObjectId = objectId;
            this.Timestamp = timestamp;
        }

        public DebtInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(ObjectId);
            writer.WriteDouble(Timestamp);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadDouble();
            Timestamp = reader.ReadDouble();
        }
    }
}
