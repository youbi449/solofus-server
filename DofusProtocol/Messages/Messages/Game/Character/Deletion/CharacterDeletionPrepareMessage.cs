namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterDeletionPrepareMessage : Message
    {
        public const uint Id = 5348;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long CharacterId { get; set; }
        public string CharacterName { get; set; }
        public string SecretQuestion { get; set; }
        public bool NeedSecretAnswer { get; set; }

        public CharacterDeletionPrepareMessage(long characterId, string characterName, string secretQuestion, bool needSecretAnswer)
        {
            this.CharacterId = characterId;
            this.CharacterName = characterName;
            this.SecretQuestion = secretQuestion;
            this.NeedSecretAnswer = needSecretAnswer;
        }

        public CharacterDeletionPrepareMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(CharacterId);
            writer.WriteUTF(CharacterName ?? "");
            writer.WriteUTF(SecretQuestion ?? "");
            writer.WriteBoolean(NeedSecretAnswer);
        }

        public override void Deserialize(IDataReader reader)
        {
            CharacterId = reader.ReadVarLong();
            CharacterName = reader.ReadUTF();
            SecretQuestion = reader.ReadUTF();
            NeedSecretAnswer = reader.ReadBoolean();
        }
    }
}
