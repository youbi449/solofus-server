namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForceAccountStatusMessage : Message
    {
        public const uint Id = 25;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Force { get; set; }
        public int ForcedAccountId { get; set; }
        public string ForcedNickname { get; set; }
        public string ForcedTag { get; set; }

        public ForceAccountStatusMessage(bool force, int forcedAccountId, string forcedNickname, string forcedTag)
        {
            this.Force = force;
            this.ForcedAccountId = forcedAccountId;
            this.ForcedNickname = forcedNickname;
            this.ForcedTag = forcedTag;
        }

        public ForceAccountStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Force);
            writer.WriteInt(ForcedAccountId);
            writer.WriteUTF(ForcedNickname ?? "");
            writer.WriteUTF(ForcedTag ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Force = reader.ReadBoolean();
            ForcedAccountId = reader.ReadInt();
            ForcedNickname = reader.ReadUTF();
            ForcedTag = reader.ReadUTF();
        }
    }
}
