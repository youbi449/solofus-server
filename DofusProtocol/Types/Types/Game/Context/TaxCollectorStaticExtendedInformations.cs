namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorStaticExtendedInformations : TaxCollectorStaticInformations
    {
        public AllianceInformation AllianceIdentity { get; set; }

        public TaxCollectorStaticExtendedInformations(ushort firstNameId, ushort lastNameId, GuildInformations guildIdentity, AllianceInformation allianceIdentity)
        {
            this.FirstNameId = firstNameId;
            this.LastNameId = lastNameId;
            this.GuildIdentity = guildIdentity;
            this.AllianceIdentity = allianceIdentity;
        }

        public TaxCollectorStaticExtendedInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            AllianceIdentity.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceIdentity = new AllianceInformation();
            AllianceIdentity.Deserialize(reader);
        }

    }
}
