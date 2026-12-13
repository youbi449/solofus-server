namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class NuggetsDistributionMessage : Message
    {
        public const uint Id = 3417;
        public override uint MessageId
        {
            get { return Id; }
        }
        public NuggetsBeneficiary[] Beneficiaries { get; set; }

        public NuggetsDistributionMessage(NuggetsBeneficiary[] beneficiaries)
        {
            this.Beneficiaries = beneficiaries;
        }

        public NuggetsDistributionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Beneficiaries ?? new NuggetsBeneficiary[0]).Length);
            foreach (var item in Beneficiaries ?? new NuggetsBeneficiary[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Beneficiaries = new NuggetsBeneficiary[count];
                for (var i = 0; i < count; i++)
                {
                    Beneficiaries[i] = new NuggetsBeneficiary();
                    Beneficiaries[i].Deserialize(reader);
                }
            }
        }
    }
}
