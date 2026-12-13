namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberInfo : SocialMember
    {
        public new const short Id = 7753;
        public override short TypeId
        {
            get { return Id; }
        }
        public int AvaRoleId { get; set; }

        public AllianceMemberInfo(int avaRoleId)
        {
            this.AvaRoleId = avaRoleId;
        }

        public AllianceMemberInfo() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(AvaRoleId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AvaRoleId = reader.ReadInt();
        }
    }
}
