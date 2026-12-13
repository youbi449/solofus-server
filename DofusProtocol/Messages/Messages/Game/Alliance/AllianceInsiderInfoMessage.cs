namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceInsiderInfoMessage : Message
    {
        public const uint Id = 4562;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceFactSheetInformation AllianceInfos { get; set; }
        public AllianceMemberInfo[] Members { get; set; }
        public PrismGeolocalizedInformation[] Prisms { get; set; }
        public TaxCollectorInformations[] TaxCollectors { get; set; }

        public AllianceInsiderInfoMessage(AllianceFactSheetInformation allianceInfos, AllianceMemberInfo[] members, PrismGeolocalizedInformation[] prisms, TaxCollectorInformations[] taxCollectors)
        {
            this.AllianceInfos = allianceInfos;
            this.Members = members;
            this.Prisms = prisms;
            this.TaxCollectors = taxCollectors;
        }

        public AllianceInsiderInfoMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            AllianceInfos.Serialize(writer);
            writer.WriteShort((short)Members.Count());
            for (var guildsIndex = 0; guildsIndex < Members.Count(); guildsIndex++)
            {
                Members[guildsIndex].Serialize(writer);
            }
            writer.WriteShort((short)Prisms.Count());
            for (var prismsIndex = 0; prismsIndex < Prisms.Count(); prismsIndex++)
            {
                var objectToSend = Prisms[prismsIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
            writer.WriteShort((short)TaxCollectors.Count());
            for (var taxCollectorsIndex = 0; taxCollectorsIndex < TaxCollectors.Count(); taxCollectorsIndex++)
            {
                TaxCollectors[taxCollectorsIndex].Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceInfos = new AllianceFactSheetInformation();
            AllianceInfos.Deserialize(reader);
            var guildsCount = reader.ReadUShort();
            Members = new AllianceMemberInfo[guildsCount];
            for (var guildsIndex = 0; guildsIndex < guildsCount; guildsIndex++)
            {
                var objectToAdd = new AllianceMemberInfo();
                objectToAdd.Deserialize(reader);
                Members[guildsIndex] = objectToAdd;
            }
            var prismsCount = reader.ReadUShort();
            Prisms = new PrismGeolocalizedInformation[prismsCount];
            for (var prismsIndex = 0; prismsIndex < prismsCount; prismsIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<PrismGeolocalizedInformation>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Prisms[prismsIndex] = objectToAdd;
            }
            var taxCollectorsCount = reader.ReadUShort();
            TaxCollectors = new TaxCollectorInformations[taxCollectorsCount];
            for (var taxCollectorsIndex = 0; taxCollectorsIndex < taxCollectorsCount; taxCollectorsIndex++)
            {
                var objectToAdd = new TaxCollectorInformations();
                objectToAdd.Deserialize(reader);
                TaxCollectors[taxCollectorsIndex] = objectToAdd;
            }
        }

    }
}
