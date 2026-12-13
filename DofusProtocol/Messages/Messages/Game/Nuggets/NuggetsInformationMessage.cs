namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class NuggetsInformationMessage : Message
    {
        public const uint Id = 5214;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int NuggetsQuantity { get; set; }

        public NuggetsInformationMessage(int nuggetsQuantity)
        {
            this.NuggetsQuantity = nuggetsQuantity;
        }

        public NuggetsInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(NuggetsQuantity);
        }

        public override void Deserialize(IDataReader reader)
        {
            NuggetsQuantity = reader.ReadInt();
        }
    }
}
