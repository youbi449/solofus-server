namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class KohScore
    {
        public const short Id = 5560;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public byte AvaScoreTypeEnum { get; set; }
        public int RoundScores { get; set; }
        public int CumulScores { get; set; }

        public KohScore() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteByte(AvaScoreTypeEnum);
            writer.WriteInt(RoundScores);
            writer.WriteInt(CumulScores);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            AvaScoreTypeEnum = reader.ReadByte();
            RoundScores = reader.ReadInt();
            CumulScores = reader.ReadInt();
        }
    }
}
