namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class KnownZaapListMessage : Message
    {
        public const uint Id = 5253;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double[] Destinations { get; set; }

        public KnownZaapListMessage(double[] destinations)
        {
            this.Destinations = destinations;
        }

        public KnownZaapListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Destinations ?? new double[0]).Length);
            foreach (var item in Destinations ?? new double[0])
            {
                writer.WriteDouble(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Destinations = new double[count];
                for (var i = 0; i < count; i++)
                {
                    Destinations[i] = reader.ReadDouble();
                }
            }
        }
    }
}
