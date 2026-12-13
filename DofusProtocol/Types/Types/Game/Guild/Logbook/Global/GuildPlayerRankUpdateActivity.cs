namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPlayerRankUpdateActivity : GuildLogbookEntryBasicInformation
    {
        public new const short Id = 8680;
        public override short TypeId
        {
            get { return Id; }
        }
        public RankMinimalInformation GuildRankMinimalInfos { get; set; }
        public long SourcePlayerId { get; set; }
        public long TargetPlayerId { get; set; }
        public string SourcePlayerName { get; set; }
        public string TargetPlayerName { get; set; }

        public GuildPlayerRankUpdateActivity(RankMinimalInformation guildRankMinimalInfos, long sourcePlayerId, long targetPlayerId, string sourcePlayerName, string targetPlayerName)
        {
            this.GuildRankMinimalInfos = guildRankMinimalInfos;
            this.SourcePlayerId = sourcePlayerId;
            this.TargetPlayerId = targetPlayerId;
            this.SourcePlayerName = sourcePlayerName;
            this.TargetPlayerName = targetPlayerName;
        }

        public GuildPlayerRankUpdateActivity() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (GuildRankMinimalInfos ?? new RankMinimalInformation()).Serialize(writer);
            writer.WriteVarLong(SourcePlayerId);
            writer.WriteVarLong(TargetPlayerId);
            writer.WriteUTF(SourcePlayerName ?? "");
            writer.WriteUTF(TargetPlayerName ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            GuildRankMinimalInfos = new RankMinimalInformation();
            GuildRankMinimalInfos.Deserialize(reader);
            SourcePlayerId = reader.ReadVarLong();
            TargetPlayerId = reader.ReadVarLong();
            SourcePlayerName = reader.ReadUTF();
            TargetPlayerName = reader.ReadUTF();
        }
    }
}
