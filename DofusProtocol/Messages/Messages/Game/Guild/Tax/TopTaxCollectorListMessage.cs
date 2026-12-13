namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class TopTaxCollectorListMessage : Message
    {
        public new const uint Id = 3893;
        public override uint MessageId
        {
            get { return Id; }
        }
        public TaxCollectorInformations[] DungeonTaxCollectorsInformation { get; set; }
        public TaxCollectorInformations[] WorldTaxCollectorsInformation { get; set; }
        public bool IsDungeon { get; set; }

        public TopTaxCollectorListMessage(TaxCollectorInformations[] informations, bool isDungeon)
        {
            this.DungeonTaxCollectorsInformation = isDungeon ? informations : new TaxCollectorInformations[0];
            this.WorldTaxCollectorsInformation = isDungeon ? new TaxCollectorInformations[0] : informations;
            this.IsDungeon = isDungeon;
        }

        public TopTaxCollectorListMessage(TaxCollectorInformations[] dungeonTaxCollectorsInformation, TaxCollectorInformations[] worldTaxCollectorsInformation)
        {
            this.DungeonTaxCollectorsInformation = dungeonTaxCollectorsInformation;
            this.WorldTaxCollectorsInformation = worldTaxCollectorsInformation;
        }

        public TopTaxCollectorListMessage() { }

        public TaxCollectorInformations[] Informations
        {
            get { return IsDungeon ? DungeonTaxCollectorsInformation : WorldTaxCollectorsInformation; }
            set
            {
                if (IsDungeon)
                    DungeonTaxCollectorsInformation = value;
                else
                    WorldTaxCollectorsInformation = value;
            }
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(DungeonTaxCollectorsInformation ?? new TaxCollectorInformations[0]).Count());
            foreach (var entry in DungeonTaxCollectorsInformation ?? new TaxCollectorInformations[0])
            {
                writer.WriteShort(entry.TypeId);
                entry.Serialize(writer);
            }
            writer.WriteShort((short)(WorldTaxCollectorsInformation ?? new TaxCollectorInformations[0]).Count());
            foreach (var entry in WorldTaxCollectorsInformation ?? new TaxCollectorInformations[0])
            {
                writer.WriteShort(entry.TypeId);
                entry.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var dungeonCount = reader.ReadUShort();
            DungeonTaxCollectorsInformation = new TaxCollectorInformations[dungeonCount];
            for (var i = 0; i < dungeonCount; i++)
            {
                var entry = ProtocolTypeManager.GetInstance<TaxCollectorInformations>(reader.ReadShort());
                entry.Deserialize(reader);
                DungeonTaxCollectorsInformation[i] = entry;
            }
            var worldCount = reader.ReadUShort();
            WorldTaxCollectorsInformation = new TaxCollectorInformations[worldCount];
            for (var i = 0; i < worldCount; i++)
            {
                var entry = ProtocolTypeManager.GetInstance<TaxCollectorInformations>(reader.ReadShort());
                entry.Deserialize(reader);
                WorldTaxCollectorsInformation[i] = entry;
            }
        }

    }
}
