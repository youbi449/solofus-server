namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class ServerOptionalFeaturesMessage : Message
    {
        // Dofus 2.73 protocol id (was 6305 in 2.51); features as int in 2.73
        public const uint Id = 8385;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int[] Features { get; set; }

        public ServerOptionalFeaturesMessage(int[] features)
        {
            this.Features = features;
        }

        public ServerOptionalFeaturesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Features.Count());
            for (var featuresIndex = 0; featuresIndex < Features.Count(); featuresIndex++)
            {
                writer.WriteInt(Features[featuresIndex]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var featuresCount = reader.ReadUShort();
            Features = new int[featuresCount];
            for (var featuresIndex = 0; featuresIndex < featuresCount; featuresIndex++)
            {
                Features[featuresIndex] = reader.ReadInt();
            }
        }

    }
}

