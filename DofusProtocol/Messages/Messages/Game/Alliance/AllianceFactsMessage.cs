namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFactsMessage : Message
    {
        public const uint Id = 9269;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceFactSheetInformation Infos { get; set; }
        public CharacterMinimalSocialPublicInformations[] Members { get; set; }
        public ushort[] ControlledSubareaIds { get; set; }
        public ulong LeaderCharacterId { get; set; }
        public string LeaderCharacterName { get; set; }

        public AllianceFactsMessage(AllianceFactSheetInformation infos, CharacterMinimalSocialPublicInformations[] members, ushort[] controlledSubareaIds, ulong leaderCharacterId, string leaderCharacterName)
        {
            this.Infos = infos;
            this.Members = members;
            this.ControlledSubareaIds = controlledSubareaIds;
            this.LeaderCharacterId = leaderCharacterId;
            this.LeaderCharacterName = leaderCharacterName;
        }

        public AllianceFactsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort(Infos.TypeId);
            Infos.Serialize(writer);
            writer.WriteShort((short)Members.Count());
            for (var guildsIndex = 0; guildsIndex < Members.Count(); guildsIndex++)
            {
                var objectToSend = Members[guildsIndex];
                objectToSend.Serialize(writer);
            }
            writer.WriteShort((short)ControlledSubareaIds.Count());
            for (var controlledSubareaIdsIndex = 0; controlledSubareaIdsIndex < ControlledSubareaIds.Count(); controlledSubareaIdsIndex++)
            {
                writer.WriteVarUShort(ControlledSubareaIds[controlledSubareaIdsIndex]);
            }
            writer.WriteVarULong(LeaderCharacterId);
            writer.WriteUTF(LeaderCharacterName);
        }

        public override void Deserialize(IDataReader reader)
        {
            Infos = ProtocolTypeManager.GetInstance<AllianceFactSheetInformation>(reader.ReadShort());
            Infos.Deserialize(reader);
            var guildsCount = reader.ReadUShort();
            Members = new CharacterMinimalSocialPublicInformations[guildsCount];
            for (var guildsIndex = 0; guildsIndex < guildsCount; guildsIndex++)
            {
                var objectToAdd = new CharacterMinimalSocialPublicInformations();
                objectToAdd.Deserialize(reader);
                Members[guildsIndex] = objectToAdd;
            }
            var controlledSubareaIdsCount = reader.ReadUShort();
            ControlledSubareaIds = new ushort[controlledSubareaIdsCount];
            for (var controlledSubareaIdsIndex = 0; controlledSubareaIdsIndex < controlledSubareaIdsCount; controlledSubareaIdsIndex++)
            {
                ControlledSubareaIds[controlledSubareaIdsIndex] = reader.ReadVarUShort();
            }
            LeaderCharacterId = reader.ReadVarULong();
            LeaderCharacterName = reader.ReadUTF();
        }

    }
}
