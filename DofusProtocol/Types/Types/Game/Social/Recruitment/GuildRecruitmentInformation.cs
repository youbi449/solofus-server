namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class GuildRecruitmentInformation : SocialRecruitmentInformation
    {
        public new const short Id = 5578;
        public override short TypeId
        {
            get { return Id; }
        }
        public uint MinSuccess { get; set; }
        public bool MinSuccessFacultative { get; set; }

        public GuildRecruitmentInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt((int)MinSuccess);
            writer.WriteBoolean(MinSuccessFacultative);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            MinSuccess = (uint)reader.ReadVarInt();
            MinSuccessFacultative = reader.ReadBoolean();
        }
    }
}
