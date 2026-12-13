namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class CharactersListMessage : Message
    {
        // Dofus 2.73 protocol id (was 151 in 2.51); hasStartupActions removed in 2.73
        public const uint Id = 8016;
        public override uint MessageId
        {
            get { return Id; }
        }
        public CharacterBaseInformations[] Characters { get; set; }

        public CharactersListMessage(CharacterBaseInformations[] characters)
        {
            this.Characters = characters;
        }

        public CharactersListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Characters.Count());
            for (var charactersIndex = 0; charactersIndex < Characters.Count(); charactersIndex++)
            {
                var objectToSend = Characters[charactersIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var charactersCount = reader.ReadUShort();
            Characters = new CharacterBaseInformations[charactersCount];
            for (var charactersIndex = 0; charactersIndex < charactersCount; charactersIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<CharacterBaseInformations>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Characters[charactersIndex] = objectToAdd;
            }
        }

    }
}
