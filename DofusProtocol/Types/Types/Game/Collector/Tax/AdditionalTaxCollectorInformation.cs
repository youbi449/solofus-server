namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AdditionalTaxCollectorInformation
    {
        public const short Id = 1456;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public long CollectorCallerId { get; set; }
        public string CollectorCallerName { get; set; }
        public int Date { get; set; }

        public AdditionalTaxCollectorInformation(long collectorCallerId, string collectorCallerName, int date)
        {
            this.CollectorCallerId = collectorCallerId;
            this.CollectorCallerName = collectorCallerName;
            this.Date = date;
        }

        public AdditionalTaxCollectorInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(CollectorCallerId);
            writer.WriteUTF(CollectorCallerName ?? "");
            writer.WriteInt(Date);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            CollectorCallerId = reader.ReadVarLong();
            CollectorCallerName = reader.ReadUTF();
            Date = reader.ReadInt();
        }
    }
}
