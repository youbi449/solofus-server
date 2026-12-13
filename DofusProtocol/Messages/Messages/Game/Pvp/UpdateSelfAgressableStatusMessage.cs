namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class UpdateSelfAgressableStatusMessage : Message
    {
        public const uint Id = 5808;
        public override uint MessageId
        {
            get { return Id; }
        }
        public sbyte Status { get; set; }
        public double ProbationTime { get; set; }
        public int RoleAvAId { get; set; }
        public int PictoScore { get; set; }

        public UpdateSelfAgressableStatusMessage(sbyte status, int probationTime)
        {
            this.Status = status;
            this.ProbationTime = probationTime;
        }

        public UpdateSelfAgressableStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte((byte)Status);
            writer.WriteDouble(ProbationTime);
            writer.WriteInt(RoleAvAId);
            writer.WriteInt(PictoScore);
        }

        public override void Deserialize(IDataReader reader)
        {
            Status = (sbyte)reader.ReadByte();
            ProbationTime = reader.ReadDouble();
            RoleAvAId = reader.ReadInt();
            PictoScore = reader.ReadInt();
        }

    }
}
