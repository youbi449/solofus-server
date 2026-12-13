namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class NuggetsBeneficiary
    {
        public const short Id = 7825;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public long BeneficiaryPlayerId { get; set; }
        public int NuggetsQuantity { get; set; }

        public NuggetsBeneficiary(long beneficiaryPlayerId, int nuggetsQuantity)
        {
            this.BeneficiaryPlayerId = beneficiaryPlayerId;
            this.NuggetsQuantity = nuggetsQuantity;
        }

        public NuggetsBeneficiary() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(BeneficiaryPlayerId);
            writer.WriteInt(NuggetsQuantity);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            BeneficiaryPlayerId = reader.ReadVarLong();
            NuggetsQuantity = reader.ReadInt();
        }
    }
}
