namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ArenaRankInfos
    {
        public const short Id = 2174;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int ArenaType { get; set; }
        public ArenaLeagueRanking LeagueRanking { get; set; }
        public int BestLeagueId { get; set; }
        public int BestRating { get; set; }
        public ushort DailyVictoryCount { get; set; }
        public ushort SeasonVictoryCount { get; set; }
        public ushort DailyFightCount { get; set; }
        public ushort SeasonFightCount { get; set; }
        public ushort NumFightNeededForLadder { get; set; }

        public ArenaRankInfos(int arenaType, ArenaLeagueRanking leagueRanking, int bestLeagueId, int bestRating,
            ushort dailyVictoryCount, ushort seasonVictoryCount, ushort dailyFightCount, ushort seasonFightCount,
            ushort numFightNeededForLadder)
        {
            this.ArenaType = arenaType;
            this.LeagueRanking = leagueRanking;
            this.BestLeagueId = bestLeagueId;
            this.BestRating = bestRating;
            this.DailyVictoryCount = dailyVictoryCount;
            this.SeasonVictoryCount = seasonVictoryCount;
            this.DailyFightCount = dailyFightCount;
            this.SeasonFightCount = seasonFightCount;
            this.NumFightNeededForLadder = numFightNeededForLadder;
        }

        public ArenaRankInfos() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteInt(ArenaType);
            if (LeagueRanking == null)
                writer.WriteByte(0);
            else
            {
                writer.WriteByte(1);
                LeagueRanking.Serialize(writer);
            }
            writer.WriteVarShort((short)BestLeagueId);
            writer.WriteInt(BestRating);
            writer.WriteVarUShort(DailyVictoryCount);
            writer.WriteVarUShort(SeasonVictoryCount);
            writer.WriteVarUShort(DailyFightCount);
            writer.WriteVarUShort(SeasonFightCount);
            writer.WriteShort((short)NumFightNeededForLadder);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ArenaType = reader.ReadInt();
            if (reader.ReadByte() == 0)
                LeagueRanking = null;
            else
            {
                LeagueRanking = new ArenaLeagueRanking();
                LeagueRanking.Deserialize(reader);
            }
            BestLeagueId = reader.ReadVarShort();
            BestRating = reader.ReadInt();
            DailyVictoryCount = reader.ReadVarUShort();
            SeasonVictoryCount = reader.ReadVarUShort();
            DailyFightCount = reader.ReadVarUShort();
            SeasonFightCount = reader.ReadVarUShort();
            NumFightNeededForLadder = (ushort)reader.ReadShort();
        }
    }
}
