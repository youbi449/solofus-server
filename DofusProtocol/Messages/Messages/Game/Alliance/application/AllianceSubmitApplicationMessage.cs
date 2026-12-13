namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceSubmitApplicationMessage : Message
    {
        public const uint Id = 5885;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string ApplyText { get; set; }
        public int AllianceId { get; set; }

        public AllianceSubmitApplicationMessage(string applyText, int allianceId)
        {
            this.ApplyText = applyText;
            this.AllianceId = allianceId;
        }

        public AllianceSubmitApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(ApplyText ?? "");
            writer.WriteVarInt(AllianceId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ApplyText = reader.ReadUTF();
            AllianceId = reader.ReadVarInt();
        }
    }
}
