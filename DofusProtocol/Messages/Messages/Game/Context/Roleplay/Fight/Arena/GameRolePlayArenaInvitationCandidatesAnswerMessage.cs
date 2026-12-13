namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaInvitationCandidatesAnswerMessage : Message
    {
        public const uint Id = 953;
        public override uint MessageId
        {
            get { return Id; }
        }
        public LeagueFriendInformations[] Candidates { get; set; }

        public GameRolePlayArenaInvitationCandidatesAnswerMessage(LeagueFriendInformations[] candidates)
        {
            this.Candidates = candidates;
        }

        public GameRolePlayArenaInvitationCandidatesAnswerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Candidates ?? new LeagueFriendInformations[0]).Length);
            foreach (var item in Candidates ?? new LeagueFriendInformations[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Candidates = new LeagueFriendInformations[count];
                for (var i = 0; i < count; i++)
                {
                    Candidates[i] = new LeagueFriendInformations();
                    Candidates[i].Deserialize(reader);
                }
            }
        }
    }
}
