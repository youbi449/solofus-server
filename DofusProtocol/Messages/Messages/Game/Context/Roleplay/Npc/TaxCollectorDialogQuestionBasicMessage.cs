namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorDialogQuestionBasicMessage : Message
    {
        public const uint Id = 3500;
        public override uint MessageId
        {
            get { return Id; }
        }
        public BasicAllianceInformations AllianceInfo { get; set; }

        public TaxCollectorDialogQuestionBasicMessage(BasicAllianceInformations allianceInfo)
        {
            this.AllianceInfo = allianceInfo;
        }

        public TaxCollectorDialogQuestionBasicMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceInfo ?? new BasicAllianceInformations(0, string.Empty)).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceInfo = new BasicAllianceInformations();
            AllianceInfo.Deserialize(reader);
        }

    }
}
