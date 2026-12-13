namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaUpdatePlayerInfosMessage : Message
    {
        public const uint Id = 1665;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ArenaRankInfos[] ArenaRanks { get; set; }
        public double BanEndDate { get; set; }

        public GameRolePlayArenaUpdatePlayerInfosMessage(ArenaRankInfos[] arenaRanks, double banEndDate = 0)
        {
            this.ArenaRanks = arenaRanks ?? new ArenaRankInfos[0];
            this.BanEndDate = banEndDate;
        }

        public GameRolePlayArenaUpdatePlayerInfosMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)ArenaRanks.Count());
            for (var i = 0; i < ArenaRanks.Count(); i++)
            {
                ArenaRanks[i].Serialize(writer);
            }
            writer.WriteDouble(BanEndDate);
        }

        public override void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            ArenaRanks = new ArenaRankInfos[count];
            for (var i = 0; i < count; i++)
            {
                var infos = new ArenaRankInfos();
                infos.Deserialize(reader);
                ArenaRanks[i] = infos;
            }
            BanEndDate = reader.ReadDouble();
        }

    }
}
