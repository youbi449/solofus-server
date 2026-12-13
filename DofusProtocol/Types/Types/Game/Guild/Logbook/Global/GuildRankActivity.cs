namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildRankActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 3270;
        public override short TypeId
        {
            get { return Id; }
        }
        public byte RankActivityType { get; set; }
        public RankMinimalInformation GuildRankMinimalInfos { get; set; }

        public GuildRankActivity(byte rankActivityType, RankMinimalInformation guildRankMinimalInfos)
        {
            this.RankActivityType = rankActivityType;
            this.GuildRankMinimalInfos = guildRankMinimalInfos;
        }

        public GuildRankActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteByte(RankActivityType);
            (GuildRankMinimalInfos ?? new RankMinimalInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            RankActivityType = reader.ReadByte();
            GuildRankMinimalInfos = new RankMinimalInformation();
            GuildRankMinimalInfos.Deserialize(reader);
        }
    }
}
