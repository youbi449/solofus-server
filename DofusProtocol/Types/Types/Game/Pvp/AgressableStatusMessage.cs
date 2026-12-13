namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class AgressableStatusMessage
    {
        public const short Id = 6140;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ulong PlayerId { get; set; }
        public byte Enable { get; set; }
        public int RoleAvAId { get; set; }
        public int PictoScore { get; set; }

        public AgressableStatusMessage() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarULong(PlayerId);
            writer.WriteByte(Enable);
            writer.WriteInt(RoleAvAId);
            writer.WriteInt(PictoScore);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            PlayerId = reader.ReadVarULong();
            Enable = reader.ReadByte();
            RoleAvAId = reader.ReadInt();
            PictoScore = reader.ReadInt();
        }
    }
}
