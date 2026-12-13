namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class KohAllianceRoleMembers
    {
        public const short Id = 9987;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ulong MemberCount { get; set; }
        public int RoleAvAId { get; set; }

        public KohAllianceRoleMembers() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarULong(MemberCount);
            writer.WriteInt(RoleAvAId);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            MemberCount = reader.ReadVarULong();
            RoleAvAId = reader.ReadInt();
        }
    }
}
