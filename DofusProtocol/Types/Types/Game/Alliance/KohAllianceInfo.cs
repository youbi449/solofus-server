namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class KohAllianceInfo
    {
        public const short Id = 7195;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public AllianceInformation Alliance { get; set; }
        public ulong MemberCount { get; set; }
        public KohAllianceRoleMembers[] KohAllianceRoleMembers { get; set; }
        public KohScore[] Scores { get; set; }
        public uint MatchDominationScores { get; set; }

        public KohAllianceInfo() { }

        public virtual void Serialize(IDataWriter writer)
        {
            (Alliance ?? new AllianceInformation()).Serialize(writer);
            writer.WriteVarULong(MemberCount);
            writer.WriteShort((short)(KohAllianceRoleMembers ?? new KohAllianceRoleMembers[0]).Count());
            foreach (var roleMembers in KohAllianceRoleMembers ?? new KohAllianceRoleMembers[0])
                roleMembers.Serialize(writer);
            writer.WriteShort((short)(Scores ?? new KohScore[0]).Count());
            foreach (var score in Scores ?? new KohScore[0])
                score.Serialize(writer);
            writer.WriteVarInt((int)MatchDominationScores);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Alliance = new AllianceInformation();
            Alliance.Deserialize(reader);
            MemberCount = reader.ReadVarULong();
            var roleCount = reader.ReadUShort();
            KohAllianceRoleMembers = new KohAllianceRoleMembers[roleCount];
            for (var i = 0; i < roleCount; i++)
            {
                KohAllianceRoleMembers[i] = new KohAllianceRoleMembers();
                KohAllianceRoleMembers[i].Deserialize(reader);
            }
            var scoresCount = reader.ReadUShort();
            Scores = new KohScore[scoresCount];
            for (var i = 0; i < scoresCount; i++)
            {
                Scores[i] = new KohScore();
                Scores[i].Deserialize(reader);
            }
            MatchDominationScores = (uint)reader.ReadVarInt();
        }
    }
}
