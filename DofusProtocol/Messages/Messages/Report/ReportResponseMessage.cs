namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ReportResponseMessage : Message
    {
        public const uint Id = 8138;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Success { get; set; }

        public ReportResponseMessage(bool success)
        {
            this.Success = success;
        }

        public ReportResponseMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Success);
        }

        public override void Deserialize(IDataReader reader)
        {
            Success = reader.ReadBoolean();
        }
    }
}
