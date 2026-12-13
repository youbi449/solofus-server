namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ReportRequestMessage : Message
    {
        public const uint Id = 8254;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TargetId { get; set; }
        public byte[] Categories { get; set; }
        public string Description { get; set; }

        public ReportRequestMessage(double targetId, byte[] categories, string description)
        {
            this.TargetId = targetId;
            this.Categories = categories;
            this.Description = description;
        }

        public ReportRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TargetId);
            writer.WriteShort((short)(Categories ?? new byte[0]).Length);
            foreach (var item in Categories ?? new byte[0])
            {
                writer.WriteByte(item);
            }
            writer.WriteUTF(Description ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            TargetId = reader.ReadDouble();
            {
                var count = reader.ReadUShort();
                Categories = new byte[count];
                for (var i = 0; i < count; i++)
                {
                    Categories[i] = reader.ReadByte();
                }
            }
            Description = reader.ReadUTF();
        }
    }
}
