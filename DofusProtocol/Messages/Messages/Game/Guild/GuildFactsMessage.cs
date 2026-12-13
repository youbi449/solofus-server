namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GuildFactsMessage : Message
    {
        public const uint Id = 5626;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildFactSheetInformations Infos { get; set; }
        public int CreationDate { get; set; }
        public ushort NbTaxCollectors { get; set; }
        public CharacterMinimalSocialPublicInformations[] Members { get; set; }

        public GuildFactsMessage(GuildFactSheetInformations infos, int creationDate, ushort nbTaxCollectors, CharacterMinimalSocialPublicInformations[] members)
        {
            this.Infos = infos;
            this.CreationDate = creationDate;
            this.NbTaxCollectors = nbTaxCollectors;
            this.Members = members;
        }

        public GuildFactsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort(Infos.TypeId);
            Infos.Serialize(writer);
            writer.WriteInt(CreationDate);
            writer.WriteShort((short)Members.Count());
            for (var membersIndex = 0; membersIndex < Members.Count(); membersIndex++)
            {
                Members[membersIndex].Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Infos = ProtocolTypeManager.GetInstance<GuildFactSheetInformations>(reader.ReadShort());
            Infos.Deserialize(reader);
            CreationDate = reader.ReadInt();
            var membersCount = reader.ReadUShort();
            Members = new CharacterMinimalSocialPublicInformations[membersCount];
            for (var membersIndex = 0; membersIndex < membersCount; membersIndex++)
            {
                var objectToAdd = new CharacterMinimalSocialPublicInformations();
                objectToAdd.Deserialize(reader);
                Members[membersIndex] = objectToAdd;
            }
        }

    }
}
