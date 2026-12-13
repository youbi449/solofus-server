namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildLogbookEntryBasicInformation
    {
        public const short Id = 8590;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int ObjectId { get; set; }
        public double Date { get; set; }

        public GuildLogbookEntryBasicInformation(int objectId, double date)
        {
            this.ObjectId = objectId;
            this.Date = date;
        }

        public GuildLogbookEntryBasicInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ObjectId);
            writer.WriteDouble(Date);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarInt();
            Date = reader.ReadDouble();
        }
    }
}
