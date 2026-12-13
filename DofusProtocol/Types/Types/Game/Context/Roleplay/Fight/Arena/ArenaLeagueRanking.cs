namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ArenaLeagueRanking
    {
        public const short Id  = 3976;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int Rating { get; set; }
        public int LeagueId { get; set; }
        public int LadderPosition { get; set; }

        public ArenaLeagueRanking(int rating, int leagueId, int ladderPosition)
        {
            this.Rating = rating;
            this.LeagueId = leagueId;
            this.LadderPosition = ladderPosition;
        }

        public ArenaLeagueRanking() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteInt(Rating);
            writer.WriteVarShort((short)LeagueId);
            writer.WriteInt(LadderPosition);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Rating = reader.ReadInt();
            LeagueId = reader.ReadVarShort();
            LadderPosition = reader.ReadInt();
        }

    }
}
