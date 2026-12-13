namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceListApplicationAnswerMessage : PaginationAnswerAbstractMessage
    {
        public new const uint Id = 3610;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialApplicationInformation[] Applies { get; set; }

        public AllianceListApplicationAnswerMessage(SocialApplicationInformation[] applies)
        {
            this.Applies = applies;
        }

        public AllianceListApplicationAnswerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(Applies ?? new SocialApplicationInformation[0]).Length);
            foreach (var item in Applies ?? new SocialApplicationInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Applies = new SocialApplicationInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Applies[i] = new SocialApplicationInformation();
                    Applies[i].Deserialize(reader);
                }
            }
        }
    }
}
