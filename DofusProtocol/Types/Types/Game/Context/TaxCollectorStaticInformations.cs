namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorStaticInformations
    {
        public const short Id  = 1672;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ushort FirstNameId { get; set; }
        public ushort LastNameId { get; set; }
        public AllianceInformation AllianceIdentity { get; set; }
        public ulong CallerId { get; set; }
        public string Uid { get; set; }
        public GuildInformations GuildIdentity { get; set; }

        public TaxCollectorStaticInformations(ushort firstNameId, ushort lastNameId, GuildInformations guildIdentity)
        {
            this.FirstNameId = firstNameId;
            this.LastNameId = lastNameId;
            this.GuildIdentity = guildIdentity;
            this.AllianceIdentity = new AllianceInformation();
        }

        public TaxCollectorStaticInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(FirstNameId);
            writer.WriteVarUShort(LastNameId);
            (AllianceIdentity ?? new AllianceInformation()).Serialize(writer);
            writer.WriteVarULong(CallerId);
            writer.WriteUTF(Uid ?? "");
        }

        public virtual void Deserialize(IDataReader reader)
        {
            FirstNameId = reader.ReadVarUShort();
            LastNameId = reader.ReadVarUShort();
            AllianceIdentity = new AllianceInformation();
            AllianceIdentity.Deserialize(reader);
            CallerId = reader.ReadVarULong();
            Uid = reader.ReadUTF();
        }

    }
}
