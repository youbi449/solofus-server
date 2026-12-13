namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class Contribution
    {
        public const short Id = 7492;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public long ContributorId { get; set; }
        public string ContributorName { get; set; }
        public long Amount { get; set; }

        public Contribution(long contributorId, string contributorName, long amount)
        {
            this.ContributorId = contributorId;
            this.ContributorName = contributorName;
            this.Amount = amount;
        }

        public Contribution() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(ContributorId);
            writer.WriteUTF(ContributorName ?? "");
            writer.WriteVarLong(Amount);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ContributorId = reader.ReadVarLong();
            ContributorName = reader.ReadUTF();
            Amount = reader.ReadVarLong();
        }
    }
}
