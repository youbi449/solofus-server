using ProtoBuf;

namespace Stump.Server.BaseServer.IPC.Messages
{
    [ProtoContract]
    public class DeleteCharacterMessage : IPCMessage
    {
        public DeleteCharacterMessage()
        {
        }

        public DeleteCharacterMessage(int accountId, int characterId)
        {
            AccountId = accountId;
            CharacterId = characterId;
        }

        [ProtoMember(2)]
        public int AccountId
        {
            get;
            set;
        }

        [ProtoMember(3)]
        public int CharacterId
        {
            get;
            set;
        }
    }
}
