namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class OpenGuideBookMessage : Message
    {
        public const uint Id = 9970;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short ArticleId { get; set; }

        public OpenGuideBookMessage(short articleId)
        {
            this.ArticleId = articleId;
        }

        public OpenGuideBookMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(ArticleId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ArticleId = reader.ReadVarShort();
        }
    }
}
