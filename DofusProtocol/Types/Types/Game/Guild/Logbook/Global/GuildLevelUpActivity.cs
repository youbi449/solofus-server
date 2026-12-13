namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildLevelUpActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 3398;
        public override short TypeId
        {
            get { return Id; }
        }
        public byte NewGuildLevel { get; set; }

        public GuildLevelUpActivity(byte newGuildLevel)
        {
            this.NewGuildLevel = newGuildLevel;
        }

        public GuildLevelUpActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteByte(NewGuildLevel);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            NewGuildLevel = reader.ReadByte();
        }
    }
}
