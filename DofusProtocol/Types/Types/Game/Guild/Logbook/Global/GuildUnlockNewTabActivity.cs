namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildUnlockNewTabActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 7681;
        public override short TypeId
        {
            get { return Id; }
        }

        public GuildUnlockNewTabActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
        }
    }
}
